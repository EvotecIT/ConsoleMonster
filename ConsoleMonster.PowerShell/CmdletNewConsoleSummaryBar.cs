using System;
using System.Collections;
using System.Management.Automation;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>Creates a summary bar: one line with progress, done of total, the time left and result counters.</summary>
    /// <remarks><para>The line Invoke-ConsoleRun ends its view with, as a widget of its own: a thin bar, done of total, the percentage, the time left (estimated from -ElapsedSeconds and the share done) and counters in a fixed order with zeros dimmed rather than hidden. -Counter maps labels to counts; a label that is a status word (passed, failed, warnings, skipped, running) takes that status's symbol and colour. Without -Total only the count done shows.</para></remarks>
    /// <example>
    ///   <para>A run three quarters through</para>
    ///   <code>
    /// $summaryBarOptions = @{
    ///     Value = 30
    ///     Total = 40
    ///     ElapsedSeconds = 42
    ///     Counter = ([ordered] @{ passed = 27; failed = 2; skipped = 1 })
    /// }
    /// New-ConsoleSummaryBar @summaryBarOptions | Show-Console</code>
    /// </example>
    /// <example>
    /// <para>Summarize completed inventory checks</para>
    /// <code>
    /// $summaryBarOptions = @{
    ///     Total = 12
    ///     Value = 9
    ///     Counter = ([ordered]@{ passed = 8; warnings = 1 })
    /// }
    /// New-ConsoleSummaryBar @summaryBarOptions | Show-Console</code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see New-ConsoleSummaryBar in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'parallel-patch' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'toolbox' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleSummaryBar", HelpUri = "https://consolemonster.dev/powershell/commands/new-consolesummarybar/")]
    [OutputType(typeof(SummaryBar))]
    public sealed class CmdletNewConsoleSummaryBar : NoPipelineInputCmdlet {
        /// <summary><para type="description">Initial number of completed items, displayed relative to Total.</para></summary>
        [Parameter(Position = 1)]
        [PSDefaultValue(Help = "0")]
        public double Value { get; set; }

        /// <summary><para type="description">Items in total (0 = unknown: no bar, percentage or time left).</para></summary>
        [Parameter(Position = 2)]
        [PSDefaultValue(Help = "0")]
        public double Total { get; set; }

        /// <summary><para type="description">Labels mapped to counts, in the order to show them; status words (passed, failed, skipped...) take their status symbol and colour.</para></summary>
        [Parameter]
        public IDictionary? Counter { get; set; }

        /// <summary><para type="description">Elapsed seconds used to estimate remaining time. Fractional seconds are accepted.</para></summary>
        [Parameter]
        public double? ElapsedSeconds { get; set; }
        private System.TimeSpan? Elapsed => ElapsedSeconds.HasValue ? System.TimeSpan.FromSeconds(ElapsedSeconds.Value) : (System.TimeSpan?)null;

        /// <summary><para type="description">The bar width in cells (default 20; narrow space shrinks it).</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "20")]
        public int BarWidth { get; set; } = 20;

        /// <summary><para type="description">The live name (default summary).</para></summary>
        [Parameter(Position = 0)]
        [PSDefaultValue(Help = "summary")]
        public string WidgetId { get; set; } = "summary";

        /// <summary><para type="description">Hides the elapsed and remaining duration.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoElapsed { get; set; }
        /// <summary><para type="description">Custom completed-count label; omitted uses the localized default.</para></summary>
        [Parameter] public string? DoneLabel { get; set; }

        /// <inheritdoc />
        protected override void ProcessWithoutPipelineInput() {
            SummaryBar bar = new SummaryBar(WidgetId) { BarWidth = BarWidth, Elapsed = Elapsed, ShowElapsed = !NoElapsed.IsPresent, ShowRemaining = !NoElapsed.IsPresent, DoneLabel = DoneLabel };
            bar.Progress(Value, Total);
            if (Counter != null) {
                foreach (DictionaryEntry entry in Counter) {
                    string label = PSWidgets.ToText(entry.Key);
                    StatusKind? status = StatusKinds.TryParse(label, out StatusKind parsed) ? parsed : (StatusKind?)null;
                    bar.Counter(label, LanguagePrimitives.ConvertTo<int>(entry.Value), status);
                }
            }
            WriteObject(bar);
        }
    }
}
