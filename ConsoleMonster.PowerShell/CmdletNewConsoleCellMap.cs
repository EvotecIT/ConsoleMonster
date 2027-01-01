using System;
using System.Collections.Generic;
using System.Management.Automation;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>Creates a cell map: one status symbol per item of a run, with a legend of counts.</summary>
    /// <remarks><para>The map Invoke-ConsoleRun shows for many items, as a widget of its own: each item is one cell in its status colour (pass, fail, warn, skip, running, pending), wrapping to the width, followed by a legend with each state's count. States come from -InputObject or the pipeline, in the shared status vocabulary (PowerShell's words such as Success and Error work too). -Count adds pending cells for items not started yet. -Columns and -RowLabels turn it into a labelled grid (one row per server, one column per check) with one legend below, which -LegendLines lets wrap. In a live dashboard, update cells with Update-Console.</para></remarks>
    /// <example>
    ///   <para>Forty items part-way through a run</para>
    ///   <code>
    /// $states = @('Pass') * 28 + @('Fail') * 2 + @('Warn') + @('Running') * 4
    /// New-ConsoleCellMap -InputObject $states -Count 40 | Show-Console</code>
    /// </example>
    /// <example>
    ///   <para>States from objects</para>
    ///   <code>@([pscustomobject]@{ Result = 'Pass' }, [pscustomobject]@{ Result = 'Warn' }) | ForEach-Object Result | New-ConsoleCellMap | Show-Console</code>
    /// </example>
    /// <example>
    ///   <para>A grid of three servers by four checks, with the server names beside the rows</para>
    ///   <code>
    /// $cellMapOptions = @{
    ///     WidgetId = 'checks'
    ///     Count = 12
    ///     Columns = 4
    ///     RowLabels = @('SRV01', 'SRV02', 'SRV03')
    ///     LegendLines = 2
    ///     InputObject = @('Pass', 'Pass', 'Fail', 'Warn', 'Pass')
    /// }
    /// New-ConsoleCellMap @cellMapOptions | Show-Console</code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see New-ConsoleCellMap in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'fleet' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'parallel-patch' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleCellMap", HelpUri = "https://consolemonster.dev/powershell/commands/new-consolecellmap/")]
    [OutputType(typeof(CellMap))]
    public sealed class CmdletNewConsoleCellMap : PSCmdlet {
        private readonly List<object> _states = new List<object>();

        /// <summary><para type="description">The item states, in order: Pass, Fail, Warn, Skip, Info, Running or Pending (pipeline input works too).</para></summary>
        [Parameter(Position = 0, ValueFromPipeline = true)]
        public object[]? InputObject { get; set; }

        /// <summary><para type="description">The total number of items; cells beyond the given states are pending.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "0")]
        public int Count { get; set; }

        /// <summary><para type="description">The most rows of cells (0 = all); a last line counts the items not shown.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "0")]
        public int MaxRows { get; set; }

        /// <summary><para type="description">Hide the legend line with each state's count.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoLegend { get; set; }

        /// <summary><para type="description">The cells per row (0 = as many as fit). Set it to draw a grid, such as one row per server and one column per check; cells past the width are cut off rather than moved to the next row.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "0")]
        public int Columns { get; set; }

        /// <summary><para type="description">Labels drawn muted before the rows, one per row in order; the cells start after the widest label. With -Columns they make a labelled grid with one legend below it.</para></summary>
        [Parameter]
        public string[]? RowLabels { get; set; }

        /// <summary><para type="description">The most lines the legend wraps onto when it is wider than the map (default 1: it is cut off instead).</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "1")]
        public int LegendLines { get; set; } = 1;

        /// <summary><para type="description">The live name (default cells).</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "cells")]
        public string WidgetId { get; set; } = "cells";

        /// <summary><para type="description">Space between cells; default one column.</para></summary>
        [Parameter, ValidateRange(0, int.MaxValue)] [PSDefaultValue(Help = "1")]
        public int Gap { get; set; } = 1;
        /// <summary><para type="description">Chooses which cells remain visible when MaxRows limits the map.</para></summary>
        [Parameter] [PSDefaultValue(Help = "Head")]
        public CellMap.CellWindow Window { get; set; }
        /// <summary><para type="description">Uses a fixed running marker instead of a spinner.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoSpinRunning { get; set; }
        /// <summary><para type="description">Draws each cell as a block in its state's colour, for a dense strip of many items (use with -Gap 0). Without colour, or on the ASCII tier, the cells keep their symbols.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter Blocks { get; set; }

        /// <inheritdoc />
        protected override void BeginProcessing() => PositionalData.Check(this, InputObject, false, Binding.StatusArguments.TryParse(InputObject?.Length == 1 ? InputObject[0] : null, out _));

        /// <inheritdoc />
        protected override void ProcessRecord() {
            if (InputObject != null) {
                foreach (object state in InputObject) {
                    _states.AddRange(PSItems.Items(state));
                }
            }
        }

        /// <inheritdoc />
        protected override void EndProcessing() {
            CellMap map = new CellMap(WidgetId) { Gap = Gap, Window = Window, SpinRunning = !NoSpinRunning.IsPresent, Blocks = Blocks.IsPresent, MaxRows = MaxRows, ShowLegend = !NoLegend.IsPresent, Columns = Math.Max(0, Columns), LegendLines = Math.Max(1, LegendLines) };
            if (RowLabels != null) {
                foreach (string label in RowLabels) {
                    map.RowLabels.Add(label ?? string.Empty);
                }
            }
            PSItems.AddAll(this, map, _states);
            if (Count > map.Count) {
                map.Resize(Count);
            }
            WriteObject(map);
        }
    }
}
