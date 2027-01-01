using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    public partial class Table {
        private static readonly ICellPresenter CountPresenter = new NumberPresenter();

        private int DisplayedRowCount => MaxRows > 0 ? Math.Min(MaxRows, _rows.Count) : _rows.Count;

        // Per column: the largest number (data bars scale to it) and the decimals its numbers share (the most any value
        // needs, at most two), so a column of 7 / 11.7 / 344.4 reads 7,0 / 11,7 / 344,4 with the separators in line.
        // Rows measured by an earlier render are only compared with the cells they had then: a cell never changes, but a
        // caller can put another one into an array of Rows.
        private double?[] _maxima = Array.Empty<double?>();
        private int?[] _decimals = Array.Empty<int?>();
        private readonly List<TableCell?> _measuredCells = new List<TableCell?>();
        private int _measuredRows;

        private double?[] ColumnMaxima(out int?[] columnDecimals) {
            // The same table can be drawn by two threads, such as a live view and an export.
            lock (_rows) { return MeasureColumns(out columnDecimals); }
        }

        private double?[] MeasureColumns(out int?[] columnDecimals) {
            if (_maxima.Length != _columns.Count || !MeasuredCellsAreCurrent()) {
                _maxima = new double?[_columns.Count];
                _decimals = new int?[_columns.Count];
                _measuredCells.Clear();
                _measuredRows = 0;
            }
            double?[] maxima = _maxima;
            int?[] decimals = columnDecimals = _decimals;
            for (; _measuredRows < _rows.Count; _measuredRows++) {
                TableCell[] row = _rows[_measuredRows];
                for (int c = 0; c < _columns.Count; c++) {
                    _measuredCells.Add(c < row.Length ? row[c] : null);
                    if (c < row.Length && row[c].HasValue && PresenterValues.TryGetNumber(row[c].Value, out double number)) {
                        maxima[c] = maxima[c].HasValue ? Math.Max(maxima[c]!.Value, number) : number;
                        if (!(row[c].Value is TimeSpan)) {
                            int needed = PresenterContext.DecimalsNeeded(row[c].Value);
                            decimals[c] = decimals[c].HasValue ? Math.Max(decimals[c]!.Value, needed) : needed;
                        }
                    }
                }
            }
            return maxima;
        }

        private bool MeasuredCellsAreCurrent() {
            int columns = _columns.Count;
            for (int r = 0, at = 0; r < _measuredRows; r++) {
                TableCell[] row = _rows[r];
                for (int c = 0; c < columns; c++, at++) {
                    if (!ReferenceEquals(_measuredCells[at], c < row.Length ? row[c] : null)) { return false; }
                }
            }
            return true;
        }

        private PresenterContext[] ColumnContexts(PresenterContext presenter) {
            double?[] maxima = ColumnMaxima(out int?[] decimals);
            PresenterContext[] contexts = new PresenterContext[_columns.Count];
            for (int c = 0; c < _columns.Count; c++) {
                contexts[c] = presenter.WithColumn(maxima[c], decimals[c]);
            }
            return contexts;
        }

        private CellContent[] Present(TableCell[] cells, PresenterContext[] contexts) {
            CellContent[] contents = new CellContent[_columns.Count];
            for (int c = 0; c < _columns.Count; c++) {
                TableColumn column = _columns[c];
                TableCell cell = cells[c];
                if (cell.HasValue && cell.Value == null && column.UnknownText != null) {
                    cell = new TableCell("[muted]" + Markup.Escape(column.UnknownText) + "[/]");
                }
                contents[c] = CellRendering.Content(cell, column.Presenter, (IReadOnlyList<RoleRule>)column.RoleRules, contexts[c]);
            }
            return contents;
        }

        // Use the source row so repeated values keep the same styling across chunk and window boundaries.
        private CellContent[] PresentDataRow(int source, PresenterContext[] contexts) {
            CellContent[] cells = Present(_rows[source], contexts);
            if (source == 0 || _rowGroups[source] != _rowGroups[source - 1]) return cells;
            for (int c = 0; c < _columns.Count; c++) {
                if (!_columns[c].DimRepeats) continue;
                TableCell previous = _rows[source - 1][c];
                TableCell current = _rows[source][c];
                if (current.HasValue != previous.HasValue || !(current.HasValue ? Equals(current.Value, previous.Value) : current.Markup == previous.Markup)) continue;
                Color muted = contexts[c].Render.Style(ThemeToken.Muted).Color;
                for (int line = 0; line < cells[c].Lines.Count; line++) {
                    List<TextSpan> spans = new List<TextSpan>();
                    foreach (TextSpan span in cells[c].Lines[line]) spans.Add(new TextSpan(span.Text, span.Style.WithColor(muted)));
                    cells[c].Lines[line] = new StyledLine(spans);
                }
            }
            return cells;
        }

        private List<TableLayoutRow> BuildRows(PresenterContext presenter, StreamStats? stats = null) {
            PresenterContext[] contexts = ColumnContexts(presenter);
            List<TableLayoutRow> rows = new List<TableLayoutRow>();
            int shown = DisplayedRowCount;
            int group = int.MinValue;
            List<int> groupRows = new List<int>();
            Dictionary<int, int> visible = VisibleGroupRows(shown);
            for (int r = 0; r < shown; r++) {
                if (_rowGroups[r] != group) {
                    AddSubtotal(rows, groupRows, contexts);
                    group = _rowGroups[r];
                    groupRows.Clear();
                    if (group >= 0) {
                        TableLayoutRow heading = GroupRow(group, presenter, visible.TryGetValue(group, out int count) ? count : 0);
                        if (rows.Count > 0) heading.Height += Math.Max(0, GroupGap);
                        rows.Add(heading);
                    }
                }
                groupRows.Add(r);
                CellContent[] cells = PresentDataRow(r, contexts);
                if (stats != null) {
                    stats.Add(cells);
                    rows.Add(new TableLayoutRow(TableRowKind.Data) { Source = r });
                } else {
                    rows.Add(new TableLayoutRow(TableRowKind.Data) { Cells = cells, Source = r });
                }
            }
            AddRestOfGroup(groupRows, shown, group);
            AddSubtotal(rows, groupRows, contexts);
            return rows;
        }

        // "Showing 5 of 1,214 · 2 of 612 groups", or null when every record shows.
        private string? ShowingText(RenderContext context) {
            int shown = DisplayedRowCount;
            int all = TotalRowCount ?? _rows.Count;
            if (shown >= all) { return null; }
            CultureInfo culture = Presentation.Culture ?? context.Culture;
            string text = Localization.WidgetLabels.Format(context.Labels.Showing, shown.ToString("N0", culture), all.ToString("N0", culture));
            int groups = GroupsWithRows(_rowGroups.Count);
            if (groups > 0) {
                int visibleGroups = GroupsWithRows(shown);
                string separator = context.Glyphs.Tier == Capabilities.GlyphTier.Ascii ? " - " : " · ";
                text += separator + (visibleGroups < groups
                    ? Localization.WidgetLabels.Format(context.Labels.GroupsShowing, visibleGroups.ToString("N0", culture), groups.ToString("N0", culture))
                    : Localization.WidgetLabels.Format(groups == 1 ? context.Labels.OneGroup : context.Labels.ManyGroups, groups.ToString("N0", culture)));
            }
            return text;
        }

        // How many groups have at least one of the first rowCount rows.
        private int GroupsWithRows(int rowCount) {
            HashSet<int> groups = new HashSet<int>();
            for (int r = 0; r < rowCount && r < _rowGroups.Count; r++) {
                if (_rowGroups[r] >= 0) {
                    groups.Add(_rowGroups[r]);
                }
            }
            return groups.Count;
        }

        // Rows shown per group (the first DisplayedRowCount rows, after -Top).
        private Dictionary<int, int> VisibleGroupRows(int shown) {
            Dictionary<int, int> visible = new Dictionary<int, int>();
            for (int r = 0; r < shown && r < _rowGroups.Count; r++) {
                visible[_rowGroups[r]] = visible.TryGetValue(_rowGroups[r], out int count) ? count + 1 : 1;
            }
            return visible;
        }

        // A group heading: the key in bold and its row count, "1Password · 5", or "1Password · 2 of 3" when -Top cut it.
        internal StyledLine GroupLabel(int group, PresenterContext presenter, int shown) {
            int total = _groupSizes[group];
            List<TextSpan> spans = new List<TextSpan>();
            foreach (TextSpan span in presenter.Render.Markup(_groups[group]).Lines[0].WithBaseStyle(presenter.Render.Style(Border == TableBorder.Rule ? ThemeToken.Strong : GroupHeadersAsRows ? ThemeToken.Accent : ThemeToken.Header).With(TextDecoration.Bold))) {
                spans.Add(span);
            }
            if (!ShowGroupCounts) { return new StyledLine(spans); }
            string separator = presenter.Render.Glyphs.Tier == Capabilities.GlyphTier.Ascii ? " - " : " · ";
            string count = shown < total
                ? Localization.WidgetLabels.Format(presenter.Render.Labels.GroupOf, shown.ToString("N0", presenter.Culture), total.ToString("N0", presenter.Culture))
                : total.ToString("N0", presenter.Culture);
            spans.Add(new TextSpan(separator + count, presenter.Render.Style(ThemeToken.Muted)));
            return new StyledLine(spans);
        }

        private TableLayoutRow GroupRow(int group, PresenterContext presenter, int shown) =>
            new TableLayoutRow(TableRowKind.Group) { Spanning = GroupLabel(group, presenter, shown) };

        // The subtotal covers the whole group, as the total covers the whole table, also when MaxRows ends inside it.
        private void AddRestOfGroup(List<int> groupRows, int shown, int group) {
            for (int r = shown; ShowSubtotals && r < _rows.Count && _rowGroups[r] == group; r++) { groupRows.Add(r); }
        }

        private void AddSubtotal(List<TableLayoutRow> rows, List<int> groupRows, PresenterContext[] contexts) {
            if (!ShowSubtotals || groupRows.Count == 0 || _groups.Count == 0 || !HasAggregates) {
                return;
            }
            rows.Add(new TableLayoutRow(TableRowKind.Subtotal) { Cells = SummaryCells(groupRows, contexts[0].Render.Labels.Subtotal, contexts, contexts[0].Render.Style(ThemeToken.Muted), false) });
        }

        private TableLayoutRow? BuildTotalRow(PresenterContext presenter) {
            PresenterContext[] contexts = ColumnContexts(presenter);
            if (_footer != null) {
                return new TableLayoutRow(TableRowKind.Total) { Cells = Present(_footer, contexts) };
            }
            if (!ShowTotals || !HasAggregates || _rows.Count == 0) {
                return null;
            }
            List<int> all = new List<int>();
            for (int r = 0; r < _rows.Count; r++) {
                all.Add(r);
            }
            return new TableLayoutRow(TableRowKind.Total) { Cells = SummaryCells(all, TotalLabel ?? presenter.Render.Labels.Total, contexts, presenter.Render.Style(ThemeToken.Text), true) };
        }

        private bool HasAggregates {
            get {
                foreach (TableColumn column in _columns) {
                    if (EffectiveAggregate(column) != ColumnAggregate.None) {
                        return true;
                    }
                }
                return false;
            }
        }

        private CellContent[] SummaryCells(List<int> rows, string label, PresenterContext[] contexts, Style tone, bool bold) {
            CellContent[] cells = new CellContent[_columns.Count];
            int labelColumn = SummaryLabelColumn;
            for (int c = 0; c < _columns.Count; c++) {
                TableColumn column = _columns[c];
                CellContent content;
                if (c == labelColumn) {
                    content = new CellContent(new List<StyledLine> { StyledLine.From(label, tone) }, null);
                } else if (EffectiveAggregate(column) == ColumnAggregate.None) {
                    content = new CellContent(new List<StyledLine> { StyledLine.Empty }, null);
                } else {
                    object? value = AggregateOf(column, c, rows);
                    ICellPresenter? presenter = EffectiveAggregate(column) == ColumnAggregate.Count ? CountPresenter : column.Presenter;
                    // An average of whole numbers keeps its own decimals (71.5 %), never fewer than the column's.
                    PresenterContext context = contexts[c].ColumnDecimals.HasValue
                        ? contexts[c].WithColumn(contexts[c].ColumnMaximum, Math.Max(contexts[c].ColumnDecimals!.Value, PresenterContext.DecimalsNeeded(value)))
                        : contexts[c];
                    PresentedValue presented = CellPresenters.Present(value, presenter, (IReadOnlyList<RoleRule>)column.RoleRules, context);
                    // Totals show the number only; a data bar of a sum would not share the rows' scale.
                    PresentedValue plain = new PresentedValue(presented.Line, presented.Alignment) { Number = presented.Number, Role = presented.Role };
                    content = new CellContent(new List<StyledLine> { Restyle(plain.Line, tone, bold) }, plain);
                }
                cells[c] = content;
            }
            return cells;
        }

        // Where a summary row has its label: the key column, or the first one without an aggregate when the key has its own.
        private int SummaryLabelColumn => EffectiveAggregate(_columns[KeyColumn]) == ColumnAggregate.None ? KeyColumn : FirstPlainColumn();

        private int FirstPlainColumn() {
            for (int c = 0; c < _columns.Count; c++) {
                if (EffectiveAggregate(_columns[c]) == ColumnAggregate.None) {
                    return c;
                }
            }
            return -1;
        }

        private static StyledLine Restyle(StyledLine line, Style tone, bool bold) {
            List<TextSpan> spans = new List<TextSpan>();
            foreach (TextSpan span in line) {
                Style style = bold ? span.Style.With(TextDecoration.Bold) : span.Style.WithColor(tone.Color);
                spans.Add(new TextSpan(span.Text, style));
            }
            return new StyledLine(spans);
        }

        private static decimal? TryAdd(decimal sum, decimal value, List<double> lost) {
            try {
                decimal next = sum + value;
                // Past 28 digits the smaller number loses its end, which still counts beside fractions.
                decimal low = Math.Abs(sum) >= Math.Abs(value) ? value - (next - sum) : sum - (next - value);
                if (low != 0) { lost.Add((double)low); }
                return next;
            } catch (OverflowException) {
                return null;
            }
        }

        // Adds doubles without losing a digit on the way: the parts never overlap, so together they are the exact sum
        // (Shewchuk), whatever the order and size of the numbers.
        private static double Sum(IEnumerable<double> values, double factor) {
            List<double> parts = new List<double>();
            foreach (double value in values) {
                double next = value * factor;
                int kept = 0;
                for (int i = 0; i < parts.Count; i++) {
                    double part = parts[i];
                    double high = next + part;
                    double low = Math.Abs(next) >= Math.Abs(part) ? part - (high - next) : next - (high - part);
                    if (low != 0) { parts[kept++] = low; }
                    next = high;
                }
                parts.RemoveRange(kept, parts.Count - kept);
                parts.Add(next);
            }
            double sum = 0;
            foreach (double part in parts) { sum += part; }
            return sum;
        }

        // A decimal as doubles that keep every digit of its whole part; a single double holds about 16 of up to 29 digits.
        private static double[] Parts(decimal number) {
            const decimal half = 281474976710656; // 2^48
            decimal whole = decimal.Truncate(number);
            decimal high = decimal.Truncate(whole / half);
            return new[] { (double)high * (double)half, (double)(whole - high * half), (double)(number - whole) };
        }

        private static object WholeOrExact(decimal exact) =>
            decimal.Truncate(exact) == exact && Math.Abs(exact) <= long.MaxValue ? (object)(long)exact : exact;

        private object? AggregateOf(TableColumn column, int c, List<int> rows) {
            int count = 0;
            int numbers = 0;
            bool allSpans = true;
            // Integers and decimals add up exactly. Fractions held as a double join them at the end, and a sum past decimal
            // is added as doubles.
            decimal? exactSum = 0;
            decimal exactMin = decimal.MaxValue;
            decimal exactMax = decimal.MinValue;
            List<double> doubles = new List<double>();
            List<double> fractions = new List<double>();
            List<double> lost = new List<double>();
            double magnitude = 0;
            // How far the fractions can be from the numbers that were meant: a double holds 0.1 only nearly.
            double noise = 0;
            double min = double.MaxValue;
            double max = double.MinValue;
            foreach (int r in rows) {
                TableCell cell = _rows[r][c];
                object? value = cell.HasValue ? cell.Value : Markup.Strip(cell.Markup);
                if (PresenterValues.IsEmpty(value)) {
                    continue;
                }
                count++;
                if (!PresenterValues.TryGetNumber(value, out double number)) {
                    continue;
                }
                allSpans &= value is TimeSpan;
                numbers++;
                doubles.Add(number);
                magnitude += Math.Abs(number);
                min = Math.Min(min, number);
                max = Math.Max(max, number);
                if (PresenterValues.TryGetExact(value, out decimal exact)) {
                    exactMin = Math.Min(exactMin, exact);
                    exactMax = Math.Max(exactMax, exact);
                    if (exactSum.HasValue) { exactSum = TryAdd(exactSum.Value, exact, lost); }
                } else {
                    fractions.Add(number);
                    noise += Math.Abs(number) * 1.2e-16;
                }
            }
            ColumnAggregate aggregate = EffectiveAggregate(column);
            if (aggregate == ColumnAggregate.Count) {
                return count;
            }
            if (numbers == 0) {
                return null;
            }
            if (exactSum.HasValue && fractions.Count == 0) {
                decimal exact;
                switch (aggregate) {
                    case ColumnAggregate.Average:
                        exact = exactSum.Value / numbers;
                        // A decimal stops at 28 places, so a very small average loses digits or becomes zero there.
                        if (Math.Abs(exact) < (decimal)PresenterValues.SmallestExact && exact * numbers != exactSum.Value) { return (double)exactSum.Value / numbers; }
                        break;
                    case ColumnAggregate.Min:
                        exact = exactMin;
                        break;
                    case ColumnAggregate.Max:
                        exact = exactMax;
                        break;
                    default:
                        exact = exactSum.Value;
                        break;
                }
                return WholeOrExact(exact);
            }
            if (exactSum.HasValue) {
                doubles = fractions;
                doubles.AddRange(Parts(exactSum.Value));
                doubles.AddRange(lost);
            }
            double result;
            // Values near the largest double are added at a smaller scale; a power of two loses no digits.
            double factor = double.IsInfinity(magnitude) ? Math.Pow(2, -Math.Ceiling(Math.Log(numbers, 2)) - 1) : 1;
            switch (aggregate) {
                case ColumnAggregate.Average:
                    result = Sum(doubles, factor) / numbers / factor;
                    noise = noise / numbers + Math.Abs(result) * 2.3e-16;
                    break;
                case ColumnAggregate.Min:
                    if ((double)exactMin == min) { return WholeOrExact(exactMin); }
                    result = min;
                    noise = 0;
                    break;
                case ColumnAggregate.Max:
                    if ((double)exactMax == max) { return WholeOrExact(exactMax); }
                    result = max;
                    noise = 0;
                    break;
                default:
                    result = Sum(doubles, factor) / factor;
                    noise += Math.Abs(result) * 2.3e-16;
                    break;
            }
            noise = Math.Min(1e-9, noise);
            if (allSpans) {
                // A total beyond the TimeSpan range (a column holding TimeSpan.MaxValue) shows as unbounded, never throws.
                bool representable = !double.IsNaN(result) && Math.Abs(result) < TimeSpan.MaxValue.TotalSeconds;
                return representable ? TimeSpan.FromSeconds(result) : TimeSpan.MaxValue;
            }
            return Math.Abs(result - Math.Round(result)) <= noise && Math.Abs(result) < long.MaxValue ? (object)Convert.ToInt64(Math.Round(result), CultureInfo.InvariantCulture) : result;
        }
    }
}
