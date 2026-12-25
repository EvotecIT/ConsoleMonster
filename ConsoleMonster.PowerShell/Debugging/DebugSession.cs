using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Host;
using System.Management.Automation.Runspaces;
using System.Runtime.ExceptionServices;
using System.Threading;
using ConsoleMonster.Data;
using ConsoleMonster.Interactive;

namespace ConsoleMonster.PowerShell {
    internal enum DebugState { Running, Paused, Finished, Failed, Stopped }

    internal enum DebugStopReason { Start, Step, Breakpoint, Error, Pause }

    /// <summary>One entry of the call stack.</summary>
    internal sealed class DebugFrame {
        internal DebugFrame(CallStackFrame native, DebugTarget target) {
            Native = native;
            Command = string.IsNullOrEmpty(native.FunctionName) || native.FunctionName.StartsWith("<ScriptBlock>", StringComparison.Ordinal)
                ? (string.IsNullOrEmpty(native.ScriptName) ? "<script block>" : target.NameOf(native.ScriptName)) : native.FunctionName;
            Path = native.ScriptName;
            Line = native.ScriptLineNumber;
            Text = native.Position?.StartScriptPosition?.GetFullScript() ?? string.Empty;
        }
        internal CallStackFrame Native { get; }
        internal string Command { get; }
        /// <summary>The file, or null for code that has none.</summary>
        internal string? Path { get; }
        internal int Line { get; }
        internal string Text { get; }
    }

    /// <summary>Where and why the script stopped.</summary>
    internal sealed class DebugStop {
        internal DebugStop(DebugStopReason reason, IReadOnlyList<DebugFrame> frames, string? message) { Reason = reason; Frames = frames; Message = message; }
        internal DebugStopReason Reason { get; }
        internal IReadOnlyList<DebugFrame> Frames { get; }
        /// <summary>The error message when <see cref="Reason"/> is Error.</summary>
        internal string? Message { get; }
    }

    /// <summary>The variables of one stack frame, already read, with the nodes to show open.</summary>
    internal sealed class DebugVariables {
        internal DebugVariables(DebugFrame frame, ExplorerNode root, IReadOnlyList<ExplorerNode> expanded) { Frame = frame; Root = root; Expanded = expanded; }
        internal DebugFrame Frame { get; }
        internal ExplorerNode Root { get; }
        internal IReadOnlyList<ExplorerNode> Expanded { get; }
    }

    /// <summary>Passes the script's output on, keeping a copy when asked. Without a Cmdlet attribute no module exports it.</summary>
    internal sealed class DebugOutputCollector : PSCmdlet {
        [Parameter(ValueFromPipeline = true)] public PSObject? InputObject { get; set; }
        [Parameter] public List<PSObject>? Into { get; set; }
        protected override void ProcessRecord() {
            if (InputObject != null && Into != null) { lock (Into) { Into.Add(InputObject); } }
            WriteObject(InputObject);
        }
    }

    internal sealed class DebugSessionOptions {
        internal object[]? Arguments { get; set; }
        internal IDictionary? Parameters { get; set; }
        internal string Folder { get; set; } = null!;
        internal bool StopAtStart { get; set; } = true;
        internal bool PassThru { get; set; }
        internal bool MaskSecrets { get; set; } = true;
    }

    /// <summary>
    /// Runs one script under PowerShell's debugger in a runspace and thread of its own. The screen stays on the caller's thread:
    /// the console host answers DebuggerStop in the caller's runspace with its own prompt, which would fight over the terminal.
    /// While the script is stopped its thread waits in the DebuggerStop handler and runs what the screen asks for (variables,
    /// expressions, breakpoints), so script properties and expressions always run where they belong.
    /// </summary>
    internal sealed class DebugSession : IDisposable {
        // PowerShell writes $StackTrace whenever a statement throws, before any catch runs. Both supported versions do.
        private const string ErrorBreakpoint = "Microsoft.PowerShell.Utility\\Set-PSBreakpoint -Variable StackTrace -Mode Write";
        private const string CollectorName = "Receive-DebuggedOutput";
        // Everything PowerShell itself puts in a scope; a reader looks for the script's own variables.
        private static readonly HashSet<string> Automatic = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "args", "input", "MyInvocation", "PSBoundParameters", "PSCommandPath", "PSScriptRoot", "PSCmdlet", "StackTrace", "this", "foreach", "switch",
            "PSDebugContext", "PSItem",
            "MaximumAliasCount", "MaximumDriveCount", "MaximumErrorCount", "MaximumFunctionCount", "MaximumVariableCount", "ConsoleFileName", "ExecutionContext", "null", "true", "false", "?", "^", "$"
        };

        private readonly DebugTarget _target;
        private readonly DebugSessionOptions _options;
        private readonly DebugHost _host;
        private readonly ConcurrentQueue<Action> _events = new ConcurrentQueue<Action>();
        private readonly BlockingCollection<Func<Debugger, DebuggerResumeAction?>> _jobs = new BlockingCollection<Func<Debugger, DebuggerResumeAction?>>();
        private readonly Dictionary<string, PSObject> _applied = new Dictionary<string, PSObject>(StringComparer.Ordinal);
        private readonly AutoResetEvent _settled = new AutoResetEvent(false);
        private readonly object _gate = new object();
        private readonly List<PSObject> _results = new List<PSObject>();
        private readonly Thread _thread;
        // Breakpoints already reported as not set, so that each is reported once while it stays.
        private readonly HashSet<string> _refused = new HashSet<string>(StringComparer.Ordinal);
        private volatile DebugBreakpoint[] _wanted = Array.Empty<DebugBreakpoint>();
        private volatile bool _stopOnError;
        private volatile bool _stopping;
        private volatile bool _pauseRequested;
        private volatile bool _syncRequested;
        private volatile bool _evaluating;
        private volatile DebuggerResumeAction _action = DebuggerResumeAction.Continue;
        private PSObject? _errorBreakpoint;
        private Exception? _lastError;
        private Exception? _reportedError;
        private bool _stoppedBefore;
        // PowerShell's own constants and the variables it copies into every scope, by name: a script can make such variables too.
        private readonly HashSet<string> _builtIn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private DebugFrame[] _frames = Array.Empty<DebugFrame>();
        private SessionState? _session;
        private Runspace? _runspace;
        private System.Management.Automation.PowerShell? _shell;
        private DebugQuestion? _question;

        internal DebugSession(DebugTarget target, DebugSessionOptions options, PSHost caller) {
            _target = target;
            _options = options;
            _host = new DebugHost(this, caller);
            // Deep recursion gets the stack PowerShell gives its own pipeline threads.
            _thread = new Thread(RunScript, 10 * 1024 * 1024) { IsBackground = true, Name = "ConsoleMonster debugger" };
            // Windows Forms and COM objects work in a debugged script when they do at the caller's prompt.
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) {
#pragma warning disable CA1416
                _thread.SetApartmentState(Thread.CurrentThread.GetApartmentState());
#pragma warning restore CA1416
            }
        }

        // Raised by Pump, on the thread that owns the screen.
        internal event Action<DebugStop>? Paused;
        internal event Action? Resumed;
        internal event Action<DebugVariables>? VariablesRead;
        internal event Action<DebugQuestion>? Asked;
        internal event Action? Ended;
        /// <summary>Receives output on the script's thread, a line or block at a time.</summary>
        internal Action<string, string>? Output { get; set; }

        internal DebugState State { get; private set; } = DebugState.Running;
        internal bool IsActive => State == DebugState.Running || State == DebugState.Paused;
        internal string? Progress { get; set; }
        internal int OutputWidth { get; set; } = 100;
        internal ErrorRecord? Failure { get; private set; }
        internal int? ExitCode => _host.ExitCode;
        /// <summary>What the script has written so far; a call left behind may still add to it.</summary>
        internal IReadOnlyList<PSObject> Results { get { lock (_results) { return _results.ToArray(); } } }

        internal void Start(IEnumerable<DebugBreakpoint> breakpoints, bool stopOnError) {
            _wanted = breakpoints.ToArray();
            _stopOnError = stopOnError;
            _thread.Start();
        }

        /// <summary>Delivers what happened on the script's thread; call it on the screen's thread.</summary>
        internal bool Pump() {
            bool any = false;
            while (_events.TryDequeue(out Action? next)) { next(); any = true; }
            return any;
        }

        /// <summary>Waits a moment for a step to finish, so a quick one goes straight to its next line.</summary>
        internal void Settle(TimeSpan timeout) => _settled.WaitOne(timeout);

        private void Raise(Action happened, bool settles = false) {
            _events.Enqueue(happened);
            if (settles) { _settled.Set(); }
        }

        internal void Write(string text, string level) => Output?.Invoke(text, level);

        internal void Resume(DebuggerResumeAction action) {
            if (State != DebugState.Paused) { return; }
            State = DebugState.Running;
            _settled.Reset();
            _jobs.Add(_ => action);
        }

        internal void Pause() {
            if (State != DebugState.Running) { return; }
            _pauseRequested = true;
            RequestBreak();
        }

        internal void SetBreakpoints(IEnumerable<DebugBreakpoint> breakpoints, bool stopOnError) {
            _wanted = breakpoints.ToArray();
            _stopOnError = stopOnError;
            if (State == DebugState.Paused) { _jobs.Add(debugger => { Sync(script => Invoke(debugger, script)); return null; }); }
            // A step stops again soon and applies the change then; breaking in would lose where it was going.
            else if (State == DebugState.Running && _action == DebuggerResumeAction.Continue) { _syncRequested = true; RequestBreak(); }
        }

        private void RequestBreak() {
            lock (_gate) {
                // Before the script starts nobody answers a stop; Execute looks at the request then.
                if (_shell == null) { return; }
                try { _runspace?.Debugger.SetDebuggerStepMode(true); }
                catch (Exception error) when (error is ObjectDisposedException || error is InvalidRunspaceStateException) { }
            }
        }

        internal void ReadVariables(DebugFrame frame, ICollection<string> open, ICollection<string> revealed) {
            if (State != DebugState.Paused) { return; }
            _jobs.Add(debugger => {
                List<ExplorerNode> expanded = new List<ExplorerNode>();
                ExplorerNode root = Variables(debugger, frame);
                Warm(root, open, revealed, expanded);
                Raise(() => VariablesRead?.Invoke(new DebugVariables(frame, root, expanded)), settles: true);
                return null;
            });
        }

        internal void ReadMembers(ExplorerNode node, ICollection<string> revealed, Action completed) {
            if (State != DebugState.Paused) { return; }
            _jobs.Add(_ => { Warm(node, Array.Empty<string>(), revealed, new List<ExplorerNode>()); Raise(completed, settles: true); return null; });
        }

        /// <summary>Whether an expression from the screen is still running.</summary>
        internal bool Evaluating { get; private set; }

        /// <summary>Ends the expression that is running and leaves the script where it is.</summary>
        internal void StopEvaluating() {
            Runspace? runspace;
            lock (_gate) { runspace = _runspace; }
            ThreadPool.QueueUserWorkItem(_ => {
                try { runspace?.Debugger.StopProcessCommand(); }
                catch (Exception error) when (error is ObjectDisposedException || error is InvalidOperationException) { }
            });
        }

        internal void Evaluate(string expression, Action completed) {
            if (State != DebugState.Paused) { return; }
            Evaluating = true;
            _jobs.Add(debugger => {
                DebuggerResumeAction? resume = null;
                _evaluating = true;
                try { resume = EvaluateNow(debugger, expression); }
                catch (Exception error) when (!(error is OutOfMemoryException)) { Write(Message(error), "err"); }
                finally { _evaluating = false; _host.Screen.FlushPartial(); }
                if (resume.HasValue) { Raise(() => { Evaluating = false; State = DebugState.Running; Resumed?.Invoke(); }); }
                else { Raise(() => { Evaluating = false; completed(); }, settles: true); }
                return resume;
            });
        }

        private DebuggerResumeAction? EvaluateNow(Debugger debugger, string expression) {
            PSCommand command = new PSCommand();
            command.AddScript(expression);
            command.Commands[0].MergeMyResults(PipelineResultTypes.Error, PipelineResultTypes.Output);
            using (PSDataCollection<PSObject> output = new PSDataCollection<PSObject>()) {
                DebuggerCommandResults result = debugger.ProcessCommand(command, output);
                List<object> values = new List<object>();
                foreach (PSObject item in output.ReadAll()) {
                    if (item?.BaseObject is ErrorRecord error) { Write(Describe(error), "err"); }
                    else if (item != null) { values.Add(item); }
                }
                if (values.Count > 0) {
                    PSCommand format = new PSCommand();
                    format.AddCommand("Microsoft.PowerShell.Utility\\Out-String").AddParameter("InputObject", values.ToArray()).AddParameter("Width", Math.Max(20, OutputWidth));
                    using (PSDataCollection<PSObject> text = new PSDataCollection<PSObject>()) {
                        debugger.ProcessCommand(format, text);
                        Write(string.Concat(text.ReadAll().Select(part => part.ToString())).Trim('\r', '\n'), "out");
                    }
                }
                return result?.ResumeAction;
            }
        }

        /// <summary>Asks the person at the screen; runs on the script's thread and waits.</summary>
        internal string[] Ask(DebugQuestion question) {
            lock (_gate) {
                if (_stopping) { throw new PipelineStoppedException(); }
                _question = question;
            }
            Raise(() => Asked?.Invoke(question), settles: true);
            string[]? answer = question.Answer.Task.GetAwaiter().GetResult();
            lock (_gate) { _question = null; }
            if (answer == null) { throw new PipelineStoppedException(); }
            return answer;
        }

        /// <summary>Asks the script to end. It ends at once when it is stopped, waiting for an answer or running PowerShell code.</summary>
        internal void Stop() {
            System.Management.Automation.PowerShell? shell;
            Runspace? runspace;
            DebugQuestion? question;
            lock (_gate) {
                if (_stopping) { return; }
                _stopping = true;
                shell = _shell; runspace = _runspace; question = _question;
            }
            _jobs.Add(_ => DebuggerResumeAction.Stop);
            question?.Answer.TrySetResult(null);
            // An expression that never ends holds the debugger; stopping calls into PowerShell, which may wait, so neither runs here.
            ThreadPool.QueueUserWorkItem(_ => {
                try {
                    if (_evaluating) { runspace?.Debugger.StopProcessCommand(); }
                    shell?.BeginStop(null, null);
                } catch (Exception error) when (error is ObjectDisposedException || error is InvalidOperationException) { }
            });
        }

        /// <summary>Stops the script and waits for its thread. False when a call that cannot be interrupted still runs.</summary>
        internal bool Close(TimeSpan timeout) {
            Stop();
            return !_thread.IsAlive || _thread.Join(timeout);
        }

        public void Dispose() => Stop();

        private void RunScript() {
            DebugState end = DebugState.Finished;
            try {
                InitialSessionState state = InitialSessionState.CreateDefault2();
                state.ThreadOptions = PSThreadOptions.UseCurrentThread;
                using (Runspace runspace = RunspaceFactory.CreateRunspace(_host, state)) {
                    AppDomain.CurrentDomain.FirstChanceException += RememberError;
                    try {
                        runspace.Open();
                        runspace.SessionStateProxy.Path.SetLocation(WildcardPattern.Escape(_options.Folder));
                        runspace.Debugger.SetDebugMode(DebugModes.LocalScript);
                        lock (_gate) { _runspace = runspace; }
                        // The debugger's own commands must not load a module while the script is stopped.
                        using (System.Management.Automation.PowerShell shell = Shell(runspace)) { shell.AddCommand("Import-Module").AddArgument("Microsoft.PowerShell.Utility").Invoke(); }
                        using (System.Management.Automation.PowerShell shell = Shell(runspace)) { _session = shell.AddScript("$ExecutionContext.SessionState").Invoke<SessionState>().FirstOrDefault(); }
                        using (System.Management.Automation.PowerShell shell = Shell(runspace)) {
                            foreach (PSVariable variable in shell.AddCommand("Microsoft.PowerShell.Utility\\Get-Variable").Invoke<PSVariable>()) {
                                if ((variable.Options & (ScopedItemOptions.AllScope | ScopedItemOptions.Constant)) != 0) { _builtIn.Add(variable.Name); }
                            }
                        }
                        Sync(script => { using (System.Management.Automation.PowerShell shell = Shell(runspace)) { return shell.AddScript(script).Invoke().ToList(); } });
                        runspace.Debugger.DebuggerStop += OnStop;
                        Execute(runspace);
                        if (_stopping) { end = DebugState.Stopped; }
                    } finally {
                        AppDomain.CurrentDomain.FirstChanceException -= RememberError;
                        lock (_gate) { _runspace = null; }
                    }
                }
            } catch (Exception) when (_stopping) {
                end = DebugState.Stopped;
            } catch (PipelineStoppedException) {
                end = DebugState.Stopped;
            } catch (Exception error) when (!(error is OutOfMemoryException)) {
                end = DebugState.Failed;
                Failure = (error as IContainsErrorRecord)?.ErrorRecord ?? new ErrorRecord(error, "DebuggedScriptFailed", ErrorCategory.NotSpecified, _target.Path);
                Write(Describe(Failure), "err");
            }
            _host.Screen.FlushPartial();
            Progress = null;
            Raise(() => { State = end; Ended?.Invoke(); }, settles: true);
        }

        private static System.Management.Automation.PowerShell Shell(Runspace runspace) {
            System.Management.Automation.PowerShell shell = System.Management.Automation.PowerShell.Create();
            shell.Runspace = runspace;
            return shell;
        }

        private void Execute(Runspace runspace) {
            using (System.Management.Automation.PowerShell shell = Shell(runspace)) {
                if (_target.Block == null) { shell.AddCommand(_target.Path); }
                else { shell.AddScript("param($ConsoleBlock, $ConsoleArguments, $ConsoleParameters) & $ConsoleBlock @ConsoleArguments @ConsoleParameters"); }
                if (_target.Block == null) {
                    if (_options.Parameters != null) { shell.AddParameters(_options.Parameters); }
                    foreach (object argument in _options.Arguments ?? Array.Empty<object>()) { shell.AddArgument(argument); }
                } else {
                    shell.AddArgument(_target.Block).AddArgument(_options.Arguments ?? Array.Empty<object>()).AddArgument(_options.Parameters ?? new Hashtable());
                }
                // A native program directly before Out-Default writes to the console itself, over the screen. A command in
                // between makes PowerShell read its output instead.
                // It also keeps what the script returned, up to the point where it ended.
                shell.AddCommand(new CmdletInfo(CollectorName, typeof(DebugOutputCollector)));
                if (_options.PassThru) { shell.AddParameter("Into", _results); }
                shell.AddCommand("Microsoft.PowerShell.Core\\Out-Default");
                shell.Streams.Error.DataAdded += (sender, added) => Write(Describe(((PSDataCollection<ErrorRecord>)sender!)[added.Index]), "err");
                lock (_gate) {
                    if (_stopping) { throw new PipelineStoppedException(); }
                    _shell = shell;
                    if (_options.StopAtStart || _pauseRequested || _syncRequested) { runspace.Debugger.SetDebuggerStepMode(true); }
                }
                try {
                    shell.Invoke();
                } finally {
                    lock (_gate) { _shell = null; }
                }
            }
        }

        // The error is not in $Error yet when $StackTrace is written, so remember what was thrown on this runspace's thread.
        private void RememberError(object? sender, FirstChanceExceptionEventArgs thrown) {
            if (!_evaluating && ReferenceEquals(Thread.CurrentThread, _thread) && !(thrown.Exception is PipelineStoppedException)) { _lastError = thrown.Exception; }
        }

        private void OnStop(object? sender, DebuggerStopEventArgs stop) {
            if (_stopping) { stop.ResumeAction = DebuggerResumeAction.Stop; return; }
            Debugger debugger = (Debugger)sender!;
            // Loading a module evaluates its manifest, which is data: there is nothing to step through.
            if (stop.Breakpoints.Count == 0 && stop.InvocationInfo?.ScriptName?.EndsWith(".psd1", StringComparison.OrdinalIgnoreCase) == true) {
                stop.ResumeAction = _stoppedBefore && !_pauseRequested && !_syncRequested ? _action : DebuggerResumeAction.StepInto;
                return;
            }
            Exception? error = _lastError;
            _evaluating = true;
            try {
                Sync(script => Invoke(debugger, script));
                bool failed = stop.Breakpoints.OfType<VariableBreakpoint>().Any(IsErrorBreakpoint);
                bool other = stop.Breakpoints.Any(breakpoint => !(breakpoint is VariableBreakpoint variable && IsErrorBreakpoint(variable)));
                bool synced = _syncRequested;
                bool paused = _pauseRequested;
                _syncRequested = _pauseRequested = false;
                // The same exception reports again in every caller it passes through; the first stop is the one that matters.
                bool repeated = failed && !other && !paused && error != null && ReferenceEquals(error, _reportedError);
                if (repeated || (synced && !paused && !failed && !other)) { stop.ResumeAction = _action; return; }
                DebugFrame[] frames = Frames(debugger);
                // Only the line that starts a script block is left: step into the block, and past that line when the block ends.
                if (frames.Length == 0) { stop.ResumeAction = _stoppedBefore ? DebuggerResumeAction.Continue : DebuggerResumeAction.StepInto; return; }
                _frames = frames;
                if (failed) { _reportedError = error; }
                DebugStopReason reason = failed ? DebugStopReason.Error : other ? DebugStopReason.Breakpoint : paused ? DebugStopReason.Pause
                    : !_stoppedBefore && _options.StopAtStart ? DebugStopReason.Start : DebugStopReason.Step;
                _stoppedBefore = true;
                _host.Screen.FlushPartial();
                DebugStop happened = new DebugStop(reason, frames, failed && error != null ? Message(error) : null);
                Raise(() => { State = DebugState.Paused; Paused?.Invoke(happened); }, settles: true);
                while (true) {
                    DebuggerResumeAction? action;
                    try { action = _jobs.Take()(debugger); }
                    catch (Exception failure) when (!(failure is OutOfMemoryException)) { Write(Message(failure), "err"); continue; }
                    if (!action.HasValue) { continue; }
                    stop.ResumeAction = _action = action.Value;
                    return;
                }
            } finally { _evaluating = false; }
        }

        private bool IsErrorBreakpoint(VariableBreakpoint breakpoint) => ReferenceEquals(breakpoint, _errorBreakpoint?.BaseObject);

        private DebugFrame[] Frames(Debugger debugger) => Invoke(debugger, "Microsoft.PowerShell.Utility\\Get-PSCallStack")
            .Select(item => item.BaseObject).OfType<CallStackFrame>().Select(frame => new DebugFrame(frame, _target))
            // The line that starts a script block belongs to the debugger.
            .Where(frame => frame.Path != null || !frame.Text.StartsWith("param($ConsoleBlock,", StringComparison.Ordinal)).ToArray();

        private static List<PSObject> Invoke(Debugger debugger, string script) {
            PSCommand command = new PSCommand();
            command.AddScript(script);
            using (PSDataCollection<PSObject> output = new PSDataCollection<PSObject>()) {
                debugger.ProcessCommand(command, output);
                return output.ReadAll().ToList();
            }
        }

        // Runs on the script's thread. A disabled breakpoint is simply not set in PowerShell.
        private void Sync(Func<string, List<PSObject>> run) {
            Dictionary<string, DebugBreakpoint> wanted = new Dictionary<string, DebugBreakpoint>(StringComparer.Ordinal);
            foreach (DebugBreakpoint breakpoint in _wanted) { if (breakpoint.Enabled) { wanted[breakpoint.Key] = breakpoint; } }
            _refused.RemoveWhere(key => !wanted.ContainsKey(key));
            foreach (string key in _applied.Keys.Where(key => !wanted.ContainsKey(key)).ToArray()) { Remove(run, _applied[key]); _applied.Remove(key); }
            foreach (KeyValuePair<string, DebugBreakpoint> add in wanted) {
                if (_applied.ContainsKey(add.Key)) { continue; }
                string script = "Microsoft.PowerShell.Utility\\Set-PSBreakpoint -Script " + Quote(WildcardPattern.Escape(add.Value.Path)) + " -Line " + add.Value.Line.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (add.Value.Condition != null) { script += " -Action ([scriptblock]::Create(" + Quote("if (" + add.Value.Condition + "\n) { break }") + "))"; }
                Breakpoint? set = null;
                string reason = string.Empty;
                try {
                    List<PSObject> output = run(script);
                    set = output.Select(item => item?.BaseObject).OfType<Breakpoint>().FirstOrDefault();
                    // A stopped script answers with the error among the output.
                    if (output.Select(item => item?.BaseObject).OfType<ErrorRecord>().FirstOrDefault() is ErrorRecord refusal) { reason = ": " + Describe(refusal); }
                }
                catch (Exception error) when (!(error is OutOfMemoryException || error is PipelineStoppedException)) { reason = ": " + Message(error); }
                if (set != null) { _applied[add.Key] = PSObject.AsPSObject(set); }
                else if (_refused.Add(add.Key)) {
                    Write("PowerShell could not set the breakpoint at " + _target.NameOf(add.Value.Path) + ":" + add.Value.Line.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", so the script does not stop there" + reason, "err");
                }
            }
            if (_stopOnError && _errorBreakpoint == null) { _errorBreakpoint = run(ErrorBreakpoint).FirstOrDefault(); }
            else if (!_stopOnError && _errorBreakpoint != null) { Remove(run, _errorBreakpoint); _errorBreakpoint = null; }
        }

        private static void Remove(Func<string, List<PSObject>> run, PSObject breakpoint) =>
            run("Microsoft.PowerShell.Utility\\Remove-PSBreakpoint -Id " + ((Breakpoint)breakpoint.BaseObject).Id.ToString(System.Globalization.CultureInfo.InvariantCulture));

        private static string Quote(string text) => "'" + System.Management.Automation.Language.CodeGeneration.EscapeSingleQuotedStringContent(text) + "'";

        private ExplorerNode Variables(Debugger debugger, DebugFrame frame) {
            OrderedDictionary values = new OrderedDictionary(StringComparer.OrdinalIgnoreCase);
            foreach (PSVariable variable in FrameVariables(debugger, frame).Where(variable => !Automatic.Contains(variable.Name) && !_builtIn.Contains(variable.Name)
                && (variable.Name != "_" || variable.Value != null))
                .OrderBy(variable => variable.Name, StringComparer.OrdinalIgnoreCase)) {
                values["$" + variable.Name] = variable.Value;
            }
            InspectorOptions options = PSFormatting.InspectorOptions(8, 200, null, null);
            options.MaskSecrets = _options.MaskSecrets;
            return new ObjectExplorer(values, options, frame.Command).Root;
        }

        // CallStackFrame.GetFrameVariables knows only the automatic variables of code compiled for debugging, so read the frame's
        // scope. Every scope holds the $MyInvocation of the code that opened it, which is how a frame finds its own; each module
        // has scopes of its own, and a dot-sourced block shares its caller's.
        private IEnumerable<PSVariable> FrameVariables(Debugger debugger, DebugFrame frame) {
            int index = Array.FindIndex(_frames, candidate => ReferenceEquals(candidate, frame));
            if (index <= 0) { return Scope(debugger, null, 0, "*"); }
            for (; index > 0; index--) {
                InvocationInfo at = _frames[index].Native.InvocationInfo;
                foreach (SessionState state in States()) {
                    if (ReferenceEquals(state.PSVariable.GetValue("MyInvocation"), at)) { return Scope(debugger, state, 0, "*"); }
                    for (int scope = 1; scope < 200; scope++) {
                        PSVariable? opened = Scope(debugger, state, scope, "MyInvocation").FirstOrDefault();
                        if (opened == null) { break; }
                        if (ReferenceEquals(opened.Value, at)) { return Scope(debugger, state, scope, "*"); }
                    }
                }
                InvocationInfo inner = _frames[index - 1].Native.InvocationInfo;
                if (inner.InvocationName != "." && !ReferenceEquals(inner, at)) { return Array.Empty<PSVariable>(); }
            }
            return Scope(debugger, null, 0, "*");
        }

        private IEnumerable<SessionState> States() {
            if (_session != null) { yield return _session; }
            foreach (PSModuleInfo module in _frames.Select(frame => Block(frame.Native.InvocationInfo.MyCommand)?.Module).OfType<PSModuleInfo>().Distinct()) {
                if (module.SessionState != null) { yield return module.SessionState; }
            }
        }

        private static ScriptBlock? Block(CommandInfo? command) => command is FunctionInfo function ? function.ScriptBlock
            : command is ScriptInfo script ? script.ScriptBlock : (command as ExternalScriptInfo)?.ScriptBlock;

        // $args keeps names of the debugger's own out of the scope it reads.
        private static PSVariable[] Scope(Debugger debugger, SessionState? state, int scope, string name) {
            PSCommand command = new PSCommand();
            const string Read = "Microsoft.PowerShell.Utility\\Get-Variable -Scope $args[0] -Name $args[1] -ErrorAction Ignore";
            if (state == null) { command.AddScript(Read); }
            else { command.AddScript(". $args[2] { " + Read + " } $args[0] $args[1]"); }
            command.AddArgument(scope).AddArgument(name);
            if (state != null) { command.AddArgument(new PSModuleInfo(false) { SessionState = state }); }
            using (PSDataCollection<PSObject> output = new PSDataCollection<PSObject>()) {
                try { debugger.ProcessCommand(command, output); }
                catch (RuntimeException) { return Array.Empty<PSVariable>(); }
                return output.ReadAll().Select(item => item?.BaseObject).OfType<PSVariable>().ToArray();
            }
        }

        // Reads what the tree will draw while still on the script's thread; nodes keep what they read.
        private static void Warm(ExplorerNode parent, ICollection<string> open, ICollection<string> revealed, List<ExplorerNode> expanded) {
            foreach (ExplorerNode node in parent.Children) {
                node.Revealed = revealed.Contains(node.Path);
                node.DisplayValue();
                if (node.CanExpand && open.Contains(node.Path)) { expanded.Add(node); Warm(node, open, revealed, expanded); }
            }
        }

        private static string Message(Exception error) => (error as IContainsErrorRecord)?.ErrorRecord?.ToString() ?? error.Message;

        private string Describe(ErrorRecord error) {
            InvocationInfo? at = error.InvocationInfo;
            string where = at == null || at.ScriptLineNumber <= 0 ? "" : " (" + (string.IsNullOrEmpty(at.ScriptName) ? "line " : _target.NameOf(at.ScriptName) + ":") + at.ScriptLineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
            return error + where;
        }
    }
}
