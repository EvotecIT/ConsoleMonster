using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management.Automation;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Data;
using ConsoleMonster.Layout;
using ConsoleMonster.PowerShell.Binding;
using ConsoleMonster.Presenters;
using ConsoleMonster.Values;
using ConsoleMonster.Widgets;
using ConsoleMonster.PowerShell.Display;

namespace ConsoleMonster.PowerShell {
    /// <summary>Options for building tables (PSFormatting.BuildTable and BuildTables) beyond the columns.</summary>
    internal sealed class TableBuildOptions {
        public bool Total { get; set; }

        public bool AutoPresenters { get; set; } = true;

        public PSCmdlet? Cmdlet { get; set; }

        public CultureInfo? Culture { get; set; }

        public bool ShowGroupColumn { get; set; }

        public bool NoSort { get; set; }

        /// <summary>The automatic view masks fields that hold secrets, as the prompt does.</summary>
        public bool MaskSecrets { get; set; }
    }

    internal static class PSFormatting {
        // Record titles (with an Id after a name) are computed for record and card views up to this many rows.
        private const int TitledRows = 200;

        /// <summary>
        /// The items to show: a single collection passed as one object (<c>,$list</c>, a function that returns a list, a data
        /// table) is shown as its items; anything else as it is.
        /// </summary>
        // The type a bare Length or Size is judged by (a byte count only on files and streams): the wrapped object's own type,
        // or a file type for Select-Object and deserialized copies of files (Selected.System.IO.FileInfo,
        // Deserialized.System.IO.FileInfo).
        internal static Type? SourceType(PSObject? item) {
            if (item == null) { return null; }
            object source = item.BaseObject;
            if (!(source is PSCustomObject)) { return source.GetType(); }
            foreach (string name in item.TypeNames) {
                if (CellPresenters.IsFileTypeName(name)) { return typeof(System.IO.FileSystemInfo); }
            }
            return null;
        }

        // One source for a column shared by many rows: a file or stream source only when every row is one, so a count on a
        // non-file row never shows as bytes because a file came first.
        internal static Type? SharedSource(IEnumerable<PSObject> items) {
            Type? shared = null;
            foreach (PSObject item in items) {
                Type? source = CellPresenters.ByteSource(SourceType(item), null);
                if (source == null) { return null; }
                shared ??= source;
            }
            return shared;
        }

        internal static IReadOnlyList<PSObject> Expand(IReadOnlyList<PSObject> items, ShapeOptions options) {
            bool data = items.Count > 0 && items.All(item => item != null && (item.BaseObject is System.Data.DataTable || item.BaseObject is System.Data.DataSet));
            if (!data && (items.Count != 1 || items[0] == null)) {
                return items;
            }
            List<PSObject> expanded = new List<PSObject>();
            foreach (PSObject item in items) {
                object? prepared = ValueShaper.Prepare(item, options);
                if (prepared == null || ValueShaper.IsScalar(prepared) || ValueShaper.IsStructural(prepared) || !ValueShaper.TryGetItems(prepared, out System.Collections.IEnumerable? sequence)) {
                    expanded.Add(item);
                    continue;
                }
                foreach (object? child in sequence!) {
                    if (child == null) {
                        continue;
                    }
                    // A data set is its tables' rows (one table per run, since each table has its own columns).
                    if (child is System.Data.DataTable table) {
                        foreach (System.Data.DataRow row in table.Rows) {
                            expanded.Add(PSObject.AsPSObject(row));
                        }
                    } else {
                        expanded.Add(PSObject.AsPSObject(child));
                    }
                }
            }
            return expanded;
        }

        // A column with no value on any row is left out of views that ask for it; the key column always stays.
        private static void DropEmptyColumns(List<BoundColumn> columns, List<object?[]> rows) {
            if (rows.Count == 0) { return; }
            for (int c = columns.Count - 1; c >= 0 && columns.Count > 1; c--) {
                if (columns[c].Column.IsKey || !rows.All(row => PresenterValues.IsEmpty(row[c]))) { continue; }
                columns.RemoveAt(c);
                for (int r = 0; r < rows.Count; r++) {
                    object?[] values = new object?[rows[r].Length - 1];
                    Array.Copy(rows[r], 0, values, 0, c);
                    Array.Copy(rows[r], c + 1, values, c, values.Length - c);
                    rows[r] = values;
                }
            }
        }

        // Registered row views (an ACL's access rules) display new row objects; the source objects are only read. An object
        // whose rows fail or are empty stays itself, with PowerShell's own columns, and a failure is reported to the cmdlet.
        internal static IReadOnlyList<PSObject> ExpandRows(IReadOnlyList<PSObject> items, PSCmdlet? cmdlet = null) {
            List<PSObject>? expanded = null;
            for (int i = 0; i < items.Count; i++) {
                ScriptBlock? rows = items[i] == null ? null : ConsoleFormatting.Find(items[i])?.Rows;
                if (rows == null) {
                    expanded?.Add(items[i]);
                    continue;
                }
                if (expanded == null) {
                    expanded = new List<PSObject>(items.Count);
                    for (int j = 0; j < i; j++) { expanded.Add(items[j]); }
                }
                List<PSObject> made = new List<PSObject>();
                try {
                    foreach (PSObject row in rows.InvokeWithContext(null, new List<PSVariable> { new PSVariable("_", items[i]) })) {
                        if (row != null) { made.Add(row); }
                    }
                } catch (RuntimeException error) {
                    made.Clear();
                    cmdlet?.WriteError(new ErrorRecord(error.ErrorRecord, error));
                }
                if (made.Count == 0) { expanded.Add(items[i]); } else { expanded.AddRange(made); }
            }
            return expanded ?? items;
        }

        /// <summary>Consecutive objects of one kind (see <see cref="ColumnResolver.RunKey"/>): each run is its own table, as Format-Table switches format when the type changes.</summary>
        internal static List<IReadOnlyList<PSObject>> Runs(IReadOnlyList<PSObject> items, ShapeOptions options) {
            List<IReadOnlyList<PSObject>> runs = new List<IReadOnlyList<PSObject>>();
            List<PSObject>? current = null;
            string? key = null;
            foreach (PSObject item in items) {
                string itemKey = ColumnResolver.RunKey(item, options);
                if (current == null || !string.Equals(itemKey, key, StringComparison.Ordinal)) {
                    current = new List<PSObject>();
                    runs.Add(current);
                    key = itemKey;
                }
                current.Add(item);
            }
            return runs;
        }

        /// <summary>
        /// The widgets for objects: one table per run of objects of one kind (explicit properties keep one table), a single
        /// dictionary as a key/value record. Every widget gets the same configuration through <paramref name="configure"/>.
        /// </summary>
        internal static List<IWidget> BuildTables(IReadOnlyList<PSObject> items, object[]? property, object? groupBy, TableBuildOptions options, Action<Table>? configure = null) {
            // Module groups must be installed before Runs partitions objects by their registered group identity.
            if (options.Cmdlet != null) { ConsoleModuleViews.Discover(options.Cmdlet); }
            ShapeOptions shape = PSShaping.Options(options.Culture);
            shape.MaskSecrets = options.MaskSecrets && SecretValues.Enabled;
            IReadOnlyList<PSObject> expanded = Expand(items, shape);
            List<IReadOnlyList<PSObject>> runs = property != null && property.Length > 0 ? new List<IReadOnlyList<PSObject>> { expanded } : Runs(expanded, shape);
            List<IWidget> widgets = new List<IWidget>();
            foreach (IReadOnlyList<PSObject> run in runs) {
                if (run.Count == 1 && groupBy == null && (property == null || property.Length == 0) && ValueShaper.Prepare(run[0], shape) is System.Collections.IDictionary) {
                    // The caller's table settings still apply: the configuration runs on a stand-in table (so a title meant
                    // for the first widget stays first), then its title heads the record and its caption becomes the
                    // record's summary line, as in card view. Borders, widths and row limits have no record equivalent.
                    Table settings = new Table();
                    configure?.Invoke(settings);
                    IWidget record = BuildList(run, null, null, false, 1, settings.Title, options.Culture, options.Cmdlet, maskSecrets: options.MaskSecrets);
                    if (record is RecordView view && !string.IsNullOrEmpty(settings.Caption)) {
                        view.Summary = Text.Markup.Strip(settings.Caption!);
                    }
                    widgets.Add(record);
                    continue;
                }
                Table table = BuildTable(run, property, groupBy, options, shape);
                configure?.Invoke(table);
                widgets.Add(table);
            }
            return widgets;
        }

        internal static Table BuildTable(IReadOnlyList<PSObject> items, object[]? property, object? groupBy, bool total, bool autoPresenters = false, PSCmdlet? cmdlet = null, CultureInfo? culture = null) =>
            BuildTable(items, property, groupBy, new TableBuildOptions { Total = total, AutoPresenters = autoPresenters, Cmdlet = cmdlet, Culture = culture }, null);

        internal static Table BuildTable(IReadOnlyList<PSObject> items, object[]? property, object? groupBy, TableBuildOptions options, ShapeOptions? shapeOptions, Action<PSObject, object?[], object?>? boundRow = null) {
            ShapeOptions shape = shapeOptions ?? PSShaping.Options(options.Culture);
            ShapeBudget budget = ShapeBudget.For(shape);
            ConsoleViewRegistration? view = null;
            object[]? resolved = property;
            IReadOnlyList<string> omitted = Array.Empty<string>();
            if (resolved == null || resolved.Length == 0) {
                items = ExpandRows(items, options.Cmdlet);
                resolved = ColumnResolver.Resolve(items, options.Cmdlet, shape, out view, out omitted);
            }
            // A registered row view can add the property, as for the matches of Select-String.
            PropertyBinder.WarnUnmatchedGroup(items, property, groupBy, shape, options.Cmdlet);
            // Repeated module names belong in the group heading. Decide this before removing the matching column.
            if (property == null && groupBy == null && view?.GroupRepeatedOnly == true && view.GroupBy != null
                && items.Count >= view.GroupMinimumRows && GroupBinder.Group(items, view.GroupBy, false, shape).Any(group => group.Value.Count > 1)) {
                groupBy = view.GroupBy;
            }
            PropertyBinder.WarnUnmatched(items, property, shape, options.Cmdlet);
            List<BoundColumn> columns = PropertyBinder.Bind(items, resolved, shape, options.Cmdlet).ToList();
            string? groupSource = options.ShowGroupColumn || columns.Count <= 1 ? null : PropertyBinder.SourceProperty(groupBy, items.Count > 0 ? items[0] : null);
            if (groupSource != null) {
                // The group heading names the key; a column repeating it on every row adds nothing. Columns are compared by
                // where their values come from, so the process view's ProcessName (an alias of Name) goes with -GroupBy Name.
                // Aliases are resolved on the first item: a grouped table normally holds one type.
                PSObject? sample = items.Count > 0 ? items[0] : null;
                string? typed = groupBy as string;
                StringComparison comparison = sample != null && ValueShaper.Prepare(sample, shape) is object prepared && ValueShaper.IsStructural(prepared) ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                Predicate<BoundColumn> repeatsKey = column => (typed != null && string.Equals(column.Name, typed, comparison))
                    || string.Equals(column.SourceProperty(sample), groupSource, comparison);
                if (columns.Exists(column => !repeatsKey(column))) {
                    columns.RemoveAll(repeatsKey);
                }
                if (!columns.Any(column => column.Column.IsKey) && columns.Count > 0) {
                    int key = ValueShaper.TitleIndex(columns.Select(column => column.Name).ToList());
                    columns[key >= 0 ? key : 0].Column.IsKey = true;
                }
            }
            List<object?[]> rows = new List<object?[]>(items.Count);
            foreach (PSObject item in items) {
                object?[] values = Values(columns, item, shape, budget, out object? identity);
                rows.Add(values);
                boundRow?.Invoke(item, values, identity);
            }
            // Live tables keep every bound column so later updates fill the same cells.
            if (view?.HideEmptyColumns == true && (property == null || property.Length == 0) && boundRow == null) { DropEmptyColumns(columns, rows); }
            ChoosePresenters(columns, rows, options.AutoPresenters, SharedSource(items));
            // A lone record's heading can be cut short; its key (Measure-Object's property) is also a wrapped field.
            Table table = new Table { GroupHeadersAsRows = view?.GroupHeadersAsRows == true, ShowKeyField = view?.SingleRecord == true, OmittedColumns = omitted };
            foreach (BoundColumn column in columns) {
                table.Column(column.Column);
                TableBindings.Remember(column);
            }
            if (options.Total) {
                MarkNumericTotals(columns, rows);
                table.ShowTotals = true;
            }
            object? grouping = groupBy;
            if (view != null && property == null && grouping == null && view.Title != null) {
                // A registered view's title (files: "Directory: ..."): a shared title heads the table, different ones group it.
                string? title = SharedTitle(items, view.Title);
                if (title != null) {
                    // An empty shared title (Select-String over piped text) means no heading.
                    if (title.Length > 0) {
                        table.Title = Text.Markup.Escape(title);
                        // Built-in headings (Directory:, a registry key, a certificate store) start at the table's edge,
                        // as their record layout and PowerShell's own headings do.
                        if (view.IsBuiltIn) { table.TitleIndent = 0; }
                    }
                } else {
                    grouping = view.Title;
                }
            }
            if (view?.GroupBy != null && property == null && grouping == null && items.Count >= view.GroupMinimumRows
                && (!view.GroupRepeatedOnly || GroupBinder.Group(items, view.GroupBy, false, shape).Any(group => group.Value.Count > 1))) {
                grouping = view.GroupBy;
            }
            // Record and card headings: the key column's value (a name-like column picked by the title rule) with an Id
            // column's value after it, "pwsh (90836)". Without a name-like key column, the key cell itself is the heading.
            int keyColumn = columns.FindIndex(column => column.Column.IsKey);
            int idColumn = IdColumn(columns, keyColumn);
            bool titled = items.Count <= TitledRows && keyColumn >= 0 && idColumn >= 0 && ValueShaper.TitleIndex(columns.Select(column => column.Name).ToList()) == keyColumn;
            List<string?> titles = new List<string?>();
            if (grouping != null) {
                if (boundRow != null) { TableBindings.RememberGrouping(table, grouping); }
                table.ShowSubtotals = options.Total;
                Dictionary<PSObject, int> index = new Dictionary<PSObject, int>(ReferenceComparer.Instance);
                for (int i = 0; i < items.Count; i++) {
                    index[items[i]] = i;
                }
                foreach (KeyValuePair<string, IReadOnlyList<PSObject>> group in GroupBinder.Group(items, grouping, !options.NoSort, shape)) {
                    table.Group(Text.Markup.Escape(group.Key));
                    foreach (PSObject item in group.Value) {
                        table.Values(rows[index[item]]);
                        if (titled) {
                            titles.Add(KeyTitle(rows[index[item]][keyColumn], rows[index[item]][idColumn]));
                        }
                    }
                }
            } else {
                for (int i = 0; i < items.Count; i++) {
                    table.Values(rows[i]);
                    if (titled) {
                        titles.Add(KeyTitle(rows[i][keyColumn], rows[i][idColumn]));
                    }
                }
            }
            if (titled) {
                table.RowTitles = titles;
            }
            return table;
        }

        // A record or card title: the shared title rule (pwsh (90836)); values have none.
        private static readonly string[] IdNames = { "Id", "ProcessId", "PID" };

        // The first Id-like column other than the key, or -1.
        private static int IdColumn(IReadOnlyList<BoundColumn> columns, int keyColumn) {
            foreach (string name in IdNames) {
                for (int c = 0; c < columns.Count; c++) {
                    if (c != keyColumn && string.Equals(columns[c].Name, name, StringComparison.OrdinalIgnoreCase)) {
                        return c;
                    }
                }
            }
            return -1;
        }

        // "pwsh (90836)" from the key cell and the Id cell (already read, so no getter runs again); null when the key is empty.
        private static string? KeyTitle(object? key, object? id, ShapeOptions? shape = null, ShapeBudget? budget = null) {
            string keyText = CellText(key, shape, budget);
            if (keyText.Length == 0) {
                return null;
            }
            string idText = id is TableCell || id is FieldError || id is BudgetExceeded ? string.Empty : Convert.ToString(id is PSObject wrapped ? wrapped.BaseObject : id, CultureInfo.InvariantCulture) ?? string.Empty;
            return idText.Length == 0 || string.Equals(idText, keyText, StringComparison.OrdinalIgnoreCase) ? keyText : keyText + " (" + idText + ")";
        }

        private static string CellText(object? value, ShapeOptions? shape, ShapeBudget? budget) {
            switch (value) {
                case null:
                    return string.Empty;
                case TableCell cell:
                    return Text.Markup.Strip(cell.Markup);
                case Text.RichText rich:
                    return Text.Markup.Strip(rich.ToMarkup());
                default:
                    // A name that is a list or a record (JSON, nested objects) reads as its joined items or its own title.
                    return ValueShaper.IsScalar(value) ? ValueShaper.ScalarText(value) : ValueShaper.Text(value, shape ?? PSShaping.Options(), budget);
            }
        }

        // Identifier numbers (Id, PID, Port, Index, Year...) never get thousands separators; with autoPresenters, presenters
        // by member name and type too (bytes for WorkingSet64 or SizeBytes, and for a file's Length; dates, durations,
        // status-like enums). Columns with a presenter only receive values the presenter can format.
        internal static void ChoosePresenters(List<BoundColumn> columns, List<object?[]> rows, bool autoPresenters, Type? sourceType = null) {
            for (int c = 0; c < columns.Count; c++) {
                TableColumn column = columns[c].Column;
                object? sample = null;
                foreach (object?[] row in rows) {
                    if (row[c] != null && !(row[c] is TableCell)) {
                        sample = row[c];
                        break;
                    }
                }
                if (sample == null || column.Presenter != null) {
                    continue;
                }
                if (CellPresenters.ForColumn(columns[c].Name, sample) is ICellPresenter inferred) {
                    // Identifiers and status columns are inferred in every command (and typed C# tables), not only in Out-ConsoleDefault's views.
                    column.Presenter = inferred;
                } else if (autoPresenters) {
                    column.Presenter = CellPresenters.ForMember(columns[c].Name, sample.GetType(), sourceType);
                }
            }
        }

        // summarizeNested is the automatic view: nested JSON-like data shows its fields within the same limits as the prompt,
        // other nested objects and collections become one summary line each instead of an expanded block, and hidden empty fields and fields past the limit are counted.
        internal static IWidget BuildList(IReadOnlyList<PSObject> items, object[]? property, object? groupBy, bool showEmpty, int depth, string? title, CultureInfo? culture = null, PSCmdlet? cmdlet = null, bool summarizeNested = false, bool maskSecrets = false) {
            if (cmdlet != null) { ConsoleModuleViews.Discover(cmdlet); }
            CultureInfo resolved = ResolveCulture(culture);
            ShapeOptions shape = PSShaping.Options(culture);
            shape.MaskSecrets = (summarizeNested || maskSecrets) && SecretValues.Enabled;
            ShapeBudget budget = ShapeBudget.For(shape);
            IReadOnlyList<PSObject> expanded = Expand(items, shape);
            // Registered row views define their fields on the rows (match lines, access rules), as tables do.
            if (property == null || property.Length == 0) { expanded = ExpandRows(expanded, cmdlet); }
            if (expanded.Count > 0 && expanded.All(item => PSShaping.IsValueLike(item, shape))) {
                // Values have no fields: one line each, as text.
                string lines = string.Join("\n", expanded.Select(item => Text.Markup.Escape(ValueShaper.ShapedText(item, shape, ShapeBudget.For(shape)))));
                return title == null ? Placeholders.Block(lines) : new Rows(TextBlock.FromMarkup(title), Placeholders.Block(lines));
            }
            RecordView view = new RecordView(title) { HideEmpty = !showEmpty };
            if (expanded.Count > 1 || groupBy != null) {
                view.Summary = expanded.Count.ToString("N0", resolved) + (expanded.Count == 1 ? " record" : " records");
            }
            List<IReadOnlyList<PSObject>> runs = property != null && property.Length > 0 ? new List<IReadOnlyList<PSObject>> { expanded } : Runs(expanded, shape);
            PropertyBinder.WarnUnmatched(expanded, property, shape, cmdlet);
            PropertyBinder.WarnUnmatchedGroup(expanded, property, groupBy, shape, cmdlet);
            foreach (IReadOnlyList<PSObject> run in runs) {
                object[]? specs = property;
                int omitted = 0;
                if (specs == null || specs.Length == 0) {
                    // A list has vertical room: objects listed by their own fields keep more of them than a table does.
                    specs = ColumnResolver.Resolve(run, cmdlet, shape, Math.Max(shape.MaxFields, ListFields), out _, out IReadOnlyList<string> names);
                    omitted = names.Count;
                }
                IReadOnlyList<BoundColumn> columns = PropertyBinder.Bind(run, specs, shape, cmdlet);
                // The heading comes from a name-like column (Name, DisplayName, ...) with an Id column after it; that column is
                // not repeated below the heading. Without a name-like column the heading is the record's title (or type) and
                // every column is listed.
                int key = ValueShaper.TitleIndex(columns.Select(column => column.Name).ToList());
                if (groupBy != null) {
                    foreach (KeyValuePair<string, IReadOnlyList<PSObject>> group in GroupBinder.Group(run, groupBy, true, shape)) {
                        view.Section(Text.Markup.Escape(group.Key));
                        foreach (PSObject item in group.Value) {
                            AddRecord(view, columns, key, item, 1, depth, true, shape, budget, summarizeNested, omitted);
                        }
                    }
                } else {
                    // A lone dictionary without a caller's title shows its entries with no heading, as PowerShell shows a
                    // hashtable: every key, a Name key included, is a field (otherwise the heading would be its type name or a
                    // key's value).
                    bool lone = expanded.Count == 1 && title == null && ValueShaper.Prepare(run[0], shape) is System.Collections.IDictionary;
                    foreach (PSObject item in run) {
                        AddRecord(view, columns, key, item, 0, depth, (expanded.Count > 1 || title == null) && !lone, shape, budget, summarizeNested, omitted);
                    }
                }
            }
            return view;
        }

        internal static InspectorOptions InspectorOptions(int depth, int maxItems, string[]? include, string[]? exclude, int maxNodes = 5000, object? root = null, bool rootDefaultDisplay = false) {
            // PowerShell objects around dictionaries, collections, scalars and data values inspect as those; other objects
            // through their PowerShell properties (nested ones show only their default display set).
            InspectorOptions options = new InspectorOptions {
                MaxDepth = depth,
                MaxItems = maxItems,
                MaxNodes = maxNodes,
                Unwrap = PSObjectMemberSource.UnwrapPSObject,
                Identity = PSObjectMemberSource.Identity
            };
            options.Sources.Add(new DirectoryEntryMemberSource());
            options.Sources.Add(new PSObjectMemberSource { Root = root, RootDefaultDisplay = rootDefaultDisplay && (include == null || include.Length == 0) });
            if (rootDefaultDisplay) { options.DepthLimitLabel = (value, budget) => PSShaping.DepthLabel(value, include, exclude, budget); }
            if (include != null) {
                foreach (string name in include) {
                    options.Include.Add(name);
                }
            }
            if (exclude != null) {
                foreach (string name in exclude) {
                    options.Exclude.Add(name);
                }
            }
            return options;
        }

        internal static CultureInfo ResolveCulture(CultureInfo? culture) {
            return culture ?? Terminal.Profile.Culture ?? CultureInfo.CurrentCulture;
        }

        internal static void Write(PSCmdlet cmdlet, IWidget widget, int width, CultureInfo? culture = null, bool appendBlankLine = true) {
            TerminalProfile profile = Terminal.GetCurrentProfile();
            if (culture != null) {
                profile = profile.WithCulture(culture);
            }
            if (width > 0) {
                profile = profile.WithSize(width, profile.Height);
            }
            // A blank line after each block, as Format-Table does, so consecutive outputs stay apart.
            HostOutput.Write(cmdlet, appendBlankLine ? new Rows(widget, TextBlock.FromMarkup(string.Empty)) : widget, profile, width > 0);
        }

        /// <summary>
        /// The output of a structured Show-Console command, so every PowerShell consumer gets it:
        /// <list type="bullet">
        /// <item>a caller requesting plain text: one rendered string;</item>
        /// <item>followed by another command (| Out-String, | Out-File, | Set-Content, | more): the rendered lines as strings;</item>
        /// <item>PowerShell 7.2+ on a local console, typed at the prompt (or run by -Command) and last in its pipeline: a
        /// <see cref="ConsoleRendering"/> object that ConsoleMonster's format view draws in colour, while $x = ..., &gt; file,
        /// -OutVariable, *&gt; and Out-String get plain text through $PSStyle.OutputRendering;</item>
        /// <item>otherwise (inside a script or function, Windows PowerShell 5.1, jobs, remoting, other hosts,
        /// Use-ConsoleTarget): drawn through the host as before, so a function's output never gains a table object; use
        /// AsWidget followed by Export-ConsoleFrame -Format Text to capture there.</item>
        /// </list>
        /// With pass-through enabled the view is drawn through the host and the input objects are written instead; plain-text rendering and
        /// pass-through together are refused, as one stream would mix text and objects.
        /// </summary>
        internal static void Emit(PSCmdlet cmdlet, IWidget widget, int width, CultureInfo? culture, bool asString, bool passThru = false, bool appendBlankLine = true) {
            if (asString && passThru) {
                cmdlet.ThrowTerminatingError(new ErrorRecord(
                    new ArgumentException("-AsString and -PassThru cannot be used together: -AsString writes the view as text, -PassThru writes the input objects."),
                    "AsStringWithPassThru", ErrorCategory.InvalidArgument, null));
            }
            if (asString) {
                cmdlet.WriteObject(WidgetFormatter.Render(widget, cmdlet.Host, "PlainText", width, culture));
                return;
            }
            if (!passThru && cmdlet.MyInvocation.PipelinePosition < cmdlet.MyInvocation.PipelineLength) {
                foreach (string line in CaptureText(cmdlet, widget, width, culture).Split('\n')) {
                    cmdlet.WriteObject(line);
                }
                return;
            }
            // PowerShell's formatter wraps format-view output at the host's width: an explicit -Width wider than the host
            // keeps the host route, so the requested layout is not broken up.
            int hostWidth = HostWidth.Visible(cmdlet.Host);
            bool fits = width <= 0 || hostWidth <= 1 || width < hostWidth;
            if (!passThru && fits && EmitsRendering(cmdlet)) {
                // A blank line after the block, as Format-Table and the host route print.
                cmdlet.WriteObject(new ConsoleRendering(appendBlankLine ? new Rows(widget, TextBlock.FromMarkup(string.Empty)) : widget, width, culture));
                return;
            }
            Write(cmdlet, widget, width, culture, appendBlankLine);
        }

        // Text for a capturing consumer: plain unless $PSStyle.OutputRendering is Ansi.
        private static string CaptureText(PSCmdlet cmdlet, IWidget widget, int width, CultureInfo? culture) =>
            WidgetFormatter.Render(widget, cmdlet.Host, string.Equals(OutputRendering(cmdlet), "Ansi", StringComparison.OrdinalIgnoreCase) ? "Ansi" : "PlainText", width, culture);

        // $PSStyle.OutputRendering as text (PowerShell 7.2+), or null without $PSStyle (Windows PowerShell 5.1).
        private static string? OutputRendering(PSCmdlet cmdlet) {
            try {
                object? style = cmdlet.SessionState.PSVariable.GetValue("PSStyle");
                return style == null ? null : Convert.ToString(PSObject.AsPSObject(style).Properties["OutputRendering"]?.Value, CultureInfo.InvariantCulture);
            } catch (Exception ex) when (!(ex is PipelineStoppedException)) {
                return null;
            }
        }

        // PowerShell 7.2+ ($PSStyle strips colour for captured output) on a local interactive host, output not sent
        // elsewhere by Use-ConsoleTarget. Jobs and remoting keep the host route (an object would be serialized there).
        // Only a command typed at the prompt (CommandOrigin Runspace) writes the object: inside a script, function or
        // script block the output belongs to the caller ($x = Get-Report, $null = Show-Report, if (Show-Report)), so the
        // view is drawn on the screen as before.
        private static bool EmitsRendering(PSCmdlet cmdlet) {
            if (cmdlet.MyInvocation.CommandOrigin != CommandOrigin.Runspace) {
                return false;
            }
            if (OutputRendering(cmdlet) == null || !Terminal.IsConsole(Terminal.Target)) {
                return false;
            }
            string host = cmdlet.Host?.Name ?? string.Empty;
            return string.Equals(host, "ConsoleHost", StringComparison.Ordinal) || host.IndexOf("Visual Studio Code", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// The number of members a .NET object shows through the shared value rules, for the default tree depth: values,
        /// dictionaries and PSCustomObjects (parsed JSON, configuration) count as 0, so data keeps its full default depth.
        /// </summary>
        internal static int FieldCount(PSObject item) {
            ShapeOptions shape = Binding.PSShaping.Options();
            if (Binding.PSShaping.IsValueLike(item, shape) || item.BaseObject is PSCustomObject) {
                return 0;
            }
            object? prepared = ValueShaper.Prepare(item, shape);
            if (prepared is System.Collections.IDictionary) {
                return 0;
            }
            return prepared == null ? 0 : ValueShaper.Fields(prepared, shape).Count;
        }

        /// <summary>
        /// The view of a script's output, shaped as the Show-Console commands shape it: widgets as they are, text as lines,
        /// objects as tables (one object stays a one-row table, so a watched view keeps its shape), one dictionary as a
        /// record; an empty output is an empty line.
        /// </summary>
        internal static IWidget ViewOf(IReadOnlyList<PSObject> output, PSCmdlet cmdlet) {
            List<IWidget> parts = new List<IWidget>();
            List<PSObject> objects = new List<PSObject>();
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            void Flush() {
                if (text.Length > 0) {
                    parts.Add(TextBlock.FromMarkup(Text.Markup.Escape(text.ToString().TrimEnd('\n'))));
                    text.Clear();
                }
                if (objects.Count > 0) {
                    parts.AddRange(BuildTables(objects.ToArray(), null, null, new TableBuildOptions { Cmdlet = cmdlet }, table => table.RecordViewRows = 0));
                    objects.Clear();
                }
            }
            foreach (PSObject item in output) {
                if (item == null) {
                    continue;
                }
                if (item.BaseObject is IWidget widget) {
                    Flush();
                    parts.Add(widget);
                } else if (item.BaseObject is string line) {
                    if (objects.Count > 0) {
                        Flush();
                    }
                    text.Append(line).Append('\n');
                } else {
                    if (text.Length > 0) {
                        Flush();
                    }
                    objects.Add(item);
                }
            }
            Flush();
            return parts.Count == 0 ? TextBlock.FromMarkup(string.Empty) : Combine(parts);
        }

        /// <summary>Several widgets as one: a single one as it is, more with a blank line between them.</summary>
        internal static IWidget Combine(IReadOnlyList<IWidget> widgets) =>
            widgets.Count == 1 ? widgets[0] : new Rows(widgets.ToArray()) { Gap = 1 };

        private const int ListFields = 30;

        private static void AddRecord(RecordView view, IReadOnlyList<BoundColumn> columns, int key, PSObject item, int level, int depth, bool heading, ShapeOptions shape, ShapeBudget budget, bool summarizeNested = false, int omitted = 0) {
            int fieldLevel = level;
            // Cell text and titles get an allowance per record; slow getters are guarded across the whole list.
            ShapeBudget record = ShapeBudget.For(shape);
            object?[] values = new object?[columns.Count];
            for (int c = 0; c < columns.Count; c++) {
                values[c] = Read(columns[c], item, budget);
            }
            bool[] masked = MaskSecretFields(columns, item, values, shape);
            // A key whose getter failed or that holds a secret is not the heading: it stays a field, so its marker shows.
            if (key >= 0 && (values[key] is FieldError || values[key] is BudgetExceeded || masked[key])) {
                key = -1;
            }
            if (heading) {
                string? title = key >= 0 ? KeyTitle(ValueShaper.Prepare(values[key], shape), IdValue(columns, key, values), shape, record) : null;
                view.Heading(Text.Markup.Escape(title ?? PSShaping.Title(item, shape, record)), level);
                fieldLevel = level + 1;
            }
            int shown = 0;
            int visible = 0;
            EverydayDataView.NestedFields? nested = summarizeNested ? new EverydayDataView.NestedFields(view, fieldLevel) : null;
            for (int c = 0; c < columns.Count; c++) {
                if (heading && c == key) {
                    continue;
                }
                object? value = values[c];
                TableColumn column = columns[c].Column;
                string label = Text.Markup.Strip(column.Header);
                shown++;
                if (!PresenterValues.IsEmpty(value is PSObject wrapped ? wrapped.BaseObject : value)) {
                    visible++;
                }
                if (value is TableCell own) {
                    // A masked secret, text formatted with a role, or a value with the column's presenter.
                    view.FieldAt(fieldLevel, label, own, column.Presenter);
                    continue;
                }
                if (value is FieldError error) {
                    view.FieldAt(fieldLevel, label, TableCell.ForStatus(Styling.StatusKind.Warn, error.Message));
                    continue;
                }
                if (value is BudgetExceeded) {
                    view.FieldAt(fieldLevel, label, new TableCell("[muted]…[/]"));
                    continue;
                }
                object? prepared = ValueShaper.Prepare(value, shape);
                if (nested != null && prepared != null && column.Presenter == null && NeedsNesting(prepared, shape) && nested.TryAdd(label, prepared)) {
                    continue;
                }
                if (summarizeNested && prepared != null && column.Presenter == null && NeedsNesting(prepared, shape)) {
                    view.FieldAt(fieldLevel, label, new TableCell(NestedSummary(value!, prepared, shape, record)));
                    continue;
                }
                if (summarizeNested && column.Presenter == null && prepared is string text && TextPreview(text) is string preview) {
                    view.FieldAt(fieldLevel, label, new TableCell(preview));
                    continue;
                }
                if (depth > 0 && prepared != null && column.Presenter == null && NeedsNesting(prepared, shape)) {
                    view.Heading(Text.Markup.Escape(label), fieldLevel);
                    view.WidgetAt(fieldLevel + 1, InspectorBody(value!, depth, shape.MaskSecrets ? label : null));
                    continue;
                }
                object? cell = column.Presenter != null && PSShaping.IsPresentable(prepared) ? prepared : PSShaping.Cell(value, column, shape, record);
                // Status fields get their marker in records too, as status columns do in tables.
                view.FieldAt(fieldLevel, label, cell as TableCell ?? TableCell.FromValue(cell), column.Presenter ?? CellPresenters.ForStatus(columns[c].Name, prepared)
                    ?? (prepared == null ? null : CellPresenters.ForMember(columns[c].Name, prepared.GetType(), SourceType(item))));
            }
            nested?.Complete();
            if (shown == 0) {
                view.FieldAt(fieldLevel, "fields", new TableCell("[muted]none[/]"));
            } else if (visible == 0 && view.HideEmpty) {
                // Every field is empty: the record still shows (its heading would otherwise vanish with its empty fields).
                view.FieldAt(fieldLevel, "fields", new TableCell("[muted]all empty[/]"));
            } else if (summarizeNested) {
                // Nothing leaves the automatic view without a trace: hidden empty fields and fields past the limit are counted.
                List<string> notes = new List<string>();
                if (view.HideEmpty && shown > visible) { notes.Add("+" + (shown - visible).ToString("N0", CultureInfo.InvariantCulture) + " empty"); }
                if (omitted > 0) { notes.Add("+" + omitted.ToString("N0", CultureInfo.InvariantCulture) + (omitted == 1 ? " more field" : " more fields")); }
                // A dim line at the key column, as the tree ends a record with its empty count.
                if (notes.Count > 0) { view.WidgetAt(fieldLevel, TextBlock.FromMarkup("[muted]" + string.Join("  ", notes) + "[/]")); }
            }
        }

        private const int PreviewLines = 3;

        // Long multi-line text (release notes, a script, a log) in the automatic view: its first lines and a count of the
        // rest, so one field cannot push the record off the screen. Null when the text is short enough to show whole.
        private static string? TextPreview(string text) {
            string[] lines = text.TrimEnd('\r', '\n').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length <= PreviewLines + 1) {
                return null;
            }
            int more = lines.Length - PreviewLines;
            return Text.Markup.Escape(string.Join("\n", lines, 0, PreviewLines)) + "\n[muted]+" + more.ToString("N0", CultureInfo.InvariantCulture) + " lines[/]";
        }

        // One line for a nested record in the automatic view: its identity and how many more fields it has; a collection
        // of records as its item count.
        private static string NestedSummary(object value, object prepared, ShapeOptions shape, ShapeBudget budget) {
            if (!ValueShaper.IsStructural(prepared) && ValueShaper.TryGetItems(prepared, out System.Collections.IEnumerable? items)) {
                int count = 0;
                foreach (object? _ in items!) { count++; }
                return "[muted]" + count.ToString("N0", CultureInfo.InvariantCulture) + (count == 1 ? " item" : " items") + "[/]";
            }
            int fields = ValueShaper.Fields(prepared, shape).Count;
            HashSet<string> identity = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string title = PSShaping.IdentityTitle(PSObject.AsPSObject(value), shape, budget, identity);
            // The same identity rule as nested labels in trees: a Key alone does not name a nested object.
            if (!InspectIdentity.IsIdentity(identity)) { identity.Clear(); }
            int more = Math.Max(0, fields - identity.Count);
            string text = more.ToString("N0", CultureInfo.InvariantCulture) + (more == 1 ? " field" : " fields");
            return identity.Count == 0
                ? "[muted]" + text + "[/]"
                : Text.Markup.Escape(title) + (more > 0 ? "  [muted]+" + text + "[/]" : string.Empty);
        }

        private static object? IdValue(IReadOnlyList<BoundColumn> columns, int key, object?[] values) {
            int id = IdColumn(columns, key);
            return id >= 0 ? ValueShaper.Prepare(values[id]) : null;
        }

        // Nested records and collections of records expand under their label; collections of values stay one joined line.
        private static bool NeedsNesting(object prepared, ShapeOptions shape) {
            if (ValueShaper.IsScalar(prepared)) {
                return false;
            }
            if (!ValueShaper.IsStructural(prepared) && ValueShaper.TryGetItems(prepared, out System.Collections.IEnumerable? items)) {
                foreach (object? item in items!) {
                    return item != null && !PSShaping.IsValueLike(item, shape);
                }
                return false;
            }
            return true;
        }

        // A nested inspector without its own title line (the property name is the heading).
#pragma warning disable IL2026
        // With a name, text that looks like a secret is masked; a list's items are judged by that name.
        private static IWidget InspectorBody(object value, int depth, string? secretName) {
            InspectorOptions options = InspectorOptions(depth, 25, null, null);
            options.MaskSecrets = secretName != null;
            InspectNode node = ObjectInspector.Inspect(value, options, secretName);
            return new InspectorView(node) { ShowHeader = false };
        }
#pragma warning restore IL2026

        internal static object?[] Values(IReadOnlyList<BoundColumn> columns, PSObject item, ShapeOptions shape, ShapeBudget budget, out object? identity) {
            object?[] values = new object?[columns.Count];
            object? key = null;
            for (int c = 0; c < columns.Count; c++) {
                values[c] = c == 0 ? budget.Guard(columns[c], () => columns[0].GetValue(item, out key)) : Read(columns[c], item, budget);
            }
            identity = key;
            MaskSecretFields(columns, item, values, shape);
            return ShapeValues(columns, values, shape);
        }

        // Replaces the values of a data record that hold secrets with their masked cells, and says which ones.
        private static bool[] MaskSecretFields(IReadOnlyList<BoundColumn> columns, PSObject item, object?[] values, ShapeOptions shape) {
            bool[] masked = new bool[values.Length];
            if (!shape.MaskSecrets || !EverydayDataView.IsMaskedRecord(item)) { return masked; }
            for (int c = 0; c < values.Length; c++) {
                if (EverydayDataView.MaskedCell(columns[c].Name, values[c]) is TableCell cell) {
                    values[c] = cell;
                    masked[c] = true;
                }
            }
            return masked;
        }

        // Values already evaluated by native Format-* expressions enter the same shaping pass without reading again.
        internal static object?[] ShapeValues(IReadOnlyList<BoundColumn> columns, IReadOnlyList<object?> raw, ShapeOptions shape) {
            object?[] values = new object?[columns.Count];
            // Cell text (joined collections, titles) gets an allowance per row, so a large table is never cut short; slow
            // getters are guarded across the whole table.
            ShapeBudget row = ShapeBudget.For(shape);
            for (int c = 0; c < columns.Count; c++) {
                object? value = raw[c];
                object? prepared = value is FieldError || value is BudgetExceeded ? value : ValueShaper.Prepare(value, shape);
                values[c] = columns[c].Column.Presenter != null && PSShaping.IsPresentable(prepared) ? prepared : PSShaping.Cell(value, columns[c].Column, shape, row);
            }
            return values;
        }

        /// <summary>One column of one item, guarded: a column whose getter keeps stalling (a remote object) stops being read once the stalls use up the budget.</summary>
        internal static object? Read(BoundColumn column, PSObject item, ShapeBudget budget, BoundColumn? budgetColumn = null) => budget.Guard(budgetColumn ?? column, () => column.GetValue(item));


        /// <summary>Evaluates the registered title and returns the shared text, or null when consecutive titles differ.</summary>
        /// <param name="items">Objects in a candidate run.</param><param name="title">The view's title expression.</param>
        /// <returns>The common title, or null for differing titles.</returns>
        internal static string? SharedTitle(IReadOnlyList<PSObject> items, ScriptBlock title) {
            string? shared = null;
            foreach (PSObject item in items) {
                string text = string.Join(" ", title.InvokeWithContext(null, new List<PSVariable> { new PSVariable("_", item) }));
                if (shared == null) {
                    shared = text;
                } else if (!string.Equals(shared, text, StringComparison.Ordinal)) {
                    return null;
                }
            }
            return shared;
        }

        // -Total sums numeric columns that have no explicit aggregate (the key column labels the row).
        private static void MarkNumericTotals(IReadOnlyList<BoundColumn> columns, List<object?[]> rows) {
            for (int c = 0; c < columns.Count; c++) {
                TableColumn column = columns[c].Column;
                if (column.IsKey || column.Aggregate != ColumnAggregate.None || column.Presenter is IdentifierPresenter) {
                    continue;
                }
                bool numeric = false;
                bool other = false;
                foreach (object?[] row in rows) {
                    object? value = row[c];
                    if (PresenterValues.IsEmpty(value)) {
                        continue;
                    }
                    if (PresenterValues.TryGetNumber(value, out _) && !(value is string)) {
                        numeric = true;
                    } else {
                        other = true;
                        break;
                    }
                }
                if (numeric && !other) {
                    column.Aggregate = ColumnAggregate.Sum;
                }
            }
        }

        private sealed class ReferenceComparer : IEqualityComparer<PSObject> {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            public bool Equals(PSObject? x, PSObject? y) => ReferenceEquals(x, y);

            public int GetHashCode(PSObject obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }
    }
}
