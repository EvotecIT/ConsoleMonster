using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Management.Automation;
using ConsoleMonster.Live;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Rendering;
using ConsoleMonster.PowerShell.Display;

namespace ConsoleMonster.PowerShell {
    /// <summary>Starts a bounded run dashboard for work scheduled by your script.</summary>
    /// <remarks><para>In GitHub Actions, Azure Pipelines and GitLab CI, each completed item is written inside one collapsible log group. Groups enclose completion output rather than overlapping worker lifetimes. CONSOLEMONSTER_CI=none disables provider groups.</para>
    /// <para type="description">Declares the queued items and returns a LiveRun handle. Use Update-Console as workers start or finish and Complete-ConsoleRun in a finally block. Finished items stream above the live dashboard; failures and warnings remain pinned. The dashboard uses at most 40 percent of terminal height by default. CI and redirected hosts use append-only lines with periodic totals. This command does not execute work or change its results or exit code. Name, Target and Group accept property names or script blocks evaluated once, before the session starts. Interactive keys are opt-in: p pauses the log, f filters it to problems, g toggles groups, and ? shows help.</para></remarks>
    /// <example>
    /// <para>Track file inspections without modifying the files</para>
    /// <code>
    /// $files = @(Get-ChildItem -File | Select-Object -First 5)
    /// $runOptions2 = @{
    ///     InputObject = $files
    ///     Title = 'Inspect files'
    ///     Label = 'Name'
    ///     Target = 'DirectoryName'
    /// }
    /// $run = Start-ConsoleRun @runOptions2
    /// try {
    ///     for ($i = 0; $i -lt $files.Count; $i++) {
    ///         $updateConsoleOptions2 = @{
    ///             Run = $run
    ///             Index = $i
    ///             Status = 'Running'
    ///         }
    ///         Update-Console @updateConsoleOptions2
    ///         $updateConsoleOptions = @{
    ///             Run = $run
    ///             Index = $i
    ///             Status = 'Pass'
    ///             Detail = "$($files[$i].Length) bytes"
    ///         }
    ///         Update-Console @updateConsoleOptions
    ///     }
    /// } finally {
    ///     $runOptions = @{
    ///         Run = $run
    ///     }
    ///     Complete-ConsoleRun @runOptions
    /// }</code>
    /// </example>
    /// <example>
    /// <para>Use append-only progress output in CI</para>
    /// <code>
    /// $checks = @([pscustomobject]@{ Name = 'DNS'; Server = 'web01'; Category = 'Network' })
    /// $runOptions2 = @{
    ///     NoLive = $true
    ///     InputObject = $checks
    ///     Label = 'Name'
    ///     Target = 'Server'
    ///     Group = 'Category'
    ///     ProgressEvery = 20
    /// }
    /// $run = Start-ConsoleRun @runOptions2
    /// $updateConsoleOptions = @{
    ///     Run = $run
    ///     Index = @(0)
    ///     Status = 'Pass'
    /// }
    /// Update-Console @updateConsoleOptions
    /// $runOptions = @{
    ///     Run = $run
    /// }
    /// Complete-ConsoleRun @runOptions</code>
    /// </example>
    /// <example>
    /// <para>Watch a long assessment on a full-screen run board</para>
    /// <code>
    /// $checks = 1..60 | ForEach-Object { [pscustomobject]@{ Name = "Check $_"; Area = @('Identity', 'Mail', 'Devices')[$_ % 3] } }
    /// $runOptions = @{
    ///     InputObject = $checks
    ///     Title = 'Assessment'
    ///     Label = 'Name'
    ///     Group = 'Area'
    ///     Layout = 'Board'
    /// }
    /// $run = Start-ConsoleRun @runOptions
    /// $run.Board.ItemsLabel = 'checks'
    /// try {
    ///     for ($i = 0; $i -lt $checks.Count; $i++) {
    ///         Update-Console -Run $run -Index $i -Status Running
    ///         Update-Console -Run $run -Index $i -Status Pass
    ///     }
    /// } finally {
    ///     Complete-ConsoleRun -Run $run
    /// }</code>
    /// </example>
    [Cmdlet(VerbsLifecycle.Start, "ConsoleRun", HelpUri = "https://consolemonster.dev/powershell/commands/start-consolerun/")]
    [OutputType(typeof(LiveRun))]
    public sealed class CmdletStartConsoleRun : NoPipelineInputCmdlet {
        /// <summary><para type="description">The complete input list. Updates identify each item by zero-based position.</para></summary>
        [Parameter(Mandatory = true)] [AllowEmptyCollection]
        public PSObject[] InputObject { get; set; } = Array.Empty<PSObject>();
        /// <summary><para type="description">The literal run title.</para></summary>
        [Parameter] [PSDefaultValue(Help = "Run")]
        public string Title { get; set; } = "Run";
        /// <summary><para type="description">A name property or script block ($_ is the item). Default the item's display title.</para></summary>
        [Parameter] public object? Label { get; set; }
        /// <summary><para type="description">An optional target property or script block.</para></summary>
        [Parameter] public object? Target { get; set; }
        /// <summary><para type="description">An optional group property or script block.</para></summary>
        [Parameter] public object? Group { get; set; }
        /// <summary><para type="description">Force append-only output without cursor movement.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoLive { get; set; }
        /// <summary><para type="description">Enable optional p/f/g/? keys when keyboard input is available.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter InteractiveKeys { get; set; }
        /// <summary><para type="description">Show the throughput trend next to its rate.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter ShowTrend { get; set; }
        /// <summary><para type="description">Dashboard (default) keeps a bounded dashboard under the finished items. Board takes the whole screen for a run board: lanes per group, a strip of cells (one per item, or the worst of a few neighbours when a long run does not fit), the running items, result panels and charts; finished items reach the scrollback when the run ends. A terminal narrower than 80 columns or shorter than 24 rows shows the Dashboard layout instead. Configure the board through the Board property of the returned run.</para></summary>
        [Parameter] [PSDefaultValue(Help = "Dashboard")]
        public RunLayout Layout { get; set; } = RunLayout.Dashboard;
        /// <summary><para type="description">Maximum terminal height percentage used by the live dashboard (default 40).</para></summary>
        [Parameter] [ValidateRange(1, 100)] [PSDefaultValue(Help = "40")]
        public int HeightPercent { get; set; } = 40;
        /// <summary><para type="description">Print CI progress after this many items (default 25). Zero disables the count trigger.</para></summary>
        [Parameter] [ValidateRange(0, int.MaxValue)] [PSDefaultValue(Help = "25")]
        public int ProgressEvery { get; set; } = 25;
        /// <summary><para type="description">Print CI progress at this interval in seconds (default 10). Zero disables the timer.</para></summary>
        [Parameter] [ValidateRange(0, 86400)] [PSDefaultValue(Help = "10")]
        public double ProgressIntervalSeconds { get; set; } = 10;
        /// <summary><para type="description">Optional report location shown in the final summary.</para></summary>
        [Parameter] public string? ReportPath { get; set; }

        /// <summary><para type="description">Hides default-on category progress.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoGroups { get; set; }
        /// <summary><para type="description">Disables animation and limits live redraws to once a second without changing the layout. Accessible mode always enables reduced motion.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter ReducedMotion { get; set; }

        /// <inheritdoc />
        protected override void EndProcessing() {
            List<RunItem> items = new List<RunItem>();
            foreach (PSObject item in InputObject) {
                items.Add(new RunItem(Read(item, Label, PSWidgets.ToText(item)), Read(item, Target, ""), Read(item, Group, "")));
            }
            TerminalProfile profile = Terminal.GetCurrentProfile();
            bool host = HostOutput.UseHost(this, profile);
            HostQueueWriter? queue = host ? new HostQueueWriter() : null;
            LiveSessionOptions session = new LiveSessionOptions { ReducedMotion = MyInvocation.BoundParameters.ContainsKey(nameof(ReducedMotion)) ? (bool?)ReducedMotion.IsPresent : null };
            session.CaptureConsole = !host;
            session.Discoverable = false;
            if (host) { session.Profile = profile.WithMode(OutputMode.Plain); session.Output = new LineOutput(queue!, session.Profile); }
            LiveRun run = new LiveRun(items, new LiveRunOptions {
                Title = Title, Live = !(NoLive.IsPresent || host), Layout = Layout, HeightPercent = HeightPercent,
                ShowGroups = !NoGroups.IsPresent, InteractiveKeys = InteractiveKeys.IsPresent, ShowTrend = ShowTrend.IsPresent, ProgressEvery = ProgressEvery,
                ProgressInterval = TimeSpan.FromSeconds(ProgressIntervalSeconds), ReportPath = ReportPath, Session = session
            });
            try {
                if (queue != null) { LiveRunHostQueues.Add(run, queue); LiveRunHostQueues.Drain(run, this); }
                WriteObject(run);
            } catch {
                // Until publication succeeds, the caller has no handle with which to stop the session.
                try { run.Dispose(); }
                catch { /* Cleanup must not replace the original host or pipeline error. */ }
                finally { LiveRunHostQueues.Remove(run); }
                throw;
            }
        }

        private static string Read(PSObject item, object? selector, string fallback) {
            if (selector is PSObject wrapped) { selector = wrapped.BaseObject; }
            if (selector is ScriptBlock block) {
                Collection<PSObject> values = block.InvokeWithContext(null, new List<PSVariable> { new PSVariable("_", item) });
                return values.Count == 0 ? "" : PSWidgets.ToText(values[0]);
            }
            if (selector is string property) { return PSWidgets.ToText(item.Properties[property]?.Value); }
            return fallback;
        }
    }
}
