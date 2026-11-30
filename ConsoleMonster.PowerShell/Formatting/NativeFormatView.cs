using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Management.Automation;
using System.Text;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;
using ConsoleMonster.PowerShell.Binding;
using ConsoleMonster.Presenters;
using ConsoleMonster.Values;

namespace ConsoleMonster.PowerShell {
    /// <summary>
    /// Adapts already evaluated PowerShell format records to existing widgets. Expressions and native view selection
    /// run exactly once, in PowerShell's formatter. Unknown shapes retain the native Out-Default route.
    /// </summary>
    internal static class NativeFormatView {
        internal static bool TryBuild(IReadOnlyList<PSObject> records, out IWidget? result, NativeFormatCapture? capture = null) {
            List<IWidget> widgets = new List<IWidget>();
            object? shape = null;
            Table? table = null;
            string? title = null;
            bool sectionGroups = capture?.Presentation?.GroupHeadersAsRows == true;
            bool autoSize = false;
            bool pendingGroup = false;
            int rowIndex = 0;
            ShapeOptions shapeOptions = PSShaping.Options();
            List<object?[]> shapedRows = new List<object?[]>();
            if (capture != null && capture.Columns.Count > 0) {
                foreach (object?[] raw in capture.Rows) { shapedRows.Add(PSFormatting.ShapeValues(capture.Columns, raw, shapeOptions)); }
                PSFormatting.ChoosePresenters(new List<BoundColumn>(capture.Columns), shapedRows, true, PSFormatting.SharedSource(capture.Sources));
            }
            void Flush() {
                if (table != null && table.Rows.Count > 0) { widgets.Add(table); }
                table = null;
            }
            result = null;
            foreach (PSObject record in records) {
                string type = record.BaseObject.GetType().Name;
                switch (type) {
                    case "FormatStartData":
                        Flush();
                        shape = Get(record, "shapeInfo");
                        autoSize = Get(record, "autosizeInfo") != null;
                        string shapeType = Raw(shape)?.GetType().Name ?? string.Empty;
                        if (shapeType != "TableHeaderInfo" && shapeType != "ListViewHeaderInfo") { return false; }
                        // Page decorations and custom controls are deliberately left to the native renderer.
                        if (Get(record, "pageHeaderEntry") != null || Get(record, "pageFooterEntry") != null) { return false; }
                        title = null;
                        break;
                    case "GroupStartData":
                        if (!sectionGroups) { Flush(); }
                        title = TextOf(Get(record, "groupingEntry")).Trim();
                        pendingGroup = true;
                        break;
                    case "GroupEndData":
                        if (!sectionGroups) { Flush(); }
                        break;
                    case "FormatEndData":
                        Flush();
                        break;
                    case "FormatEntryData":
                        object? entry = Get(record, "formatEntryInfo");
                        string entryType = Raw(entry)?.GetType().Name ?? string.Empty;
                        if (Bool(record, "outOfBand")) {
                            string text = TextOf(entry);
                            if (!string.IsNullOrWhiteSpace(text)) {
                                Flush();
                                widgets.Add(new TextBlock(text) { IsMarkup = false });
                            }
                        } else if (entryType == "TableRowEntry" && Get(shape, "tableColumnInfoList") != null) {
                            if (sectionGroups && capture != null && rowIndex < capture.Sources.Count) {
                                string? tableTitle = capture.Presentation!.Title == null ? null :
                                    PSFormatting.SharedTitle(new[] { capture.Sources[rowIndex] }, capture.Presentation.Title);
                                if (table != null && table.Title != Markup.Escape(tableTitle ?? string.Empty)) { Flush(); }
                                if (table == null) {
                                    table = TableFor(shape, tableTitle, Bool(entry, "multiLine"), autoSize);
                                    table.GroupHeadersAsRows = true;
                                    pendingGroup = true;
                                }
                                if (pendingGroup) { table.Group(Markup.Escape(title ?? string.Empty)); pendingGroup = false; }
                            } else { table ??= TableFor(shape, title, Bool(entry, "multiLine"), autoSize); }
                            // A valid native wildcard can match no properties. Preserve its native empty shape.
                            if (table.Columns.Count == 0) { return false; }
                            if (capture != null && capture.Columns.Count > 0 && rowIndex < capture.Rows.Count) {
                                object?[] values = shapedRows[rowIndex];
                                List<object> fields = new List<object>();
                                foreach (object field in Items(Get(entry, "formatPropertyFieldList"))) { fields.Add(field); }
                                if (values.Length != table.Columns.Count || fields.Count != values.Length) { return false; }
                                for (int c = 0; c < values.Length; c++) {
                                    if (capture.Formatted[c]) {
                                        capture.Columns[c].InferFormattedAlignment(capture.Rows[rowIndex][c]);
                                        values[c] = FormattedCell(capture.Rows[rowIndex][c], String(Get(fields[c], "propertyValue")), capture.Columns[c].Name);
                                    }
                                }
                                for (int c = 0; c < capture.Columns.Count; c++) {
                                    table.Columns[c].Presenter = capture.Columns[c].Column.Presenter;
                                    table.Columns[c].Alignment = capture.Columns[c].Column.Alignment;
                                }
                                table.Values(values);
                                rowIndex++;
                                break;
                            }
                            List<TableCell> cells = new List<TableCell>();
                            foreach (object field in Items(Get(entry, "formatPropertyFieldList"))) {
                                string value = String(Get(field, "propertyValue"));
                                cells.Add(FormattedCell(value, value, cells.Count < table.Columns.Count ? Markup.Strip(table.Columns[cells.Count].Header) : string.Empty));
                            }
                            if (cells.Count != table.Columns.Count) { return false; }
                            table.Row(cells.ToArray());
                        } else if (entryType == "ListViewEntry") {
                            RecordView view = new RecordView(Markup.Escape(title ?? string.Empty)) { HideEmpty = false };
                            object?[]? raw = capture != null && capture.Columns.Count > 0 && rowIndex < capture.Rows.Count ? capture.Rows[rowIndex++] : null;
                            object?[]? shaped = raw == null ? null : shapedRows[rowIndex - 1];
                            int index = 0;
                            foreach (object field in Items(Get(entry, "listViewFieldList"))) {
                                string label = String(Get(field, "label"));
                                if (label.Length == 0) { label = String(Get(field, "propertyName")); }
                                string native = String(Get(Get(field, "formatPropertyField"), "propertyValue"));
                                if (shaped != null && index < shaped.Length) {
                                    object? value = capture!.Formatted[index] ? FormattedCell(raw![index], native, capture.Columns[index].Name) : shaped[index];
                                    view.Field(label, value as TableCell ?? TableCell.FromValue(value), capture.Columns[index].Column.Presenter ?? CellPresenters.ForStatus(capture.Columns[index].Name, raw![index]));
                                } else { view.Field(label, FormattedCell(native, native, label)); }
                                index++;
                            }
                            widgets.Add(view);
                        } else { return false; }
                        break;
                    default:
                        return false;
                }
            }
            Flush();
            result = PSFormatting.Combine(widgets);
            return true;
        }

        private static TableCell FormattedCell(object? value, string text, string name) => CellPresenters.ForStatus(name, value) != null && StatusEnumPresenter.TryRead(Convert.ToString(value, CultureInfo.CurrentCulture), out StatusKind status)
            ? TableCell.ForStatus(status, text) : new TableCell(Markup.Escape(text));

        private static Table TableFor(object? shape, string? title, bool wrap, bool autoSize) {
            Table table = new Table { Title = Markup.Escape(title ?? string.Empty), ShowHeader = !Bool(shape, "hideHeader"), RecordViewRows = 0, CardsBelow = 0, WrapLines = wrap ? 0 : 1 };
            foreach (object column in Items(Get(shape, "tableColumnInfoList"))) {
                string label = String(Get(column, "label"));
                if (label.Length == 0) { label = String(Get(column, "propertyName")); }
                int alignment = Number(Get(column, "alignment"));
                // AutoSize lets the renderer fit the measured values even when the header declares a width.
                int width = autoSize ? 0 : Number(Get(column, "width"));
                table.Column(new TableColumn(Markup.Escape(label)) {
                    Alignment = alignment == (int)Alignment.Center ? HorizontalAlignment.Center : alignment == (int)Alignment.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                    Width = width > 0 ? width : (int?)null,
                    Overflow = wrap ? ColumnOverflow.Wrap : ColumnOverflow.Truncate
                });
            }
            return table;
        }

        private static object? Raw(object? value) => value is PSObject ps ? ps.BaseObject : value;
        private static object? Get(object? value, string name) => value == null ? null : PSObject.AsPSObject(value).Properties[name]?.Value;
        private static string String(object? value) => Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty;
        private static int Number(object? value) => value == null ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
        private static bool Bool(object? value, string name) => Get(value, name) is bool yes && yes;
        private static IEnumerable Items(object? value) => Raw(value) as IEnumerable ?? Array.Empty<object>();
        private static string TextOf(object? value) {
            if (value == null) { return string.Empty; }
            object? text = Get(value, "text") ?? Get(value, "propertyValue");
            if (text != null) { return String(text); }
            StringBuilder result = new StringBuilder();
            foreach (object child in Items(Get(value, "formatValueList"))) { result.Append(TextOf(child)); }
            return result.ToString();
        }
    }
}
