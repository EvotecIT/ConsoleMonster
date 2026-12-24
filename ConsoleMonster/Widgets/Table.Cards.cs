using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    public partial class Table {
        // A single row reads better as a sheet of labelled values than as a one-line table.
        private RecordView BuildRecordView(PresenterContext presenter) {
            if (_groups.Count > 0) {
                // A grouped row keeps its group heading (the key column may be hidden because the heading names it).
                RecordView grouped = BuildCards(presenter, false);
                if (!string.IsNullOrEmpty(Caption)) {
                    grouped.Summary = Markup.Strip(Caption!);
                }
                NoteOmitted(grouped, presenter);
                return grouped;
            }
            PresenterContext[] contexts = ColumnContexts(presenter);
            RecordView view = new RecordView(Title) { Presentation = Presentation };
            int key = KeyColumn;
            bool sections = _rows.Count > 1 || string.IsNullOrEmpty(Title);
            for (int index = 0; index < _rows.Count; index++) {
                TableCell[] row = _rows[index];
                if (sections) {
                    view.Section(Markup.Escape(RowTitle(index, key, contexts)), RowTone(row, contexts));
                }
                // Without a row heading, the table title does not represent the key's value.
                // Keep that field so titled single-record tables do not lose their identity or first metric.
                AddFields(view, row, sections ? key : -1, contexts);
            }
            if (!string.IsNullOrEmpty(Caption)) {
                view.Summary = Markup.Strip(Caption!);
            }
            NoteOmitted(view, presenter);
            return view;
        }

        // A record or card shows every column; fields the caller left out before that are still named.
        private void NoteOmitted(RecordView view, PresenterContext presenter) {
            view.OmittedNote = OmittedNote(presenter.Render);
        }

        // Null when nothing was left out, or the caller does not want to be told.
        internal string? OmittedNote(RenderContext context) {
            if (OmittedColumns.Count == 0 || !ShowHiddenColumns) { return null; }
            Localization.WidgetLabels labels = context.Labels;
            return Localization.WidgetLabels.Format(OmittedColumns.Count == 1 ? labels.OneHiddenColumn : labels.ManyHiddenColumns,
                OmittedColumns.Count.ToString(CultureInfo.InvariantCulture), string.Join(", ", OmittedColumns));
        }

        // Narrow widths: every row becomes a card titled by the key column, with all other columns as labelled fields,
        // so nothing is hidden; groups become sections and totals a final card. Without a summary it is the record view of
        // a grouped table's few rows.
        private RecordView BuildCards(PresenterContext presenter, bool summary = true) {
            PresenterContext[] contexts = ColumnContexts(presenter);
            RecordView view = new RecordView(Title) { Presentation = Presentation, HideEmpty = false };
            int key = KeyColumn;
            int shown = DisplayedRowCount;
            int all = TotalRowCount ?? _rows.Count;
            CultureInfo culture = presenter.Culture;
            if (summary) {
                view.Summary = shown < all
                    ? Localization.WidgetLabels.Format(presenter.Render.Labels.Showing, shown.ToString("N0", culture), all.ToString("N0", culture))
                    : ShowCardCount ? Localization.WidgetLabels.Format(all == 1 ? presenter.Render.Labels.OneRecord : presenter.Render.Labels.ManyRecords, all.ToString("N0", culture)) : null;
            }
            int group = int.MinValue;
            int level = 0;
            Dictionary<int, int> visible = VisibleGroupRows(shown);
            for (int r = 0; r < shown; r++) {
                if (_rowGroups[r] != group) {
                    group = _rowGroups[r];
                    if (group >= 0) {
                        // The same count as the table's group headings: "5", or "2 of 3" when -Top cut the group.
                        int count = GroupRowCount(group);
                        int seen = visible.TryGetValue(group, out int v) ? v : 0;
                        string note = seen < count
                            ? Localization.WidgetLabels.Format(presenter.Render.Labels.GroupOf, seen.ToString("N0", culture), count.ToString("N0", culture))
                            : count.ToString("N0", culture);
                        view.Section(_groups[group], null, note);
                        level = 1;
                    }
                }
                view.Heading(Markup.Escape(RowTitle(r, key, contexts)), level, RowTone(_rows[r], contexts));
                AddFields(view, _rows[r], key, contexts);
            }
            TableLayoutRow? total = BuildTotalRow(presenter);
            if (total?.Cells != null) {
                view.Heading(Markup.Escape(TotalLabel ?? presenter.Render.Labels.Total), 0);
                for (int c = 0; c < _columns.Count; c++) {
                    if ((c == key && total.Cells[c].Widget == null) || total.Cells[c].IsEmpty) {
                        continue;
                    }
                    view.Field(Markup.Strip(_columns[c].Header), total.Cells[c].Widget is Layout.IWidget widget
                        ? TableCell.FromValue(widget) : new TableCell(Markup.Escape(total.Cells[c].Lines[0].PlainText)));
                }
            }
            if (summary && !string.IsNullOrEmpty(Caption)) {
                string caption = Markup.Strip(Caption!);
                view.Summary = string.IsNullOrEmpty(view.Summary) ? caption : view.Summary + " · " + caption;
            }
            if (summary) { NoteOmitted(view, presenter); }
            return view;
        }

        private void AddFields(RecordView view, TableCell[] row, int key, PresenterContext[] contexts) {
            bool visible = false;
            for (int c = 0; c < _columns.Count; c++) {
                if (c == key && !ShowKeyField && WidgetCellLayout.GetWidget(row[c].Value) == null) {
                    continue;
                }
                TableColumn column = _columns[c];
                view.AddTableField(Markup.Strip(column.Header), row[c], column, WrapLines);
                visible |= !CellRendering.Content(row[c], column.Presenter, (IReadOnlyList<RoleRule>)column.RoleRules, contexts[c]).IsEmpty;
            }
            // RecordView hides headings with no visible fields. Retain the identity of sparse rows and cards.
            if (!visible && key >= 0 && !ShowKeyField) {
                view.AddTableField(Markup.Strip(_columns[key].Header), row[key], _columns[key], WrapLines);
            }
        }

        private string RowTitle(int index, int key, PresenterContext[] contexts) =>
            RowTitles != null && index < RowTitles.Count && !string.IsNullOrEmpty(RowTitles[index]) ? RowTitles[index]! : KeyText(_rows[index], key, contexts);

        private string KeyText(TableCell[] row, int key, PresenterContext[] contexts) {
            if (WidgetCellLayout.GetWidget(row[key].Value) != null) return Markup.Strip(_columns[key].Header);
            CellContent content = CellRendering.Content(row[key], _columns[key].Presenter, null, contexts[key]);
            return content.Lines.Count > 0 ? content.Lines[0].PlainText : string.Empty;
        }

        // The row's tone (from a status cell or a status presenter) colours its card title.
        private ThemeToken? RowTone(TableCell[] row, PresenterContext[] contexts) {
            if (row.Length > 0 && row[0].RowRole is TableRowRole role && (role.Tone != Tone.None || role.Muted)) return role.Tone.ToToken() ?? ThemeToken.Muted;
            for (int c = 0; c < _columns.Count; c++) {
                if (row[c].Status.HasValue) {
                    return row[c].Status!.Value.ToToken();
                }
                if (row[c].HasValue && (_columns[c].Presenter is StatusPresenter || row[c].Value is StatusKind)) {
                    PresentedValue presented = CellPresenters.Present(row[c].Value, _columns[c].Presenter, null, contexts[c]);
                    if (presented.Role.HasValue) {
                        return presented.Role;
                    }
                }
            }
            return null;
        }
    }
}
