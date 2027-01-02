using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using ConsoleMonster.Widgets;
using ConsoleMonster.Interactive;

namespace ConsoleMonster.PowerShell {
    /// <summary>Creates a console table from pipeline objects.</summary>
    /// <remarks><para>Columns come from -Property or from the first object's properties (or hashtable keys). Property descriptors accept presenter names or configured C# ICellPresenter instances. Columns size to their content, numbers are right-aligned, long values wrap. A -StatusProperty column shows status markers (pass, fail, warn...) as the row's one colour signal.</para></remarks>
    /// <example>
    /// <para>Build a table widget from two server records and display it. Property orders the columns. StatusProperty maps the values in Status to markers. A dashboard or layout can consume the same widget in its Content block.</para>
    /// <code>
    /// @(
    ///     [pscustomobject]@{ Name = 'web01'; Status = 'Pass'; Region = 'East' }
    ///     [pscustomobject]@{ Name = 'web02'; Status = 'Warn'; Region = 'West' }
    /// ) | New-ConsoleTable -Property Name, Status, Region -StatusProperty 'Status' -Title 'Servers' | Show-Console</code>
    /// </example>
    /// <example>
    /// <para>Filter rows as the app's Query field changes. New-ConsoleTextInput writes to the state key named Query. The Bind script block reads that key from the current $State hashtable and emits matching records, which the table turns into rows. Start with an empty query to see both rows, then type web02.</para>
    /// <code>
    /// $items = @(
    ///     [pscustomobject]@{ Name = 'web01'; Status = 'Pass' }
    ///     [pscustomobject]@{ Name = 'web02'; Status = 'Warn' }
    /// )
    /// Show-ConsoleApp -Content {
    ///     New-ConsoleTextInput -Key Query
    ///     $tableOptions = @{
    ///         Bind = { $items | Where-Object Name -Like "*$($State.Query)*" }
    ///         Property = @('Name', 'Status')
    ///         StatusProperty = 'Status'
    ///     }
    ///     New-ConsoleTable @tableOptions
    /// }</code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see New-ConsoleTable in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'server-estate' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'live-filter' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleTable", DefaultParameterSetName = "Objects", HelpUri = "https://consolemonster.dev/powershell/commands/new-consoletable/")]
    [OutputType(typeof(Table), typeof(AppBinding))]
    public partial class CmdletNewConsoleTable : TableConfigurationCmdlet, IDynamicParameters {
        private RuntimeDefinedParameterDictionary? _piped;
        private readonly List<PSObject> _items = new List<PSObject>();

        /// <summary><para type="description">The objects to show, one row each.</para></summary>
        [Parameter(ValueFromPipeline = true, Position = 0, ParameterSetName = "Objects")]
        [Parameter(ValueFromPipeline = true, Position = 1, ParameterSetName = "Live")]
        public PSObject[]? InputObject { get; set; }

        /// <summary><para type="description">Application-dependent object producer. Receives param($State) and injected $State as a native hashtable on the owning input thread. Emit objects, not widgets; columns and formatting use the same builder as ordinary tables.</para></summary>
        [Parameter(Mandatory = true, ParameterSetName = "Bind")]
        public ScriptBlock? Bind { get; set; }

        /// <summary><para type="description">Property names, patterns or column hashtables to show, in order. Patterns such as Disk* expand when there are input objects; a live table that starts empty needs the exact names. Besides Name and Expression, a column hashtable takes Header, Alignment (Align), Width, MinWidth, MaxWidth, Priority, Key, Flexible, Weight, Overflow, MaxLines, Presenter, Unit, Aggregate, Highlight and FormatString (Format). FailAbove, WarnAbove, PassAbove, FailBelow, WarnBelow and PassBelow colour a number by threshold, and Role takes rules such as @{ Equals = 'Stopped'; Role = 'Fail' }. To decide the colour in a script, return markup from Expression and set Markup = $true.</para></summary>
        [Parameter]
        [SupportsWildcards]
        [ArgumentCompleter(typeof(Binding.PropertyNameCompleter))]
        public object[]? Property { get; set; }

        /// <summary><para type="description">Groups rows by a property or script block. In a live table, rows added later join their group, and a changed row moves when it brings another value.</para></summary>
        [ArgumentCompleter(typeof(Binding.PropertyNameCompleter))]
        [Parameter] public object? GroupBy { get; set; }
        /// <summary><para type="description">Adds totals for numeric columns.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter ShowTotals { get; set; }
        /// <summary><para type="description">Uses cards below this width; zero keeps a grid.</para></summary>
        [Parameter, ValidateRange(0, int.MaxValue)] [PSDefaultValue(Help = "60")]
        public int CardsBelow { get; set; } = 60;
        /// <summary><para type="description">Keeps groups in input order.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoSort { get; set; }
        /// <summary><para type="description">Wraps long cell values without limiting their line count.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter Wrap { get; set; }
        /// <summary><para type="description">Keeps the grouping property in the table columns.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter ShowGroupColumn { get; set; }

        /// <summary><para type="description">A property whose values are statuses (pass/fail/warn/skip/running).</para></summary>
        [Parameter]
        [ArgumentCompleter(typeof(Binding.PropertyNameCompleter))]
        public string? StatusProperty { get; set; }

        /// <summary><para type="description">A title above the table.</para></summary>
        [Parameter]
        public object? Title { get; set; }

        /// <summary><para type="description">A muted caption below the table.</para></summary>
        [Parameter]
        public object? Caption { get; set; }

        /// <summary><para type="description">Border: Rounded, Square, Double, Minimal or None.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "Rounded")]
        public TableBorder Border { get; set; } = TableBorder.Rounded;

        /// <summary><para type="description">Underline the header instead of drawing a separator row under it.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoHeaderSeparator { get; set; }

        /// <summary><para type="description">Fill the available width. The text columns share the spare width in proportion to their widths, while number, date and status columns keep their natural width; a column hashtable's Weight (or Flexible) decides the share instead, and Width or MaxWidth holds.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Expand { get; set; }

        /// <summary><para type="description">Creates a keyed live table using the same column and row configuration.</para></summary>
        [Parameter(Mandatory = true, ParameterSetName = "Live")] [PSDefaultValue(Help = "$false")]
        public SwitchParameter Live { get; set; }
        /// <summary><para type="description">The live widget identifier; default table.</para></summary>
        [Parameter(Position = 0, ParameterSetName = "Live")] [PSDefaultValue(Help = "table")]
        public string WidgetId { get; set; } = "table";
        /// <summary><para type="description">For Live, the input property used as the stable row key; omitted uses the first column.</para></summary>
        [Parameter(ParameterSetName = "Live")] public string? KeyProperty { get; set; }
        /// <summary><para type="description">For Live, a table model supplying columns and presentation options. Presentation parameters given beside it override the model.</para></summary>
        [Parameter(ParameterSetName = "Live")] public Table? Table { get; set; }
        /// <summary><para type="description">For Live, keeps this many recent rows; zero keeps all.</para></summary>
        [Parameter, ValidateRange(0, int.MaxValue)] [PSDefaultValue(Help = "0")]
        public int MaxRows { get; set; }
        /// <summary><para type="description">For Live, the column index or header used for sorting.</para></summary>
        [Parameter(ParameterSetName = "Live")] public object? SortColumn { get; set; }

        /// <summary><para type="description">Only displays rows whose cell values match every literal word before formatting, ignoring case. The live table retains hidden rows.</para></summary>
        [Parameter(ParameterSetName = "Live")]
        public string Filter { get; set; } = string.Empty;
        /// <summary><para type="description">For Live, sorts larger values first.</para></summary>
        [Parameter(ParameterSetName = "Live")] [PSDefaultValue(Help = "$false")]
        public SwitchParameter Descending { get; set; }

        /// <inheritdoc />
        public object? GetDynamicParameters() => _piped = PositionalData.PipedParameter(InputObject);

        /// <inheritdoc />
        protected override void BeginProcessing() {
            // With piped objects, the positional argument names the columns, as in Format-Table.
            if (PositionalData.Columns(this, InputObject, Property != null) is object[] columns) { Property = columns; InputObject = null; }
            base.BeginProcessing();
        }

        /// <inheritdoc />
        protected override void ProcessRecord() {
            if (PositionalData.Piped(_piped) is PSObject piped) { _items.Add(piped); }
            else if (InputObject != null) {
                _items.AddRange(InputObject);
            }
        }

        /// <inheritdoc />
        protected override void EndProcessing() {
            if (Bind != null) {
                PSAppScript script = new PSAppScript(Bind);
                WriteObject(script.CreateBinding(state => BuildTable(script.Invoke(state), script.Cmdlet)));
                return;
            }
            if (Property != null && Table != null) { throw new PSArgumentException("Use Property or Table, not both."); }
            var boundRows = Live.IsPresent && Table == null ? new List<(PSObject Input, object?[] Values, object? Identity)>() : null;
            Table table = Table ?? BuildTable(_items, boundRows: boundRows);
            if (Live.IsPresent && GroupBy != null) { Binding.TableBindings.RememberGrouping(table, GroupBy); }
            if (Live.IsPresent) {
                if (table.Columns.Count == 0) { throw new PSArgumentException("Live tables require columns or input objects that define them."); }
                var live = new LiveTable(table, WidgetId) { MaxRows = MaxRows, SortDescending = Descending.IsPresent, KeyProperty = KeyProperty, Filter = Filter, SortGroups = !NoSort.IsPresent };
                // A live table starts as a fixed grid; options given on the command line still win over that and over -Table.
                if (boundRows != null) { table.RowTitles = null; }
                ApplyOptions(table, true);
                if (Table != null && MyInvocation.BoundParameters.ContainsKey(nameof(ShowTotals))) {
                    table.ShowTotals = table.AutoTotals = ShowTotals.IsPresent;
                    if (!MyInvocation.BoundParameters.ContainsKey(nameof(ShowSubtotals))) { table.ShowSubtotals = ShowTotals.IsPresent; }
                }
                // The live table keeps the newest rows itself, so its limit can change later.
                if (MyInvocation.BoundParameters.ContainsKey(nameof(MaxRows))) { table.MaxRows = 0; }
                if (SortColumn != null) { live.SortColumn = ResolveColumn(table, PSWidgets.ToText(SortColumn)); }
                if (boundRows == null) { PSItems.AddAll(this, live, _items, KeyProperty); }
                else {
                    foreach (var row in boundRows) {
                        object? key = row.Identity;
                        if (KeyProperty != null && (!Values.ValueShaper.TryGetField(row.Input, KeyProperty, out key, Binding.PSShaping.Options()) || key == null || key is Values.FieldError)) {
                            throw new PSArgumentException("The row has no '" + KeyProperty + "' value to use as its key.");
                        }
                        if (key == null || key is Values.FieldError || key is Values.BudgetExceeded) { throw new PSArgumentException("The row needs an unformatted first-column value or an explicit KeyProperty for its stable key."); }
                        if (key is TableCell cell) { key = cell.HasValue ? cell.Value : Text.Markup.Strip(cell.Markup); }
                        string id = PSWidgets.KeyText(key);
                        live.Set(id, row.Values);
                        if (Binding.TableBindings.GroupOf(live, row.Input, out string? heading) is string group) { live.SetGroupAs(id, group, heading); }
                    }
                }
                WriteObject(live);
            } else { Emit(table); }
        }

        /// <summary>Builds the table from the collected input.</summary>
        /// <returns>The table.</returns>
        protected Table BuildTable() => BuildTable(_items);

        private Table BuildTable(IReadOnlyList<PSObject> items, PSCmdlet? cmdlet = null, List<(PSObject Input, object?[] Values, object? Identity)>? boundRows = null) {
            // The same columns and cell values as Show-ConsoleTable (registered views, PowerShell's table views, data keys,
            // shared value rules); -StatusProperty shows that column as status markers.
            object[]? property = Property != null && Property.Length > 0 ? Property : null;
            Values.ShapeOptions shape = Binding.PSShaping.Options();
            Table table;
            if (items.Count == 0 && property != null) {
                table = new Table();
                List<object?> columns = property.Select(PSText.Unwrap).ToList();
                // As with rows, the group heading replaces the column that would repeat it, unless that is the only one.
                bool Repeats(object? column, System.StringComparison comparison) => column is string name && GroupBy is string group && string.Equals(name, group, comparison);
                // Columns that differ only in case are different keys of a dictionary, so only the exact one is the group.
                bool caseMatters = columns.Where(column => Repeats(column, System.StringComparison.OrdinalIgnoreCase)).Distinct().Count() > 1;
                bool IsGroup(object? column) => Repeats(column, caseMatters ? System.StringComparison.Ordinal : System.StringComparison.OrdinalIgnoreCase);
                if (!ShowGroupColumn.IsPresent && columns.Any(IsGroup)) {
                    columns = columns.All(IsGroup) ? columns.GetRange(0, 1) : columns.Where(column => !IsGroup(column)).ToList();
                }
                // Without rows, the numeric columns are found once rows arrive.
                table.ShowTotals = table.AutoTotals = table.ShowSubtotals = ShowTotals.IsPresent;
                foreach (object? column in columns) {
                    table.Column(column is System.Collections.IDictionary record ? Binding.PropertyBinder.ColumnFrom(record) : new TableColumn(Text.Markup.Escape(PSWidgets.ToText(column))));
                }
            } else { table = ConsoleHostViews.TableModelCore(items, new ConsoleTableViewOptions { Property = property, GroupBy = GroupBy, ShowTotals = ShowTotals.IsPresent, NoSort = NoSort.IsPresent, ShowGroupColumn = ShowGroupColumn.IsPresent }, cmdlet ?? this,
                boundRows == null ? null : (row, values, identity) => boundRows.Add((row, values, identity))); }
            ApplyOptions(table, false);
            return table;
        }

        // A new table takes every option; an existing one (-Table, or the grid defaults of a live table) only those given.
        private void ApplyOptions(Table table, bool boundOnly) {
            bool Use(string name) => !boundOnly || MyInvocation.BoundParameters.ContainsKey(name);
            if (StatusProperty != null) {
                foreach (TableColumn column in table.Columns) {
                    if (string.Equals(column.Key, StatusProperty, System.StringComparison.OrdinalIgnoreCase) || string.Equals(Text.Markup.Strip(column.Header), StatusProperty, System.StringComparison.OrdinalIgnoreCase)) {
                        column.Presenter = Presenters.CellPresenters.FromName("StatusWord", null);
                    }
                }
            }
            if (Title != null) {
                table.Title = PSText.Markup(Title);
            }
            if (Use(nameof(MaxRows))) { table.MaxRows = MaxRows; }
            if (Use(nameof(Caption))) { table.Caption = PSText.Markup(Caption); }
            if (Use(nameof(Border))) { table.Border = Border; }
            if (Use(nameof(Expand))) { table.Expand = Expand.IsPresent; }
            if (Use(nameof(NoHeaderSeparator))) { table.HeaderSeparator = !NoHeaderSeparator.IsPresent; }
            if (Use(nameof(CardsBelow))) { table.CardsBelow = CardsBelow; }
            if (Wrap.IsPresent) { table.WrapLines = 0; }
            else if (boundOnly && Use(nameof(Wrap))) { table.WrapLines = new Table().WrapLines; }
            ApplyTableConfiguration(table);
        }

        private static int ResolveColumn(Table table, string name) {
            if (int.TryParse(name, out int index)) {
                if (index < 0 || index >= table.Columns.Count) { throw new PSArgumentOutOfRangeException(nameof(SortColumn)); }
                return index;
            }
            for (int i = 0; i < table.Columns.Count; i++) {
                if (string.Equals(Text.Markup.Strip(table.Columns[i].Header), name, System.StringComparison.OrdinalIgnoreCase)) { return i; }
            }
            throw new PSArgumentException("The table has no column '" + name + "'.");
        }

        /// <summary>Emits the built table (Show-ConsoleTable overrides this to write it).</summary>
        /// <param name="table">The table.</param>
        protected virtual void Emit(Table table) => WriteObject(table);


    }
}
