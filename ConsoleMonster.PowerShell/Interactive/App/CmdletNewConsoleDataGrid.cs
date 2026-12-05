using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using ConsoleMonster.Interactive;

namespace ConsoleMonster.PowerShell {
    /// <summary>Creates a named, embeddable data grid for Show-ConsoleApp.</summary>
    /// <remarks><para>The listing retains original objects and stable row identities. Each grid has its own cursor, marks and prefix search. Rows and lazy cells are rendered through the shared DataGrid control. -InputObject lists ordinary objects with the same columns as Show-ConsoleGrid (-Property picks them); -Grid embeds a listing prepared in .NET.</para></remarks>
    /// <example>
    /// <para>Embed an empty listing in an application</para>
    /// <code>
    /// $appOptions = @{
    ///     Mode = 'Snapshot'
    ///     Content = {
    ///         $dataGridOptions = @{
    ///             Key = 'Inventory'
    ///             Grid = 'Inventory'
    ///             Height = 18
    ///         }
    ///         New-ConsoleDataGrid @dataGridOptions
    ///     }
    /// }
    /// Show-ConsoleApp @appOptions</code>
    /// </example>
    /// <example>
    /// <para>List processes with three columns</para>
    /// <code>
    /// Show-ConsoleApp -Content {
    ///     $dataGridOptions = @{
    ///         Key = 'Processes'
    ///         InputObject = @((Get-Process))
    ///         Property = @('Name', 'Id', 'CPU')
    ///         Height = 12
    ///     }
    ///     New-ConsoleDataGrid @dataGridOptions
    /// }</code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see New-ConsoleDataGrid in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'chart-table' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'incident-workbench' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleDataGrid", DefaultParameterSetName = GridSet, HelpUri = "https://consolemonster.dev/powershell/commands/new-consoledatagrid/")]
    [OutputType(typeof(DataGrid))]
    public sealed class CmdletNewConsoleDataGrid : AppInputCmdlet {
        private const string GridSet = "Grid";
        private const string ObjectSet = "Objects";

        /// <summary><para type="description">The listing's columns, original objects and row identities.</para></summary>
        [Parameter(Mandatory = true, ParameterSetName = GridSet)] public Grid Grid { get; set; } = null!;
        /// <summary><para type="description">The objects to list, one row each; the row is the object a selection returns.</para></summary>
        [Parameter(Mandatory = true, ParameterSetName = ObjectSet), AllowEmptyCollection] public PSObject[] InputObject { get; set; } = null!;
        /// <summary><para type="description">Columns: names, wildcards and calculated properties with the Show-ConsoleTable column options.</para></summary>
        [Parameter(ParameterSetName = ObjectSet)] public object[]? Property { get; set; }
        /// <summary><para type="description">Natural content height; the terminal viewport can constrain it further.</para></summary>
        [Parameter, ValidateRange(1, 10000)] [PSDefaultValue(Help = "20")]
        public int Height { get; set; } = 20;
        /// <summary><para type="description">Leaves printable keys to the app's command registry.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoQuickSearch { get; set; }
        /// <summary><para type="description">The state key shared with linked controls (New-ConsoleChartView, New-ConsoleSelect, another grid): the selected row's position in the listing. A position it cannot show is ignored.</para></summary>
        [Parameter] public string? LinkKey { get; set; }
        /// <summary><para type="description">Enables the find bar on / and Ctrl+F. Enter and Shift+Enter move through matches. Escape closes the bar. Typing starts a quick search, or n and N repeat find when quick search is disabled.</para></summary>
        [Parameter, PSDefaultValue(Help = "$false")]
        public SwitchParameter Find { get; set; }
        /// <inheritdoc />
        protected override void EndProcessing() {
            Grid grid = Grid;
            if (ParameterSetName == ObjectSet) {
                grid = new Grid(Label ?? Key);
                PSGridListing.Build(InputObject.Where(item => item != null), Property, null, this, grid, out _);
            }
            Emit(new DataGridInputOptions { Key = Key, Grid = grid, Height = Height, QuickSearch = !NoQuickSearch.IsPresent, Find = Find.IsPresent, LinkKey = LinkKey }.Build());
        }
    }
}
