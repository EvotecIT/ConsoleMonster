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
