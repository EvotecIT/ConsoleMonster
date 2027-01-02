using System;
using System.Collections.Generic;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Widgets {
    public sealed partial class CellMap {
        private readonly List<string> _columnLabels = new List<string>();
        private readonly Dictionary<string, int> _rowIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _columnIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        private int _gridColumns;

        /// <summary>
        /// The columns of a grid filled with <see cref="Cell(string, string, StatusKind)"/>, in the order they first appeared
        /// (for example the targets of a category × target map); empty for a plain map.
        /// </summary>
        public IReadOnlyList<string> ColumnLabels => _columnLabels;

        /// <summary>
        /// Whether a grid built with <see cref="Cell(string, string, StatusKind)"/> shows its <see cref="ColumnLabels"/> in a
        /// header row (default false). When the names fit, each column is as wide as its name and the cell sits under it;
        /// when they do not, the columns are numbered and a key line below the map names them ("1 DC01 · 2 DC02"). When
        /// even numbered columns do not fit, the map shows the columns that do and the key ends with "+N more". A suffix all
        /// the names share (<c>.corp.example</c>) and a shared prefix are left out first, so the column shows what tells the
        /// names apart.
        /// </summary>
        public bool ShowColumnLabels { get; set; }

        /// <summary>
        /// Sets the cell at a named row and column, adding the row (to <see cref="RowLabels"/>) and the column (to
        /// <see cref="ColumnLabels"/>) the first time each appears: one row per category with a cell per target, coloured by
        /// outcome. A cell no row and column pair has set yet shows <see cref="StatusKind.None"/>. The grid lays out the
        /// map's cells and sets <see cref="Columns"/>, so do not mix it with <see cref="Add"/> on the same map.
        /// </summary>
        /// <param name="row">The row name (a category).</param>
        /// <param name="column">The column name (a target).</param>
        /// <param name="state">The cell's state.</param>
        /// <returns>This instance.</returns>
        public CellMap Cell(string row, string column, StatusKind state) {
            if (row == null) { throw new ArgumentNullException(nameof(row)); }
            if (column == null) { throw new ArgumentNullException(nameof(column)); }
            int before = _gridColumns;
            bool grew = false;
            if (!_rowIndex.TryGetValue(row, out int y)) {
                y = _rowIndex.Count;
                _rowIndex[row] = y;
                if (y < RowLabels.Count) { RowLabels[y] = row; } else { RowLabels.Add(row); }
                grew = true;
            }
            if (!_columnIndex.TryGetValue(column, out int x)) {
                x = _columnLabels.Count;
                _columnIndex[column] = x;
                _columnLabels.Add(column);
                grew = true;
            }
            if (grew) {
                Relayout(before);
            }
            _cells[y * _columnLabels.Count + x] = state;
            return this;
        }

        /// <summary>The suffix the column names share and the header leaves out (<c>.corp.example</c>), or an empty string.</summary>
        internal string ColumnLabelSuffix {
            get {
                if (!ShowColumnLabels) { return string.Empty; }
                Text.LabelAffixes.Shorten(_columnLabels, out string suffix);
                return suffix;
            }
        }

        // The fewest rows that still show the header, one row of cells, the "+N more rows" line when rows are left out, and
        // the key; a host that cannot give the map this many rows should leave it out rather than show only its header.
        internal int MinimumHeight(int width, Canvas.RenderContext context) {
            int rows = Math.Max(1, CellRows(Math.Max(1, width - LabelWidth())));
            return HeaderRows(width, context.Labels) + 1 + (rows > 1 ? 1 : 0) + (ShowLegend && _cells.Count > 0 ? LegendRows(context, width).Count : 0);
        }

        // The column header for a width: named columns when the names fit, numbered ones with a key line otherwise, and
        // only the numbered columns that fit, with "+N more" closing the key, when even those do not.
        private ColumnHeader Header(int width, Localization.WidgetLabels? labels = null) {
            if (!ShowColumnLabels || _columnLabels.Count == 0) {
                return new ColumnHeader(1 + Gap, 0, null, null);
            }
            int available = Math.Max(1, width - LabelWidth());
            IReadOnlyList<string> names = Text.LabelAffixes.Shorten(_columnLabels, out _);
            int named = 1;
            foreach (string label in names) {
                named = Math.Max(named, Text.DisplayWidth.Measure(label));
            }
            // Whole names when every column fits at the widest name's width; names cut at 12 cells when only that fits;
            // numbered columns with a key otherwise.
            foreach (int cells in named > 12 ? new[] { named, 12 } : new[] { named }) {
                if (_columnLabels.Count * (cells + 1) - 1 <= available) {
                    return new ColumnHeader(cells + 1, (cells - 1) / 2, names, null);
                }
            }
            List<string> numbers = new List<string>();
            List<string> key = new List<string>();
            int digits = _columnLabels.Count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
            int step = Math.Max(1 + Gap, digits + 1);
            // A number is `digits` wide and the next one starts a step later, so n columns need (n - 1) * step + digits.
            int shown = Math.Max(1, Math.Min(_columnLabels.Count, (available - digits) / step + 1));
            for (int i = 0; i < shown; i++) {
                string number = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                numbers.Add(number.PadLeft(digits));
                key.Add(number + " " + names[i]);
            }
            if (shown < _columnLabels.Count) {
                string more = (labels ?? Localization.WidgetLabels.Current).MoreCount;
                key.Add(Localization.WidgetLabels.Format(more, (_columnLabels.Count - shown).ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }
            return new ColumnHeader(step, digits - 1, numbers, key);
        }

        // The rows the header and the key lines add.
        private int HeaderRows(int width, Localization.WidgetLabels labels) {
            ColumnHeader header = Header(width, labels);
            return (header.Labels != null ? 1 : 0) + (header.Key != null ? KeyLineCount(header.Key, width) : 0);
        }

        // The key wraps between whole entries ("1 DC01 · 2 DC02"), so every column keeps its name.
        private static List<string> KeyText(IReadOnlyList<string> key, int width, string separator = " · ") {
            List<string> lines = new List<string>();
            string line = string.Empty;
            foreach (string entry in key) {
                string next = line.Length == 0 ? entry : line + separator + entry;
                if (line.Length > 0 && Text.DisplayWidth.Measure(next) > width) {
                    lines.Add(line);
                    next = entry;
                }
                line = next;
            }
            if (line.Length > 0) {
                lines.Add(line);
            }
            return lines;
        }

        private static int KeyLineCount(IReadOnlyList<string> key, int width) => KeyText(key, Math.Max(1, width)).Count;

        private static List<Text.StyledLine> KeyLines(IReadOnlyList<string> key, int width, Canvas.RenderContext context) =>
            KeyText(key, Math.Max(1, width), context.Own(" · ")).ConvertAll(line => Text.TextWrapper.Truncate(Text.StyledLine.From(line, context.Style(ThemeToken.Muted)), width, context.Ellipsis));

        private readonly struct ColumnHeader {
            internal ColumnHeader(int step, int offset, IReadOnlyList<string>? labels, IReadOnlyList<string>? key) {
                Step = step; Offset = offset; Labels = labels; Key = key;
            }
            // The cells from one column to the next, and the cell's place inside its column.
            internal int Step { get; }
            internal int Offset { get; }
            // The columns drawn: every one, unless numbered columns had to stop at the width.
            internal int Shown => Labels?.Count ?? int.MaxValue;
            internal IReadOnlyList<string>? Labels { get; }
            internal IReadOnlyList<string>? Key { get; }
        }

        // Moves the cells to a grid with the current column count; new positions are None.
        private void Relayout(int previousColumns) {
            int columns = _columnLabels.Count;
            int rows = _rowIndex.Count;
            List<StatusKind> cells = new List<StatusKind>(rows * columns);
            for (int i = 0; i < rows * columns; i++) {
                cells.Add(StatusKind.None);
            }
            if (previousColumns > 0) {
                for (int i = 0; i < _cells.Count; i++) {
                    int y = i / previousColumns;
                    int x = i % previousColumns;
                    if (y < rows && x < columns) {
                        cells[y * columns + x] = _cells[i];
                    }
                }
            }
            _cells.Clear();
            _cells.AddRange(cells);
            Columns = columns;
            _gridColumns = columns;
        }
    }
}
