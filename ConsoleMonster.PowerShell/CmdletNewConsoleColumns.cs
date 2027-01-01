using System.Collections.Generic;
using System.Management.Automation;
using ConsoleMonster.Layout;

namespace ConsoleMonster.PowerShell {
    /// <summary>Places console widgets side by side.</summary>
    /// <remarks><para>Children share the width equally unless they were created with -Weight. -FixedWidth gives children a fixed width in cells instead, by position (a narrow histogram beside two tables). Children in a row share their height. On narrow terminals the columns stack vertically instead of squeezing content: by default below the sum of the children's minimum widths, or below -CollapseBelow cells.</para></remarks>
    /// <example>
    ///   <para>Two panels, the first twice as wide</para>
    ///   <code>
    /// New-ConsoleColumns -Content {
    ///     $panelOptions2 = @{
    ///         Title = 'Steps'
    ///         Weight = 2
    ///         Content = { New-ConsoleStatusList -WidgetId steps }
    ///     }
    ///     New-ConsolePanel @panelOptions2;
    ///     $panelOptions = @{
    ///         Title = 'Info'
    ///         Content = { New-ConsoleKeyValue -WidgetId info }
    ///     }
    ///     New-ConsolePanel @panelOptions
    /// }</code>
    /// </example>
    /// <example>
    ///   <para>Keep the histogram at 17 cells and distribute the rest of the width between the two tables. FixedWidth is indexed in the order that Content emits its children: 0 leaves Failures and Slowest on their weighted shares, and 17 fixes Durations. Below 90 cells, CollapseBelow stacks the three children vertically.</para>
    ///   <code>
    /// $columnsOptions = @{
    ///     FixedWidth = @(0, 0, 17)
    ///     CollapseBelow = 90
    ///     Content = {
    ///         $panelOptions3 = @{
    ///             Title = 'Failures'
    ///             Weight = 1.5
    ///             Content = {
    ///                 $tableOptions2 = @{
    ///                     Live = $true
    ///                     WidgetId = 'failures'
    ///                     Property = @('Server', 'Check')
    ///                 }
    ///                 New-ConsoleTable @tableOptions2
    ///             }
    ///         }
    ///         New-ConsolePanel @panelOptions3
    ///         $panelOptions2 = @{
    ///             Title = 'Slowest'
    ///             Content = {
    ///                 $tableOptions = @{
    ///                     Live = $true
    ///                     WidgetId = 'slowest'
    ///                     Property = @('Check', 'Took')
    ///                 }
    ///                 New-ConsoleTable @tableOptions
    ///             }
    ///         }
    ///         New-ConsolePanel @panelOptions2
    ///         $panelOptions = @{
    ///             Title = 'Durations'
    ///             Content = {
    ///                 $chartOptions = @{
    ///                     WidgetId = 'durations'
    ///                     Height = 5
    ///                     Type = 'Histogram'
    ///                     Edges = @(0, 2, 4, 8)
    ///                 }
    ///                 New-ConsoleChart @chartOptions
    ///             }
    ///         }
    ///         New-ConsolePanel @panelOptions
    ///     }
    /// }
    /// New-ConsoleColumns @columnsOptions</code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see New-ConsoleColumns in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'disk-usage' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'event-log-summary' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleColumns", HelpUri = "https://consolemonster.dev/powershell/commands/new-consolecolumns/")]
    [OutputType(typeof(IWidget))]
    public sealed class CmdletNewConsoleColumns : ContainerCmdlet {
        /// <summary><para type="description">Scriptblock that emits the child widgets.</para></summary>
        [Parameter(Position = 0, ValueFromPipeline = true)]
        [AllowNull, AllowEmptyCollection]
        public override object? Content { get; set; }

        /// <summary><para type="description">Blank columns between children (default 1).</para></summary>
        [Parameter, ValidateRange(0, int.MaxValue)]
        [PSDefaultValue(Help = "1")]
        public int Gap { get; set; } = 1;

        /// <summary><para type="description">Fixed widths in cells, one per child in order; 0 (or no entry) keeps the child's share of the width (-Weight).</para></summary>
        [Parameter]
        public int[]? FixedWidth { get; set; }

        /// <summary><para type="description">The width in cells below which the columns stack vertically (default: the sum of the children's minimum widths, counting 16 cells for each shared column).</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "-1")]
        public int CollapseBelow { get; set; } = -1;

        /// <summary><para type="description">Fixed height in rows for this row of columns.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "0")]
        public int Height { get; set; }

        /// <summary><para type="description">Take the remaining height of a live dashboard.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Fill { get; set; }

        /// <inheritdoc />
        protected override IWidget Build(List<IWidget> children) {
            Columns columns = new Columns { CollapseBelow = CollapseBelow < 0 ? -1 : CollapseBelow };
            if (MyInvocation.BoundParameters.ContainsKey(nameof(Gap))) { columns.Gap = Gap; }
            for (int i = 0; i < children.Count; i++) {
                int width = FixedWidth != null && i < FixedWidth.Length ? FixedWidth[i] : 0;
                if (width > 0) {
                    // A fixed width replaces the child's own share; the wrapper only carried that share.
                    IWidget child = children[i] is Sized sized && !sized.HasHeight ? sized.Widget : children[i];
                    columns.Add(child, LayoutSize.Fixed(width));
                } else {
                    columns.Add(children[i]);
                }
            }
            return PSWidgets.WithSize(columns, 0, Height, Fill.IsPresent);
        }
    }
}
