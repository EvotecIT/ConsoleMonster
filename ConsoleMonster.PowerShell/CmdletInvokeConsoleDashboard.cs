using System;
using System.Management.Automation;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Widgets;
using ConsoleMonster.PowerShell.Display;

namespace ConsoleMonster.PowerShell {
    /// <summary>Runs a console dashboard live while a script does the work.</summary>
    /// <remarks><para>The script runs in a runspace the module owns (or, with -Parallel, once per input item on a runspace pool, started as items arrive and limited by -ThrottleLimit). Inside it, $ConsoleSession, Update-Console and Write-ConsoleLogEntry update the screen; Write-Host, Write-Warning, Write-Verbose, errors and Console.WriteLine go to the dashboard's log region instead of scribbling over the screen. The screen is redrawn at about 15 frames per second however many updates arrive. Ctrl+C stops the script and always restores the terminal; the dashboard then leaves the alternate screen and prints its final state (or -Summary). Script output is returned when the dashboard ends. When the script fails, its output so far is returned and the error stops the calling script; -ErrorAction Continue or SilentlyContinue lets it go on; with -Parallel each failed item is reported and the others continue. In redirected or CI output the dashboard becomes append-only lines. Variables and functions from the caller are not visible inside the script: read a variable with $using:name (as with ForEach-Object -Parallel), bring functions in with -ImportFunction, or pass values with -ArgumentList and a param() block.</para></remarks>
    /// <example>
    /// <para>Process three sample servers in parallel. Each string from the pipeline becomes the worker's first argument, $Server. The report uses the same value as the lane key. Update-Console assigns five planned checks to the lane, posts five passing results, and completes the lane. Worker messages appear in the log.</para>
    /// <code>
    /// $dashboardOptions2 = @{
    ///     Title = 'Checks'
    ///     Content = {
    ///         $panelOptions2 = @{
    ///             Title = 'Servers'
    ///             Content = { New-ConsoleLanes -WidgetId servers }
    ///         }
    ///         New-ConsolePanel @panelOptions2
    ///         $panelOptions = @{
    ///             Fill = $true
    ///             Title = 'Log'
    ///             Content = { New-ConsoleLogRegion }
    ///         }
    ///         New-ConsolePanel @panelOptions
    ///     }
    /// }
    /// $dashboard = New-ConsoleDashboard @dashboardOptions2
    /// $dashboardOptions = @{
    ///     Parallel = $true
    ///     Dashboard = $dashboard
    ///     ThrottleLimit = 3
    ///     ScriptBlock = {
    ///         param($Server)
    ///         $updateConsoleOptions3 = @{
    ///             WidgetId = 'servers'
    ///             Key = $Server
    ///             Status = 'Running'
    ///             Total = 5
    ///         }
    ///         Update-Console @updateConsoleOptions3
    ///         1..5 | ForEach-Object {
    ///             $updateConsoleOptions2 = @{
    ///                 WidgetId = 'servers'
    ///                 Key = $Server
    ///                 Result = 'Pass'
    ///             }
    ///             Update-Console @updateConsoleOptions2
    ///         }
    ///         Write-Host "$Server checked"
    ///         $updateConsoleOptions = @{
    ///             Complete = $true
    ///             WidgetId = 'servers'
    ///             Key = $Server
    ///         }
    ///         Update-Console @updateConsoleOptions
    ///     }
    /// }
    /// 'SRV1', 'SRV2', 'SRV3' | Invoke-ConsoleDashboard @dashboardOptions</code>
    /// </example>
    /// <example>
    /// <para>Append two CPU samples. The dashboard script runs in a separate runspace. $using:frames copies the caller's data into that script, and ImportFunction names one function to bring into the runspace as a one-element array. Show-Frame then addresses the cpu chart by WidgetId and adds one sample per call.</para>
    /// <code>
    /// $frames = @([pscustomobject]@{ Cpu = 20 }, [pscustomobject]@{ Cpu = 45 })
    /// $dashboardOptions3 = @{
    ///     Title = 'CPU samples'
    ///     Content = {
    ///         $chartOptions = @{
    ///             WidgetId = 'cpu'
    ///             Type = 'Sparkline'
    ///         }
    ///         New-ConsoleChart @chartOptions
    ///     }
    /// }
    /// $dashboard = New-ConsoleDashboard @dashboardOptions3
    /// function Show-Frame($Frame) {
    ///     $updateConsoleOptions = @{
    ///         Append = $true
    ///         WidgetId = 'cpu'
    ///         Value = $Frame.Cpu
    ///     }
    ///     Update-Console @updateConsoleOptions
    /// }
    /// $dashboardOptions2 = @{
    ///     Dashboard = $dashboard
    ///     ImportFunction = @('Show-Frame')
    ///     ScriptBlock = {
    ///         foreach ($frame in $using:frames) { Show-Frame $frame;
    ///             $dashboardOptions = @{
    ///                 Seconds = 0.5
    ///             }
    ///             Wait-ConsoleDashboard @dashboardOptions
    ///         }
    ///     }
    /// }
    /// Invoke-ConsoleDashboard @dashboardOptions2</code>
    /// </example>
    /// <example>
    /// <para>Pass a label into a sequential dashboard script. ArgumentList is an array of positional arguments. Here the one entry binds to the script's first parameter, $Phase. A parallel dashboard reserves that first argument for the pipeline item, so the entries in ArgumentList start at the second parameter in that mode.</para>
    /// <code>
    /// $dashboardOptions = @{
    ///     Title = 'Build'
    ///     Content = { New-ConsoleProgress -WidgetId 'build' -Total 1 }
    /// }
    /// $dashboard = New-ConsoleDashboard @dashboardOptions
    /// $invokeOptions = @{
    ///     Dashboard = $dashboard
    ///     ArgumentList = @('Compile')
    ///     ScriptBlock = {
    ///         param($Phase)
    ///         $update = @{
    ///             WidgetId = 'build'
    ///             Value = 1
    ///             Label = $Phase
    ///         }
    ///         Update-Console @update
    ///     }
    /// }
    /// Invoke-ConsoleDashboard @invokeOptions</code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see Invoke-ConsoleDashboard in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'container-status' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'process-monitor' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'build-steps' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'log-tail' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsLifecycle.Invoke, "ConsoleDashboard", HelpUri = "https://consolemonster.dev/powershell/commands/invoke-consoledashboard/")]
    public sealed class CmdletInvokeConsoleDashboard : PSCmdlet, IDisposable {
        private volatile bool _stopping;
        private LiveSession? _session;
        private DashboardRunspaceHost? _host;
        private string _script = string.Empty;
        private bool _finished;
        private long _ignoredItems;
        private HostQueueWriter? _hostQueue; // Outside a real console: narration lines waiting for the pipeline thread.

        /// <summary><para type="description">The dashboard from New-ConsoleDashboard (or any widget tree).</para></summary>
        [Parameter(Position = 0, Mandatory = true)]
        public IWidget Dashboard { get; set; } = null!;

        /// <summary><para type="description">The work to run while the dashboard is live.</para></summary>
        [Parameter(Position = 1, Mandatory = true)]
        public ScriptBlock ScriptBlock { get; set; } = null!;

        /// <summary><para type="description">Arguments passed to the script (after the input item with -Parallel).</para></summary>
        [Parameter]
        public object[]? ArgumentList { get; set; }

        /// <summary><para type="description">Items processed with -Parallel; each item is the script's first argument. Without -Parallel the script runs once and a warning says the items were ignored.</para></summary>
        [Parameter(ValueFromPipeline = true)]
        public object? InputObject { get; set; }

        /// <summary><para type="description">Run the script once per input item on a runspace pool.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Parallel { get; set; }

        /// <summary><para type="description">Maximum concurrent runspaces with -Parallel (default 4).</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "4")]
        public int ThrottleLimit { get; set; } = 4;

        /// <summary><para type="description">Functions from the caller's session to define in the dashboard runspaces, by name.</para></summary>
        [Parameter]
        public string[]? ImportFunction { get; set; }

        /// <summary><para type="description">Modules to import into the dashboard runspaces.</para></summary>
        [Parameter]
        public string[]? ImportModule { get; set; }

        /// <summary><para type="description">Record every update as JSON lines for Show-ConsoleReplay -PlaybackMode Automatic.</para></summary>
        [Parameter]
        public string? RecordingPath { get; set; }

        /// <summary><para type="description">Records the run automatically to the local ConsoleMonster\Recordings folder and keeps only this many recent runs (within 50 MB together), for Show-ConsoleReplay. Ignored with -RecordingPath.</para></summary>
        [Parameter]
        [ValidateRange(0, 1000)]
        [PSDefaultValue(Help = "0")]
        public int AutoRecord { get; set; }

        /// <summary><para type="description">A widget printed to scrollback after the dashboard ends (default: the dashboard's final state).</para></summary>
        [Parameter]
        public IWidget? Summary { get; set; }

        /// <summary><para type="description">Draws the dashboard inline, below the cursor, instead of on the alternate screen: output and log lines scroll above it and the final state stays in the scrollback.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Inline { get; set; }

        /// <summary><para type="description">Prints the final dashboard state in scrollback (default true); pass -PrintFinalState:$false to leave nothing behind.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$true")]
        public SwitchParameter PrintFinalState { get; set; } = new SwitchParameter(true);

        /// <summary><para type="description">An optional C# run clock implementing IClock for the header clock, the summary bar's times and log times, instead of real time. Pass it to the script with -ArgumentList to move it forward there.</para></summary>
        [Parameter]
        public SimulatedClock? Clock { get; set; }

        /// <summary><para type="description">Redraw rate (default 15).</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "15")]
        public double FramesPerSecond { get; set; } = 15;

        private bool Cancelled => _stopping || (_session != null && _session.Cancellation.IsCancellationRequested);

        // Called from every wait loop on the pipeline thread (about every 50 ms): flushes queued host output.
        private bool Poll() {
            _hostQueue?.Drain(this);
            return Cancelled;
        }

        // Write-Progress from the dashboard runspaces shows as activities under the dashboard, unless the dashboard already
        // has an activity list for them. Empty, the list takes no space.
        private static IWidget WithProgress(IWidget dashboard) {
            if (Contains(dashboard, ActivityList.ProgressTarget)) {
                return dashboard;
            }
            Rows rows = new Rows();
            rows.Add(dashboard, LayoutSize.Fraction());
            rows.Add(new ActivityList());
            return rows;
        }

        private static bool Contains(IWidget widget, string name) {
            if (widget is Live.ILiveTarget target && target.WidgetId == name) {
                return true;
            }
            if (widget is IContainer container) {
                foreach (IWidget child in container.Children) {
                    if (Contains(child, name)) {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary><para type="description">Disables live redraws and uses append-only output.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoLive { get; set; }

        /// <summary><para type="description">Disables animation and limits live redraws to once a second without changing the layout. Accessible mode always enables reduced motion.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter ReducedMotion { get; set; }

        /// <inheritdoc />
        protected override void BeginProcessing() {
            LiveSessionOptions options = new LiveSessionOptions { ReducedMotion = MyInvocation.BoundParameters.ContainsKey(nameof(ReducedMotion)) ? (bool?)ReducedMotion.IsPresent : null,
                FramesPerSecond = FramesPerSecond,
                Live = !NoLive.IsPresent,
                Mode = Inline.IsPresent ? LiveMode.Inline : LiveMode.FullScreen,
                PrintFinalState = PrintFinalState.IsPresent,
                Summary = Summary,
                RecordingPath = RecordingPath == null ? null : SessionState.Path.GetUnresolvedProviderPathFromPSPath(RecordingPath),
                AutoRecord = AutoRecord,
                RecordingName = "dashboard",
                Clock = Clock == null ? null : new Func<TimeSpan>(Clock.Read)
            };
            Capabilities.TerminalProfile profile = Terminal.GetCurrentProfile();
            if (HostOutput.UseHost(this, profile)) {
                // Jobs, remoting, the ISE, redirected output, transcripts: append-only lines through the host, never the
                // raw stdout handle (which is the job or remoting channel) and never a live screen.
                Capabilities.TerminalProfile hostProfile = HostOutput.HostProfile(this, profile, false);
                _hostQueue = new HostQueueWriter();
                options.Profile = hostProfile;
                options.Output = Terminal.CreateOutput(hostProfile, _hostQueue);
            }
            var usings = new System.Collections.Hashtable(StringComparer.OrdinalIgnoreCase);
            _script = Unbrace(PSUsing.Rewrite(ScriptBlock, SessionState, usings));
            var functions = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in ImportFunction ?? Array.Empty<string>()) {
                if (!(SessionState.InvokeCommand.GetCommand(name, CommandTypes.Function) is FunctionInfo function)) {
                    throw new PSArgumentException("ImportFunction found no function named '" + name + "' in this session.");
                }
                functions[function.Name] = function.Definition;
            }
            _session = new LiveSession(WithProgress(Dashboard), options);
            try {
                _host = new DashboardRunspaceHost(_session, RunspaceLocation.Of(SessionState), ImportModule, usings, functions);
                _session.Start();
                if (Parallel.IsPresent) {
                    _host.OpenPool(ThrottleLimit);
                }
            } catch {
                Finish();
                _hostQueue?.Drain(this, true);
                throw;
            }
        }

        // Ast text keeps the literal's braces; AddScript needs the body so a param() block still binds the arguments.
        private static string Unbrace(string text) => text.Length >= 2 && text[0] == '{' && text[text.Length - 1] == '}' ? text.Substring(1, text.Length - 2) : text;

        /// <inheritdoc />
        protected override void ProcessRecord() {
            if (!Parallel.IsPresent) {
                // Runs once without any input too; a null item from the pipeline still counts.
                if (InputObject != null || MyInvocation.ExpectingInput) { _ignoredItems++; }
                return;
            }
            if (InputObject == null || _host == null) {
                return;
            }
            object item = InputObject is PSObject ps ? ps.BaseObject : InputObject;
            try {
                _host.Submit(_script, item, ArgumentList, Poll);
            } catch {
                Finish();
                throw;
            }
        }

        /// <inheritdoc />
        protected override void EndProcessing() {
            try {
                if (Parallel.IsPresent) {
                    _host?.WaitAll(Poll);
                } else {
                    _host?.Run(_script, ArgumentList, Poll);
                }
            } finally {
                Finish();
            }
            // The final state (or -Summary) and the last narration lines, written by Stop on this thread.
            _hostQueue?.Drain(this, true);
            if (_ignoredItems > 0) {
                WriteWarning(_ignoredItems.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " input item(s) were ignored: the script runs once without -Parallel. Add -Parallel to run it once per item, or pass the items with -ArgumentList or $using:.");
            }
            if (_session != null) {
                ReportProblems(_session);
            }
            if (_host == null) {
                return;
            }
            // Results first: with -ErrorAction Stop the first error ends the command.
            foreach (PSObject output in _host.Output) {
                WriteObject(output);
            }
            foreach (ErrorRecord error in _host.Errors) {
                WriteError(error);
            }
            foreach (Exception failure in _host.Failures) {
                const string id = "ConsoleMonsterDashboardScriptFailed";
                // One failed item leaves the others standing. A script that failed as a whole stops its caller, as it would
                // without the dashboard, unless -ErrorAction says to go on.
                if (Parallel.IsPresent || MyInvocation.BoundParameters.ContainsKey("ErrorAction")) {
                    WriteError(new ErrorRecord(failure, id, ErrorCategory.NotSpecified, null));
                } else {
                    PSScriptStop.Throw(this, failure, id, ErrorCategory.NotSpecified, null);
                }
            }
        }

        /// <inheritdoc />
        protected override void StopProcessing() {
            _stopping = true;
        }

        // Problems that happened behind the live screen are reported through the host once the screen is restored.
        private void ReportProblems(LiveSession session) {
            LiveSessionCounters counters = session.GetCounters();
            if (counters.Failure != null) {
                ErrorRecord record = new ErrorRecord(counters.Failure, "ConsoleMonsterDashboardRenderFailed", ErrorCategory.WriteError, null) {
                    ErrorDetails = new ErrorDetails("The console dashboard stopped early because drawing failed: " + counters.Failure.Message)
                };
                WriteError(record);
            }
            foreach (System.Collections.Generic.KeyValuePair<string, long> unknown in counters.UnknownTargets) {
                WriteWarning(LiveCmdlet.UnknownTargetMessage(session, unknown.Key, unknown.Value));
            }
            if (counters.ApplyErrors > 0) {
                string last = counters.LastError == null ? string.Empty : " Last error: " + counters.LastError.Message;
                WriteWarning(counters.ApplyErrors.ToString(System.Globalization.CultureInfo.InvariantCulture) + " dashboard update(s) failed and were skipped." + last);
            }
            if (counters.RenderErrors > 0) {
                WriteWarning(counters.RenderErrors.ToString(System.Globalization.CultureInfo.InvariantCulture) + " frame(s) could not be laid out at the window size and showed an error line instead.");
            }
        }

        /// <summary>Stops the session and releases runspaces; PowerShell calls it even when the pipeline is stopped.</summary>
        public void Dispose() => Finish();

        private void Finish() {
            if (_finished) {
                return;
            }
            _finished = true;
            // A stopped pipeline (Ctrl+C) leaves a final frame that says so, whichever handler saw the key first.
            if (_stopping) { _session?.Cancel(); }
            _host?.Dispose();
            _session?.Stop();
            _session?.Dispose();
        }
    }
}
