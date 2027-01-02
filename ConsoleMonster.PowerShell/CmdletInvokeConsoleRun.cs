using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;
using System.Management.Automation.Runspaces;
using System.Text;
using System.Threading;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.PowerShell.Display;

namespace ConsoleMonster.PowerShell {
    /// <summary>Runs a script block for every input item, optionally in parallel, with a live view of the run.</summary>
    /// <remarks><para>In GitHub Actions, Azure Pipelines and GitLab CI, sequential items enclose their work and result in a collapsible log group. Parallel items group each completed result atomically; independently emitted worker output keeps its existing routing. CONSOLEMONSTER_CI=none disables provider groups.</para>
    /// <para type="description">$_ is the item, as in ForEach-Object. While it runs, a live view shows a summary line (done of total, percentage, time left, counts), one cell per item, the running items with their elapsed time and the failures; without an interactive console (redirected output, CI, a job) it prints one line per finished item and a summary instead. The output is the script block's ordinary output, in input order (or as each item finishes with -Unordered); an item's errors are written as error records and mark it as failed. While the live view is showing, ordinary output and native stream records are delivered when it ends. With -Parallel, while the live view is showing, host messages, warnings, information, verbose and debug messages, and errors also appear immediately in its log; Write-Progress appears in an activity list, with independent parent and child activities per worker. Without -Parallel, progress bars from the script block are hidden while the live view is showing. Without -Parallel the items run one at a time in the caller's scope, as with ForEach-Object, so variables set in the script block stay. -Parallel runs up to -ThrottleLimit items at a time in their own runspaces on Windows PowerShell 5.1 and PowerShell 7: variables of the caller are passed with $using:name, and -TimeoutSeconds stops an item that runs too long. -Label sets each item's label: a property name or a script block. -RetryCount runs a failed or timed-out item again (after -RetryDelaySeconds); only the last attempt's output and errors are kept, the item's cell shows the retry and the summary counts retried items. Ctrl+C stops the run: running items are stopped and the rest are counted as skipped.</para></remarks>
    /// <example>
    ///   <para>Inspect two records in parallel. The pipeline supplies one record per invocation of ScriptBlock. Label reads Name for the dashboard, while ScriptBlock returns the uppercased name to the PowerShell pipeline. ThrottleLimit is an upper bound, so this example starts at most two workers.</para>
    ///   <code>
    /// $servers = @(
    ///     [pscustomobject]@{ Name = 'web01' }
    ///     [pscustomobject]@{ Name = 'web02' }
    /// )
    /// $servers | Invoke-ConsoleRun -Parallel -ThrottleLimit 8 -Label 'Name' -ScriptBlock { $_.Name.ToUpperInvariant() }</code>
    /// </example>
    /// <example>
    /// <para>Separate successful results from error records, as in patch-progress. SilentlyContinue suppresses the error display from the cmdlet's error stream, while ErrorVariable retains the error record. A live dashboard can still show the worker error in its log. The other preview checks return ordinary PowerShell objects. The sample makes no changes to any host.</para>
    /// <code>
    /// $servers = @('web-01', 'web-02', 'web-03')
    /// $runOptions = @{
    ///     Parallel = $true
    ///     ThrottleLimit = 3
    ///     TimeoutSeconds = 3
    ///     ErrorAction = 'SilentlyContinue'
    ///     ErrorVariable = 'failures'
    ///     ScriptBlock = {
    ///         if ($_ -eq 'web-03') { throw "$_ restart check failed" }
    ///         [pscustomobject]@{ Host = $_; Message = "$_ preview passed" }
    ///     }
    /// }
    /// $results = @($servers | Invoke-ConsoleRun @runOptions)
    /// $results
    /// $failures</code>
    /// </example>
    /// <example>
    /// <para>Read the full patch-progress example, which uses Invoke-ConsoleRun and renders a report from the retained successes and failures.</para>
    /// <code>Get-ConsoleDemo -Slug 'patch-progress' | Select-Object -ExpandProperty Source</code>
    /// </example>
    /// <example>
    ///   <para>Read up to five filenames sequentially. Each invocation sees the current FileInfo as $_ and emits its Name. Without Parallel, the script runs in the caller's scope.</para>
    ///   <code>
    /// Get-ChildItem -File | Select-Object -First 5 | Invoke-ConsoleRun -ScriptBlock { $_.Name }</code>
    /// </example>
    /// <example>
    ///   <para>Simulate a forty-host patch wave like the parallel-patch gallery demo. Up to eight items run at once with a ten-second limit per item in this example. Label maps each number to a display name. The synthetic failures on items 13, 26 and 39 produce error records and mark those items as failed.</para>
    ///   <code>
    /// $runOptions = @{
    ///     Parallel = $true
    ///     ThrottleLimit = 8
    ///     TimeoutSeconds = 10
    ///     Title = 'Patching web farm'
    ///     Label = { 'web{0:d2}' -f $_ }
    ///     ScriptBlock = {
    ///         Start-Sleep -Milliseconds (Get-Random -Minimum 200 -Maximum 1500)
    ///         if ($_ % 13 -eq 0) { throw ('web{0:d2} did not come back after the reboot' -f $_) }
    ///     }
    /// }
    /// 1..40 | Invoke-ConsoleRun @runOptions</code>
    /// </example>
    /// <example>
    ///   <para>Configure up to two retries with a five-second delay after a failed attempt. The sample emits a message and succeeds on its first attempt. Use the same settings around a script block that can fail to exercise the retry path.</para>
    ///   <code>
    /// $servers = @(
    ///     [pscustomobject]@{ Name = 'server01' }
    ///     [pscustomobject]@{ Name = 'server02' }
    /// )
    /// $runOptions = @{
    ///     Parallel = $true
    ///     RetryCount = 2
    ///     RetryDelaySeconds = 5
    ///     Label = 'Name'
    ///     ScriptBlock = { "Would restart $($_.Name)" }
    /// }
    /// $servers | Invoke-ConsoleRun @runOptions</code>
    /// </example>
    [Cmdlet(VerbsLifecycle.Invoke, "ConsoleRun", HelpUri = "https://consolemonster.dev/powershell/commands/invoke-consolerun/")]

    public sealed class CmdletInvokeConsoleRun : PSCmdlet {
        private readonly List<PSObject> _items = new List<PSObject>();
        private volatile bool _stopping;
        private readonly List<System.Management.Automation.PowerShell> _inFlight = new List<System.Management.Automation.PowerShell>();

        /// <summary><para type="description">The items (pipeline input). Without any input the script block runs once.</para></summary>
        [Parameter(ValueFromPipeline = true)]
        public PSObject? InputObject { get; set; }

        /// <summary><para type="description">The script block run for each item. The item is $_, and the first argument of a param() block.</para></summary>
        [Parameter(Mandatory = true, Position = 0)]
        public ScriptBlock ScriptBlock { get; set; } = null!;

        /// <summary><para type="description">Runs items at the same time, each in its own runspace (pass caller variables with $using:name).</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Parallel { get; set; }

        /// <summary><para type="description">How many items run at the same time with -Parallel (default 5).</para></summary>
        [Parameter]
        [ValidateRange(1, 1024)]
        [PSDefaultValue(Help = "5")]
        public int ThrottleLimit { get; set; } = 5;

        /// <summary><para type="description">Seconds an item may run with -Parallel before it is stopped and counted as failed (default no limit; ignored with a warning without -Parallel).</para></summary>
        [Parameter]
        [ValidateRange(0, 864000)]
        [PSDefaultValue(Help = "0")]
        public double TimeoutSeconds { get; set; }

        /// <summary><para type="description">How many more times a failed or timed-out item runs before it counts as failed (default 0).</para></summary>
        [Parameter]
        [ValidateRange(0, 100)]
        [PSDefaultValue(Help = "0")]
        public int RetryCount { get; set; }

        /// <summary><para type="description">Seconds to wait before each retry (default 0).</para></summary>
        [Parameter]
        [ValidateRange(0, 86400)]
        [PSDefaultValue(Help = "0")]
        public double RetryDelaySeconds { get; set; }

        /// <summary><para type="description">Writes each item's output as soon as it finishes instead of in input order (when the live view is not showing).</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Unordered { get; set; }

        /// <summary><para type="description">Each item's label in the view: a property name or a script block ($_ is the item). Default a name-like property, or the item's text.</para></summary>
        [Parameter]

        public object? Label { get; set; }

        /// <summary><para type="description">A title above the live view (markup).</para></summary>
        [Parameter]
        public object? Title { get; set; }

        /// <summary><para type="description">Disables live redraws and uses append-only output.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoLive { get; set; }

        /// <summary><para type="description">Disables animation and limits live redraws to once a second without changing the layout. Accessible mode always enables reduced motion.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter ReducedMotion { get; set; }

        /// <inheritdoc />
        protected override void ProcessRecord() {
            if (InputObject != null) {
                _items.Add(InputObject);
            }
        }

        // Without input at all the block runs once; an empty pipeline has nothing to run for.
        private bool RunsOnce => _items.Count == 0 && !MyInvocation.ExpectingInput && !MyInvocation.BoundParameters.ContainsKey(nameof(InputObject));

        /// <inheritdoc />
        protected override void EndProcessing() {
            bool once = RunsOnce;
            // A single run has no item to give a param() block, which keeps its defaults.
            bool named = !once && PSUsing.HasParameters(ScriptBlock);
            if (once) { _items.Add(null!); }
            if (_items.Count == 0) {
                return;
            }
            if (TimeoutSeconds > 0 && !Parallel.IsPresent) {
                WriteWarning("-TimeoutSeconds applies to -Parallel runs only; the items run without a time limit.");
            }
            Capabilities.TerminalProfile profile = Terminal.GetCurrentProfile();
            bool live = ContinuousIntegration.Provider == ContinuousIntegrationProvider.None && !NoLive.IsPresent && !HostOutput.UseHost(this, profile) && profile.Mode == Capabilities.OutputMode.Interactive;
            // Built before the view starts, so an unsupported $using: fails without drawing a run first.
            Hashtable usings = new Hashtable(StringComparer.OrdinalIgnoreCase);
            string? parallelScript = Parallel.IsPresent ? ParallelScript(usings, named) : null;
            // While the view is live every output (objects that may print further down the pipeline, errors, warnings)
            // waits until it ends, so nothing prints inside the view.
            bool hold = live;
            RunOptions options = new RunOptions {
                GroupCompletions = Parallel.IsPresent,
                Title = Title != null ? PSText.Markup(Title) : null,
                Live = live,
                RetryCount = RetryCount,
                RetryDelay = TimeSpan.FromSeconds(RetryDelaySeconds),
                Session = new LiveSessionOptions { ReducedMotion = MyInvocation.BoundParameters.ContainsKey(nameof(ReducedMotion)) ? (bool?)ReducedMotion.IsPresent : null, Mode = LiveMode.Inline, PrintFinalState = true, HandleCancelKey = false },
                Print = line => HostOutput.WriteHostLine(this, line)
            };
            List<string> labels = once ? new List<string> { OnceLabel() } : _items.Select(LabelOf).ToList();
            Writer writer = new Writer(Unordered.IsPresent, hold);
            using (RunMonitor monitor = new RunMonitor(_items.Count, options)) {
                if (parallelScript != null) {
                    RunParallel(monitor, labels, writer, parallelScript, usings);
                } else {
                    RunSequential(monitor, labels, writer, live, named);
                }
            }
            writer.Flush(true);
        }

        /// <inheritdoc />
        protected override void StopProcessing() {
            _stopping = true;
            lock (_inFlight) {
                foreach (System.Management.Automation.PowerShell ps in _inFlight) {
                    try {
                        ps.BeginStop(null, null);
                    } catch (Exception ex) when (ex is InvalidOperationException || ex is ObjectDisposedException) {
                    }
                }
            }
            base.StopProcessing();
        }

        // A single run without an item is named by -Label, or by the first line of its script.
        private string OnceLabel() {
            object? name = PSText.Unwrap(Label);
            try {
                if (name is ScriptBlock script) { name = LabelText(script, null); }
            } catch (Exception ex) when (!(ex is PipelineStoppedException)) {
                name = null;
            }
            return name is string text && text.Length > 0 ? text : ScriptBlock.ToString().Trim().Split('\r', '\n')[0].Trim();
        }

        private static string LabelText(ScriptBlock script, PSObject? item) {
            Collection<PSObject> result = script.InvokeWithContext(null, new List<PSVariable> { new PSVariable("_", item) });
            return result.Count > 0 ? PSWidgets.ToText(result[0]) : string.Empty;
        }

        private string LabelOf(PSObject item) {
            object? name = Label is PSObject wrapped ? wrapped.BaseObject : Label;
            try {
                if (name is ScriptBlock script) { return LabelText(script, item); }
                if (name is string property && property.Length > 0) {
                    return PSWidgets.ToText(item.Properties[property]?.Value);
                }
            } catch (Exception ex) when (!(ex is PipelineStoppedException)) {
                return PSWidgets.ToText(item.BaseObject);
            }
            return item.BaseObject is string text ? text : Values.ValueShaper.Title(Binding.PSObjectMemberSource.UnwrapPSObject(item) ?? item);
        }

        // One at a time on the pipeline thread, dot-sourced in the caller's scope as ForEach-Object does (variables set in
        // the body stay); every stream is collected so nothing writes over the view, and progress is quiet while it is live.
        private void RunSequential(RunMonitor monitor, List<string> labels, Writer writer, bool quiet, bool named) {
            ScriptBlock sequential = ScriptBlock.Create(SequentialScript);
            for (int i = 0; i < _items.Count; i++) {
                if (_stopping) {
                    break;
                }
                using IDisposable? group = ContinuousIntegration.Provider != ContinuousIntegrationProvider.None
                    ? ContinuousIntegration.Group(labels[i], line => HostOutput.WriteHostLine(this, line)) : null;
                monitor.Started(i, labels[i]);
                Stopwatch watch = Stopwatch.StartNew();
                Collection<PSObject> merged;
                Exception? failure;
                for (int attempt = 1; ; attempt++) {
                    merged = new Collection<PSObject>();
                    failure = null;
                    try {
                        SessionState.InvokeCommand.InvokeScript(false, sequential, null, ScriptBlock, _items[i], quiet, merged, named);
                    } catch (Exception ex) when (!(ex is PipelineStoppedException) && !_stopping) {
                        failure = ex;
                    }
                    if (_stopping || attempt > RetryCount || FailureOf(merged, failure) == null) { break; }
                    monitor.Retrying(i, labels[i], attempt + 1, FailureOf(merged, failure));
                    if (!Pause(RetryDelaySeconds)) { break; }
                }
                if (_stopping) {
                    monitor.Finished(i, StatusKind.Skip, labels[i], watch.Elapsed);
                    break;
                }
                Finish(monitor, writer, i, labels[i], merged, failure, false, watch.Elapsed);
            }
        }

        // Dot-sourced into the caller's scope: it removes its own variables and restores the caller's $ProgressPreference.
        private static readonly string SequentialScript = PSScriptResources.Read("ConsoleRunSequential.ps1");

        // Up to ThrottleLimit items at a time in a runspace pool; completions come back to the pipeline thread.
        private void RunParallel(RunMonitor monitor, List<string> labels, Writer writer, string script, Hashtable usings) {
            TimeSpan? timeout = TimeoutSeconds > 0 ? TimeSpan.FromSeconds(TimeoutSeconds) : (TimeSpan?)null;
            BlockingCollection<int> done = new BlockingCollection<int>();
            Dictionary<int, Flight> flights = new Dictionary<int, Flight>();
            // Items waiting to run again, with the time they may start; an item keeps its index and cell across attempts.
            List<KeyValuePair<int, DateTime>> retries = new List<KeyValuePair<int, DateTime>>();
            int[] attempts = new int[_items.Count];
            RunspaceLocation location = RunspaceLocation.Of(SessionState);
            // Workers must not share the caller's ConsoleHost/CLIXML writer. Merged records are replayed on the pipeline thread.
            using (RunspacePool pool = RunspaceFactory.CreateRunspacePool(InitialSessionState.CreateDefault2())) {
                pool.SetMaxRunspaces(ThrottleLimit);
                pool.SetMinRunspaces(1);
                pool.Open();
                int next = 0;
                int finished = 0;
                while (finished < _items.Count) {
                    while (!_stopping && flights.Count < ThrottleLimit && (next < _items.Count || retries.Exists(entry => entry.Value <= DateTime.UtcNow))) {
                        int ready = retries.FindIndex(entry => entry.Value <= DateTime.UtcNow);
                        int index;
                        if (ready >= 0) { index = retries[ready].Key; retries.RemoveAt(ready); }
                        else { index = next++; }
                        attempts[index]++;
                        System.Management.Automation.PowerShell ps = System.Management.Automation.PowerShell.Create();
                        ps.RunspacePool = pool;
                        location.AddScript(ps, script).AddArgument(_items[index]).AddArgument(usings);
                        Flight flight = new Flight(ps);
                        if (monitor.Session != null) {
                            flight.Capture = new PowerShellStreamCapture(ps, monitor.Session, merged: flight.Output, isolateProgress: true);
                        }
                        flights[index] = flight;
                        lock (_inFlight) {
                            _inFlight.Add(ps);
                        }
                        if (attempts[index] == 1) { monitor.Started(index, labels[index]); }
                        flight.Result = ps.BeginInvoke<PSObject, PSObject>(null, flight.Output, null, ar => {
                            flight.Watch.Stop();
                            done.Add(index);
                        }, null);
                    }
                    if (flights.Count == 0) {
                        if (!_stopping && retries.Count > 0) {
                            // Only delayed retries remain: wait for the next one to become due.
                            Thread.Sleep(50);
                            continue;
                        }
                        // Stopped before every item started: the rest count as skipped.
                        break;
                    }
                    if (timeout.HasValue) {
                        foreach (Flight flight in flights.Values) {
                            if (!flight.TimedOut && flight.Watch.Elapsed > timeout.Value) {
                                flight.TimedOut = true;
                                if (!flight.Result!.IsCompleted) {
                                    try {
                                        flight.Shell.BeginStop(null, null);
                                    } catch (InvalidOperationException) {
                                        // It completed between the check and BeginStop; its recorded deadline still applies.
                                    }
                                }
                            }
                        }
                    }
                    if (!done.TryTake(out int completed, 100)) {
                        continue;
                    }
                    Flight current = flights[completed];
                    // An item can end after its limit and before the limit is looked at again.
                    if (timeout.HasValue && current.Watch.Elapsed > timeout.Value) { current.TimedOut = true; }
                    flights.Remove(completed);
                    lock (_inFlight) {
                        _inFlight.Remove(current.Shell);
                    }
                    Collection<PSObject> merged = new Collection<PSObject>();
                    Exception? failure = null;
                    try {
                        current.Shell.EndInvoke(current.Result!);
                    } catch (Exception ex) {
                        // An item stopped for its timeout (or by Ctrl+C) ends with PipelineStoppedException: that is the
                        // timeout or the stop, not the item's own failure.
                        failure = ex;
                    }
                    foreach (PSObject item in current.Output) {
                        merged.Add(item);
                    }
                    string? retryReason = current.TimedOut ? "timed out after " + Widgets.NumberFormat.Duration(timeout!.Value) : FailureOf(merged, failure);
                    if (!_stopping && retryReason != null && attempts[completed] <= RetryCount) {
                        // Another attempt replaces this one: its output and errors are dropped, the cell shows the retry.
                        monitor.Retrying(completed, labels[completed], attempts[completed] + 1, retryReason);
                        retries.Add(new KeyValuePair<int, DateTime>(completed, DateTime.UtcNow.AddSeconds(RetryDelaySeconds)));
                        current.Capture?.Dispose();
                        current.Shell.Dispose();
                        current.Output.Dispose();
                        continue;
                    }
                    finished++;
                    if (_stopping && !current.TimedOut) {
                        monitor.Finished(completed, StatusKind.Skip, labels[completed], current.Watch.Elapsed);
                    } else if (current.TimedOut) {
                        Finish(monitor, writer, completed, labels[completed], merged, new TimeoutException("timed out after " + Widgets.NumberFormat.Duration(timeout!.Value)), true, current.Watch.Elapsed);
                    } else {
                        Finish(monitor, writer, completed, labels[completed], merged, failure, false, current.Watch.Elapsed);
                    }
                    current.Capture?.Dispose();
                    current.Shell.Dispose();
                    current.Output.Dispose();
                    writer.Flush(false);
                }
            }
        }

        // The message that marks an attempt failed (a terminating error, or an error record other than a native stderr line), or null.
        private static string? FailureOf(Collection<PSObject> merged, Exception? failure) {
            if (failure != null) { return (failure is RuntimeException runtime && runtime.ErrorRecord?.Exception != null ? runtime.ErrorRecord.Exception : failure).Message; }
            foreach (PSObject item in merged) {
                if (item?.BaseObject is ErrorRecord error && !PSStreams.IsNativeErrorLine(error)) { return error.ToString(); }
            }
            return null;
        }

        // Waits between sequential attempts; false when the run is being stopped.
        private bool Pause(double seconds) {
            Stopwatch wait = Stopwatch.StartNew();
            while (wait.Elapsed.TotalSeconds < seconds) {
                if (_stopping) { return false; }
                Thread.Sleep(Math.Min(100, Math.Max(1, (int)((seconds - wait.Elapsed.TotalSeconds) * 1000))));
            }
            return !_stopping;
        }

        // The script for a runspace: $using:name read from the passed table, the body run with $_ as the item, every stream merged.
        private string ParallelScript(Hashtable usings, bool named) {
            CallerVariables.Warn(this, ScriptBlock);
            string block = PSUsing.Rewrite(ScriptBlock, SessionState, usings);
            if (!block.StartsWith("{", StringComparison.Ordinal)) {
                block = "{" + block + "}";
            }
            // A body with its own param() gets the item as its first argument; $_ stays the item in both cases.
            if (named) { block = "{ . " + block + " $_ }"; }
            // Keep the rewritten body in the wrapper's AST so its scope and parameter binding stay unchanged.
            return PSScriptResources.Read("ConsoleRunParallel.ps1").Replace("__CONSOLE_RUN_BODY__", block);
        }

        // Sorts an item's merged streams: output to the writer, errors as error records (they fail the item), the rest re-emitted.
        private void Finish(RunMonitor monitor, Writer writer, int index, string label, Collection<PSObject> merged, Exception? failure, bool timedOut, TimeSpan duration) {
            List<Action> emits = new List<Action>();
            string? message = null;
            foreach (PSObject item in merged) {
                switch (item?.BaseObject) {
                    case null:
                        break;
                    case ErrorRecord native when PSStreams.IsNativeErrorLine(native):
                        // A native tool's stderr line (git, robocopy, curl write progress there): shown as host text,
                        // as PowerShell shows it without redirection; it does not fail the item.
                        string line = Rendering.TextSanitizer.CleanOutput(native.ToString());
                        emits.Add(() => HostOutput.WriteHostLine(this, line));
                        break;
                    case ErrorRecord error:
                        message ??= error.ToString();
                        emits.Add(() => WriteError(error));
                        break;
                    case WarningRecord warning:
                        emits.Add(() => WriteWarning(warning.Message));
                        break;
                    case VerboseRecord verbose:
                        emits.Add(() => WriteVerbose(verbose.Message));
                        break;
                    case DebugRecord debug:
                        emits.Add(() => WriteDebug(debug.Message));
                        break;
                    case InformationRecord information:
                        emits.Add(() => WriteInformation(information));
                        break;
                    default:
                        PSObject output = item!;
                        emits.Add(() => WriteObject(output));
                        break;
                }
            }
            if (failure != null) {
                Exception reported = failure is RuntimeException runtime && runtime.ErrorRecord?.Exception != null ? runtime.ErrorRecord.Exception : failure;
                message = timedOut ? failure.Message : reported.Message;
                ErrorRecord record = failure is IContainsErrorRecord contains && contains.ErrorRecord != null
                    ? contains.ErrorRecord
                    : new ErrorRecord(reported, timedOut ? "ItemTimedOut" : "ItemFailed", timedOut ? ErrorCategory.OperationTimeout : ErrorCategory.NotSpecified, _items[index]);
                emits.Add(() => WriteError(record));
            }
            monitor.Finished(index, message != null ? StatusKind.Fail : StatusKind.Pass, label, duration, message, timedOut);
            writer.Add(index, emits);
        }

        private sealed class Flight {
            internal Flight(System.Management.Automation.PowerShell shell) {
                Shell = shell;
            }

            internal System.Management.Automation.PowerShell Shell { get; }

            internal PowerShellStreamCapture? Capture { get; set; }

            internal IAsyncResult? Result { get; set; }

            internal PSDataCollection<PSObject> Output { get; } = new PSDataCollection<PSObject>();

            internal Stopwatch Watch { get; } = Stopwatch.StartNew();

            internal bool TimedOut { get; set; }
        }

        // Writes each item's output on the pipeline thread: in input order (an item waits for the ones before it) or as it
        // finishes; held back entirely while the live view is showing.
        private sealed class Writer {
            private readonly Dictionary<int, List<Action>> _pending = new Dictionary<int, List<Action>>();
            private readonly List<int> _finished = new List<int>();
            private readonly bool _unordered;
            private readonly bool _hold;
            private int _next;

            internal Writer(bool unordered, bool hold) {
                _unordered = unordered;
                _hold = hold;
            }

            internal void Add(int index, List<Action> emits) {
                _pending[index] = emits;
                _finished.Add(index);
                Flush(false);
            }

            internal void Flush(bool final) {
                if (_hold && !final) {
                    return;
                }
                if (_unordered) {
                    // In the order the items finished (also when the output was held for the live view).
                    foreach (int index in _finished) {
                        Emit(index);
                    }
                    _finished.Clear();
                    return;
                }
                while (_pending.ContainsKey(_next)) {
                    Emit(_next++);
                }
                if (final) {
                    // Items never run leave gaps: write what finished, in order.
                    foreach (int index in _pending.Keys.OrderBy(key => key).ToList()) {
                        Emit(index);
                    }
                }
            }

            private void Emit(int index) {
                foreach (Action emit in _pending[index]) {
                    emit();
                }
                _pending.Remove(index);
            }
        }
    }
}
