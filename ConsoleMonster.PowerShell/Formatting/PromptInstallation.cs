using System;
using System.Collections.Generic;
using System.IO;
using System.Management.Automation;
using System.Management.Automation.Host;
using System.Management.Automation.Language;
using System.Reflection;
using System.Resources;
using System.Management.Automation.Runspaces;
using ConsoleMonster.Prompts;
using ConsoleMonster.Canvas;
using ConsoleMonster.Localization;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>Owns the global prompt slot, its original script block, and one bounded git cache.</summary>
    internal sealed partial class PromptInstallation {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly ResourceManager Messages = new ResourceManager("ConsoleMonster.PowerShell.Formatting.PromptMessages", typeof(PromptInstallation).Assembly);
        private readonly SessionState _session;
        private readonly PSModuleInfo _module;
        private readonly ScriptBlock? _saved;
        private FunctionInfo? _original;
        private readonly PromptEngine _segmentsEngine = new PromptEngine();
        private readonly PromptHostSnapshot _snapshot;
        private readonly NativeFormattingProperties _editorProperties = new NativeFormattingProperties();
        private readonly object _engine;
        private readonly PropertyInfo _success;
        private readonly PropertyInfo _position;
        private ScriptBlock? _installed;
        private bool _removed;
        private PromptConfiguration _configuration = new PromptConfiguration();
        private readonly List<PSObject> _editors = new List<PSObject>();
        private string? _continuation;
        private int? _extraPromptLines;

        private PromptInstallation(PSCmdlet cmdlet, object engine, PropertyInfo success, PropertyInfo position) {
            _session = cmdlet.SessionState;
            _module = cmdlet.MyInvocation.MyCommand.Module;
            _saved = FormatCommandInstallation.GlobalFunction(_session, "prompt");
            _engine = engine;
            _success = success;
            _position = position;
            _snapshot = new PromptHostSnapshot(_session, Runspace.DefaultRunspace, engine);
            _segmentsEngine.Changed += OnSegmentChanged;
        }

        internal static bool Install(PSCmdlet cmdlet, ConsoleFormattingOptions options) {
            FormattingSessionState state = FormattingSessionState.Current;
            PromptConfiguration configuration = PromptSettings.Effective(state, cmdlet.WriteWarning);
            if (state.Prompt != null) { state.Prompt.Configure(cmdlet, configuration); return true; }
            ScriptBlock? original = FormatCommandInstallation.GlobalFunction(cmdlet.SessionState, "prompt");
            // Leave native binding and pipeline lifecycle intact for signatures a display-only wrapper cannot proxy.
            ScriptBlockAst? ast = original?.Ast as ScriptBlockAst ?? (original?.Ast as FunctionDefinitionAst)?.Body;
            if (ast != null && (ast.DynamicParamBlock != null || ast.ProcessBlock != null
                || ast.Find(node => node is VariableExpressionAst variable && (variable.VariablePath.UserPath.Equals("input", StringComparison.OrdinalIgnoreCase)
                    || variable.VariablePath.UserPath.EndsWith(":input", StringComparison.OrdinalIgnoreCase)), true) != null
                || HasPipelineParameters(ast))) {
                cmdlet.WriteWarning(Message("NativePromptSignature"));
                return false;
            }
            string definition = original?.ToString() ?? string.Empty;
            if (!options.Force && (definition.IndexOf("oh-my-posh", StringComparison.OrdinalIgnoreCase) >= 0
                || definition.IndexOf("oh_my_posh", StringComparison.OrdinalIgnoreCase) >= 0
                || definition.IndexOf("starship", StringComparison.OrdinalIgnoreCase) >= 0
                || cmdlet.SessionState.PSVariable.Get("global:STARSHIP_SESSION_KEY") != null
                || cmdlet.SessionState.PSVariable.Get("global:POSH_SESSION_ID") != null
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("POSH_SESSION_ID"))
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STARSHIP_SESSION_KEY")))) {
                cmdlet.WriteWarning(Message("ProtectedPrompt"));
                return false;
            }
            // Preserve the original prompt's input status too. Unknown engines retain their existing prompt.
            object? intrinsics = cmdlet.SessionState.PSVariable.GetValue("ExecutionContext");
            object? engine = intrinsics?.GetType().GetField("_context", Flags)?.GetValue(intrinsics);
            PropertyInfo? success = engine?.GetType().GetProperty("QuestionMarkVariableValue", Flags);
            PropertyInfo? position = typeof(InvocationInfo).GetProperty("ScriptPosition", Flags);
            ConstructorInfo? copy = typeof(FunctionInfo).GetConstructor(Flags, null, new[] { typeof(FunctionInfo) }, null);
            if (engine == null || success == null || !success.CanRead || !success.CanWrite || copy == null || position == null || !position.CanRead) {
                cmdlet.WriteWarning(Message("UnsupportedEngine"));
                return false;
            }
            PromptInstallation installation = new PromptInstallation(cmdlet, engine, success, position);
            try {
                string resource;
                using (Stream stream = typeof(PromptInstallation).Assembly.GetManifestResourceStream("ConsoleMonster.PowerShell.Formatting.PromptFunction.ps1")
                    ?? throw new InvalidOperationException(Message("MissingResource")))
                using (StreamReader reader = new StreamReader(stream)) { resource = reader.ReadToEnd(); }
                // Set-Item mutates the existing FunctionInfo. Retain separate native metadata so dispatch
                // keeps the original function identity, closure, parameters and caller error pipeline.
                FunctionInfo? function = cmdlet.InvokeCommand.GetCommand("global:prompt", CommandTypes.Function) as FunctionInfo;
                installation._original = function == null ? null : (FunctionInfo)copy.Invoke(new object[] { function });
                CommandMetadata? metadata = installation._original == null ? null : new CommandMetadata(installation._original);
                resource = resource.Replace("__BINDING__", metadata == null ? string.Empty : ProxyCommand.GetCmdletBindingAttribute(metadata))
                    .Replace("__PARAMETERS__", metadata == null ? string.Empty : ProxyCommand.GetParamBlock(metadata))
                    .Replace("__ARGUMENTS__", installation._original?.CmdletBinding == true ? string.Empty : "@__cmArguments");
                Func<bool, InvocationInfo, PSHost, object[], Invocation> invoke = installation.Invoke;
                ScriptBlock prompt = (ScriptBlock)ScriptBlock.Create(resource).Invoke(invoke, installation._original?.CmdletBinding == true)[0].BaseObject;
                FormatCommandInstallation.SetGlobalFunction(cmdlet.SessionState, "prompt", prompt);
                installation._installed = FormatCommandInstallation.GlobalFunction(cmdlet.SessionState, "prompt");
                state.Prompt = installation;
                installation.Configure(cmdlet, configuration);
                return true;
            } catch {
                if (ReferenceEquals(state.Prompt, installation)) { Remove(state); }
                else { installation.DisposeEditor(); }
                throw;
            }
        }

        internal void Configure(PSCmdlet cmdlet, PromptConfiguration configuration) {
            ReleaseInput();
            RestoreEditor();
            _editors.Clear();
            _continuation = null;
            if (!OwnsPrompt()) { return; }
            _configuration = configuration;
            try {
                var profile = Terminal.GetCurrentProfile();
                ConfigureInput(cmdlet, profile);
                if (_configuration.Layout != PromptLayout.TwoLine) { return; }
                _continuation = ReadLineFormattingInstallation.MayStyle(cmdlet, profile)
                    ? ShellPrompt.Continuation(new RenderContext(profile, Terminal.Theme)) : null;
                foreach (PSObject editor in ReadLineFormattingInstallation.LoadedOptions(cmdlet)) {
                    _editors.Add(editor);
                }
                SetEditorPrompt(System.Linq.Enumerable.Any(System.Linq.Enumerable.Concat(_configuration.Left, _configuration.Right), name => name != "status") ? 1 : 0);
            } catch (Exception error) when (NativeFormattingProperties.Unavailable(error) || error is TargetInvocationException) {
                ReleaseInput();
                // The shell prompt still works when the optional editor cannot expose its options.
            }
        }

        private void SetEditorPrompt(int count) {
            if (_extraPromptLines == count || _editors.Count == 0) { return; }
            foreach (PSObject editor in _editors) {
                if (!_extraPromptLines.HasValue) { _editorProperties.Set(editor, "ContinuationPrompt", _continuation); }
                _editorProperties.Set(editor, "ExtraPromptLineCount", count);
            }
            _extraPromptLines = count;
        }

        private void RestoreEditor() {
            _editorProperties.Restore(preserveExternalChanges: true);
            _extraPromptLines = null;
        }

        internal bool OwnsPrompt() {
            ScriptBlock? current = FormatCommandInstallation.GlobalFunction(_session, "prompt");
            return current != null && current.ToString() == _installed?.ToString();
        }

        private static string Message(string key) => Messages.GetString(key, LabelLanguage.Default) ?? key;

        private static bool HasPipelineParameters(ScriptBlockAst ast) {
            if (ast.ParamBlock == null) { return false; }
            foreach (ParameterAst parameter in ast.ParamBlock.Parameters) {
                foreach (AttributeBaseAst attribute in parameter.Attributes) {
                    if (!(attribute is AttributeAst binding)) { continue; }
                    foreach (NamedAttributeArgumentAst argument in binding.NamedArguments) {
                        if (argument.ArgumentName.Equals("ValueFromPipeline", StringComparison.OrdinalIgnoreCase)
                            || argument.ArgumentName.Equals("ValueFromPipelineByPropertyName", StringComparison.OrdinalIgnoreCase)) { return true; }
                    }
                }
            }
            return false;
        }

        private Invocation Invoke(bool succeeded, InvocationInfo invocation, PSHost host, object[] stack) {
            Invocation frame = new Invocation(this, succeeded, invocation);
            try {
                int redraw = System.Threading.Volatile.Read(ref _redraw);
                if (!_removed && redraw != 0 && _lastSnapshot is PromptContext previous) {
                    frame.Text = RenderPrompt(previous, reprint: true, transient: redraw == 2);
                    return frame;
                }
                bool shellPrompt = !_removed && IsHostPromptCall(invocation, host, stack);
                if (shellPrompt) { Sessions.ShellOutputClient.Current?.Mark(Sessions.ShellTranscript.End); }
                if (!shellPrompt || !DirectHost(host)) {
                    if (shellPrompt && _extraPromptLines.HasValue) { RestoreEditor(); }
                    if (_original == null) { frame.Text = NativePrompt(); }
                    return frame;
                }
                frame.Text = EvaluatePrompt(succeeded);
                return frame;
            } catch { frame.Restore(); throw; }
        }

        private string EvaluatePrompt(bool succeeded) {
            PromptContext context = _snapshot.Capture(_configuration, _segmentsEngine, succeeded);
            _hint = null;
            _lastSnapshot = context;
            _awaitingInput = true;
            _repaints.Reset();
            System.Threading.Interlocked.Exchange(ref _hintRepaints, 0);
            _segmentsEngine.Refresh(context, _configuration);
            return RenderPrompt(context, reprint: false, transient: false);
        }

        // One frame per call also protects recursive/nested native prompt evaluation. Its public members
        // are consumed only by the embedded PowerShell closure; the type is not a module API.
        internal sealed class Invocation {
            private readonly PromptInstallation _owner;
            private readonly bool _succeeded;
            private readonly PSVariable? _lastExit;
            private readonly object? _exitValue;
            private readonly IScriptExtent _callsite;
            internal Invocation(PromptInstallation owner, bool succeeded, InvocationInfo invocation) {
                _owner = owner;
                _succeeded = succeeded;
                _lastExit = owner._session.PSVariable.Get("global:LASTEXITCODE");
                _exitValue = _lastExit?.Value;
                _callsite = invocation.DisplayScriptPosition ?? (IScriptExtent)owner._position.GetValue(invocation, null)!;
            }
            public string? Text { get; internal set; }
            private void PrepareOriginal() => _owner._success.SetValue(_owner._engine, _succeeded, null);
            public FunctionInfo? Original() { PrepareOriginal(); return _owner._original; }
            public ScriptBlock AtCaller(ScriptBlock template) {
                // Let the native engine create and format errors at the actual caller's extent.
                // The saved body and error records are untouched; only this dispatch command is mapped.
                CommandAst command = (CommandAst)((PipelineAst)((ScriptBlockAst)template.Ast).EndBlock.Statements[0]).PipelineElements[0];
                List<CommandElementAst> elements = new List<CommandElementAst>();
                foreach (CommandElementAst element in command.CommandElements) { elements.Add((CommandElementAst)element.Copy()); }
                CommandAst mapped = new CommandAst(_callsite, elements, command.InvocationOperator, null);
                PipelineAst pipeline = new PipelineAst(_callsite, new CommandBaseAst[] { mapped });
                StatementBlockAst statements = new StatementBlockAst(_callsite, new StatementAst[] { pipeline }, null);
                NamedBlockAst end = new NamedBlockAst(_callsite, TokenKind.End, statements, true);
                return new ScriptBlockAst(_callsite, null, null, null, end, null).GetScriptBlock();
            }
            public void Restore() {
                if (_lastExit != null) {
                    if (!Equals(_lastExit.Value, _exitValue)) { _lastExit.Value = _exitValue; }
                    if (!ReferenceEquals(_owner._session.PSVariable.Get("global:LASTEXITCODE"), _lastExit)) { _owner._session.PSVariable.Set(_lastExit); }
                } else if (_owner._session.PSVariable.Get("global:LASTEXITCODE") != null) {
                    _owner._session.PSVariable.Remove("global:LASTEXITCODE");
                }
                PrepareOriginal();
            }
        }

        private string NativePrompt() => "PS " + _session.Path.CurrentLocation + new string('>', Convert.ToInt32(_session.PSVariable.GetValue("nestedPromptLevel")) + 1) + " ";

        private bool IsHostPromptCall(InvocationInfo invocation, PSHost host, object[] stack) {
            if (host.Name != "ConsoleHost" || Console.IsOutputRedirected || Console.IsInputRedirected
                || invocation.InvocationName != "prompt" || !string.IsNullOrEmpty(invocation.ScriptName) || invocation.PipelineLength != 1) {
                return false;
            }
            // A debugger stop invokes the command by name without a source line or caller script.
            string line = (invocation.Line ?? string.Empty).Trim();
            if (line.Length == 0) { return _snapshot.Debugging && stack.Length <= 1; }
            if (line != "prompt") { return false; }
            if (stack.Length <= 2) { return true; }
            object parent = stack[1] is PSObject wrapped ? wrapped.BaseObject : stack[1];
            return _snapshot.IsNested && parent is CallStackFrame caller && caller.FunctionName == "<ScriptBlock>"
                && string.IsNullOrEmpty(caller.InvocationInfo?.InvocationName);
        }

        private bool DirectHost(PSHost host) =>
            _session.PSVariable.GetValue("PSSenderInfo") == null
                && Terminal.IsConsole(Terminal.Target) && !Terminal.GetCurrentProfile().IsContinuousIntegration
                && FormatCommandRouter.IsUnrecorded(host);

        internal IReadOnlyList<PromptSegmentReading> Readings => _segmentsEngine.Readings;

        internal void DisposeEditor() {
            ReleaseInput();
            _segmentsEngine.Dispose();
            RestoreEditor();
        }

        internal static void Remove(FormattingSessionState state) {
            PromptInstallation? installation = state.Prompt;
            if (installation == null) { return; }
            installation._removed = true;
            installation.DisposeEditor();
            if (installation.OwnsPrompt()) {
                if (installation._saved == null) { FormatCommandInstallation.RemoveGlobalFunction(installation._module, "prompt"); }
                else { FormatCommandInstallation.SetGlobalFunction(installation._session, "prompt", installation._saved); }
            }
            state.Prompt = null;
        }
    }
}
