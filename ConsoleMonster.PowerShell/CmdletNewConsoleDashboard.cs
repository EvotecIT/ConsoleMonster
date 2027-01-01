using System.Collections.Generic;
using System.Management.Automation;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>Defines a live console dashboard: a header with title and clock, the body and a footer.</summary>
    /// <remarks><para>The scriptblock emits the body widgets top to bottom. Pass the result to Invoke-ConsoleDashboard to run it live, or to Show-Console to print it once.</para></remarks>
    /// <example>
    ///   <para>A dashboard with lanes and a log that fills the rest of the screen</para>
    ///   <code>
    /// $dashboardOptions = @{
    ///     Title = 'Deploy'
    ///     Content = {
    ///         $panelOptions2 = @{
    ///             Title = 'Servers'
    ///             Content = { New-ConsoleLanes -WidgetId servers }
    ///         }
    ///         New-ConsolePanel @panelOptions2;
    ///         $panelOptions = @{
    ///             Fill = $true
    ///             Title = 'Log'
    ///             Content = { New-ConsoleLogRegion }
    ///         }
    ///         New-ConsolePanel @panelOptions
    ///     }
    /// }
    /// $d = New-ConsoleDashboard @dashboardOptions</code>
    /// </example>
    /// <example>
    /// <para>Compose an inventory dashboard</para>
    /// <code>
    /// $dashboardOptions = @{
    ///     Title = 'Inventory'
    ///     Content = {
    ///         $panelOptions = @{
    ///             Title = 'Result'
    ///             Content = {
    ///                 $textOptions = @{
    ///                     Text = @('2 servers online')
    ///                     Role = 'Pass'
    ///                 }
    ///                 New-ConsoleText @textOptions
    ///             }
    ///         }
    ///         New-ConsolePanel @panelOptions
    ///     }
    /// }
    /// New-ConsoleDashboard @dashboardOptions | Show-Console</code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see New-ConsoleDashboard in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'assessment' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'stress' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'pipeline' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleDashboard", HelpUri = "https://consolemonster.dev/powershell/commands/new-consoledashboard/")]
    [OutputType(typeof(Dashboard))]
    public sealed class CmdletNewConsoleDashboard : ContainerCmdlet {
        /// <summary><para type="description">Scriptblock that emits the body widgets.</para></summary>
        [Parameter(Position = 1, ValueFromPipeline = true)]
        [AllowNull, AllowEmptyCollection]
        public override object? Content { get; set; }

        /// <summary><para type="description">The title shown in the header bar (markup allowed).</para></summary>
        [Parameter(Mandatory = true)]
        public object Title { get; set; } = string.Empty;

        /// <summary><para type="description">A subtitle shown after the title.</para></summary>
        [Parameter]
        public object? Subtitle { get; set; }

        /// <summary><para type="description">Footer text; defaults to a Ctrl+C hint.</para></summary>
        [Parameter]
        public object? Footer { get; set; }

        /// <summary><para type="description">Key/label dictionaries or typed KeyHint values; replaces the default Ctrl+C hint. Used when Footer is unset.</para></summary>
        [Parameter]
        public object[]? FooterHints { get; set; }

        /// <summary><para type="description">Live name of the dashboard (for Update-Console title, detail and status updates).</para></summary>
        [Parameter(Position = 0)]
        [PSDefaultValue(Help = "dashboard")]
        public string WidgetId { get; set; } = "dashboard";

        /// <summary><para type="description">Blank rows between the body widgets.</para></summary>
        [Parameter, ValidateRange(0, int.MaxValue)]
        [PSDefaultValue(Help = "0")]
        public int Gap { get; set; }

        /// <summary><para type="description">Hides the default elapsed clock in the dashboard header.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoElapsed { get; set; }

        /// <summary><para type="description">Additional header detail, including markup.</para></summary>
        [Parameter] public object? Detail { get; set; }
        /// <summary><para type="description">Initial header status.</para></summary>
        [Parameter] public Styling.StatusKind? Status { get; set; }

        /// <inheritdoc />
        protected override IWidget Build(List<IWidget> children) {
            Dashboard dashboard = new Dashboard(PSText.Markup(Title) ?? string.Empty, new Rows(children.ToArray()) { Gap = Gap }, WidgetId) { Subtitle = PSText.Markup(Subtitle), Detail = PSText.Markup(Detail), Status = Status, ShowElapsed = !NoElapsed.IsPresent };
            if (MyInvocation.BoundParameters.ContainsKey(nameof(Footer))) {
                dashboard.Footer = PSText.Markup(Footer);
            }
            if (MyInvocation.BoundParameters.ContainsKey(nameof(FooterHints))) {
                dashboard.FooterHints.Clear();
                foreach (KeyHint hint in PSFooterHints.Read(FooterHints)) { dashboard.FooterHints.Add(hint); }
            }
            // Two widgets with one default id (two bar charts are both "bars") fail here, where the report is built.
            try { Live.LiveSession.ValidateWidgetIds(dashboard); }
            catch (System.ArgumentException error) { ThrowTerminatingError(new ErrorRecord(error, "ConsoleMonsterDuplicateWidgetId", ErrorCategory.InvalidArgument, dashboard)); }
            return dashboard;
        }
    }
}
