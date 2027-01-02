using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    public partial class Table {
        // An export without a chosen width gives a column this much before the page grows for columns that do not fit.
        private const int ExportColumnWidth = 40;

        // Null when nothing was left out, or the caller does not want to be told.
        internal string? OmittedNote(RenderContext context) => ColumnsNote(OmittedColumns, context);

        private string? ColumnsNote(IReadOnlyList<string> names, RenderContext context) {
            if (names.Count == 0 || !ShowHiddenColumns) { return null; }
            Localization.WidgetLabels labels = context.Labels;
            return Localization.WidgetLabels.Format(names.Count == 1 ? labels.OneHiddenColumn : labels.ManyHiddenColumns,
                names.Count.ToString(CultureInfo.InvariantCulture), string.Join(", ", names));
        }

        // Names the columns that look like numbers but hold text, such as those of a CSV file, so a missing total is explained.
        internal string? TextTotalsNote(RenderContext context) {
            if (!(ShowTotals || ShowSubtotals) || _footer != null) { return null; }
            List<string> names = new List<string>();
            for (int c = 0; c < _columns.Count; c++) {
                ColumnAggregate aggregate = _columns[c].Aggregate;
                bool chosen = aggregate != ColumnAggregate.None && aggregate != ColumnAggregate.Count;
                if ((chosen || (AutoTotals && aggregate == ColumnAggregate.None && CanSum(c))) && HasTextNumbers(c, chosen)) {
                    names.Add(Markup.Strip(_columns[c].Header));
                }
            }
            return names.Count == 0 ? null : Localization.WidgetLabels.Format(context.Labels.TextNotInTotals, string.Join(", ", names));
        }

        private bool HasTextNumbers(int c, bool chosen) {
            bool found = false;
            foreach (TableCell[] row in _rows) {
                object? value = row[c].HasValue ? row[c].Value : PlainText(row[c]);
                if (NothingToAdd(value)) { continue; }
                if (value is string text) {
                    if (chosen ? PresenterValues.TryGetNumber(text, out _) : !LooksNumeric(text.Trim())) {
                        if (chosen) { continue; }
                        return false;
                    }
                    found = true;
                } else if (!chosen && !PresenterValues.TryGetNumber(value, out _)) {
                    return false;
                }
            }
            return found;
        }

        // The text of a cell written as markup. A status and ConsoleMonster's own marks are not data.
        private static string? PlainText(TableCell cell) => cell.Status != null || cell.PlaceholderMarkup != null ? null : Markup.Strip(cell.Markup);

        // A property that some of the rows do not have, as Length of a folder, says nothing about the column.
        private static bool NothingToAdd(object? value) => PresenterValues.IsEmpty(value) || value is System.Reflection.Missing;

        private bool CanSum(int c) {
            TableColumn column = _columns[c];
            return c != KeyColumn && !column.IsKey && !(column.Presenter is IdentifierPresenter) && !IdentifierPresenter.LooksLikeIdentifier(column.Id);
        }

        private void AddNotes(TableLayout layout, int maxWidth, RenderContext context) {
            int width = Math.Max(1, maxWidth - (IsBoxed ? 1 : 0));
            StyledLine Line(string text) => StyledLine.From(text, context.Style(ThemeToken.Muted));
            List<StyledLine> lines = new List<StyledLine>();
            if (TextTotalsNote(context) is string totals) { lines.AddRange(TextWrapper.Wrap(Line(totals), width)); }
            string? hidden = ColumnsNote(layout.Hidden, context);
            string? showing = ShowingText(context);
            if (Border == TableBorder.Rule && (hidden != null || showing != null)) {
                ViewHint hint = new ViewHint {
                    MoreRows = Math.Max(0, (TotalRowCount ?? _rows.Count) - DisplayedRowCount),
                    FieldLimit = ShowHiddenColumns && OmittedColumns.Count > 0,
                    AllNames = context.Profile.Destination == OutputDestination.Saved
                };
                if (ShowHiddenColumns) { foreach (string column in layout.Hidden) { hint.Columns.Add(column); } }
                lines.AddRange(hint.Lines(maxWidth, context));
            } else {
                if (hidden != null) {
                    layout.HiddenNote = hidden;
                    // On a screen the window can be made wider; a file has to say what is missing.
                    if (context.Profile.Destination == OutputDestination.Screen) { lines.Add(TextWrapper.Truncate(Line(hidden), width, context.Ellipsis)); }
                    else { lines.AddRange(TextWrapper.Wrap(Line(hidden), width)); }
                }
                if (showing != null) { lines.Add(TextWrapper.Truncate(Line(showing), width, context.Ellipsis)); }
            }
            layout.Notes.AddRange(lines);
            foreach (StyledLine line in lines) { layout.NotesWidth = Math.Max(layout.NotesWidth, line.Width + (IsBoxed ? 1 : 0)); }
            if (Border == TableBorder.Rule) {
                foreach (StyledLine line in lines) { layout.TotalWidth = Math.Max(layout.TotalWidth, line.Width); }
            }
        }

        // How many more cells would have shown every column, for an export that may choose its own width.
        private static void AskForWidth(int[] desired, int[] minimum, int overhead, int maxWidth, RenderContext context) {
            if (context.MissingWidth == null) { return; }
            int wanted = overhead;
            for (int c = 0; c < desired.Length; c++) { wanted += Math.Max(minimum[c], Math.Min(desired[c], ExportColumnWidth)); }
            context.MissingWidth.Value = Math.Max(context.MissingWidth.Value, wanted - maxWidth);
        }
    }
}
