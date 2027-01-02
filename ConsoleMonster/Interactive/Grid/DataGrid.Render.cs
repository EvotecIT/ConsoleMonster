using System;
using System.Collections.Generic;
using System.Threading;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Input;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Interactive {
    public sealed partial class DataGrid {
        private Rect _bodyBounds;
        private Table? _page;
        private List<int> _pageColumns = new List<int>();
        private int _findDirty;
        private int _orderDirty;
        // The selection before late values moved it, until the input thread publishes the new one.
        private IReadOnlyList<object?>? _unpublished;
        // The source row before late values moved the cursor; rows can hold equal items, so it is kept apart.
        private int? _unsharedRow;
        private bool _unshared;
        private List<int> _rowLines = new List<int>();
        private List<int> _rowEnds = new List<int>();
        private int _positionLine = -1;
        private bool _hidesColumns;
        internal bool ShowPosition { get; set; }
        internal bool StatusPresenters { get; set; }

        private int? RowCore => CurrentRowCore == null ? (int?)null : _visible[_cursor];

        // Whether late values moved the cursor to another source row since the last call, and the row it was on. While no
        // row is left the move stays pending, so linked controls follow once one arrives.
        internal bool TakeMovedRow(out int? before) {
            int? was = null;
            bool moved = Read(() => {
                if (!_unshared || RowCore == null) { return false; }
                was = _unsharedRow;
                _unshared = false;
                return was != RowCore;
            });
            before = was;
            return moved;
        }

        internal override bool CommitLayoutValue() {
            IReadOnlyList<object?>? after = null;
            IReadOnlyList<object?>? before = Read(() => {
                IReadOnlyList<object?>? pending = _unpublished;
                _unpublished = null;
                if (pending != null) { after = SelectionCore(); }
                return pending;
            });
            if (before == null || ValuesEqual(before, after)) { return false; }
            Notify(before, after);
            return true;
        }

        /// <inheritdoc />
        protected override void RenderContent(Region region, RenderContext context) {
            // Values that arrived since the last frame take their place in the order; a drag in progress keeps its rows.
            if (_dragAnchor < 0 && Interlocked.Exchange(ref _orderDirty, 0) != 0 && (_sortColumn >= 0 || _filter.Length > 0)) {
                IReadOnlyList<object?> before = SelectionCore();
                int? row = RowCore;
                Rebuild();
                if (!_unshared && row != RowCore) { _unsharedRow = row; _unshared = true; }
                if (_unpublished == null && !ValuesEqual(before, SelectionCore())) { _unpublished = before; }
            }
            int findRows = _find.Open && Focused && region.Height > 0 ? 1 : 0;
            Region body = region.Sub(0, 0, region.Width, region.Height - findRows);
            bool resized = _bodyBounds.Width != body.Width || _bodyBounds.Height != body.Height;
            int oldTop = _top;
            RenderRows(body, context);
            if (findRows == 0) { return; }
            bool contentChanged = Interlocked.Exchange(ref _findDirty, 0) != 0 || resized || oldTop != _top;
            _find.Refresh(_visible.Count, _cursor, FindMatcher(context), contentChanged);
            _find.Draw(region.Sub(0, body.Height, region.Width, 1), context);
        }

        private bool HandleFind(InputEvent input, RenderContext context) =>
            _find.Handle(input, _visible.Count, _cursor, FindMatcher(context), index => _cursor = index, QuickSearch);

        private Func<int, string, bool> FindMatcher(RenderContext context) {
            List<(int Source, PresenterContext Presentation)>? shown = null;
            return (index, query) => {
                shown ??= FindColumns(context);
                GridRow row = _rows[_visible[index]];
                foreach ((int column, PresenterContext presentation) in shown) {
                    TableColumn definition = _grid.Columns[column];
                    // Inspect the current display value without starting deferred cell work for offscreen rows.
                    var cell = TableCell.FromValue(Value(row, column));
                    CellContent content = CellRendering.Content(cell, PresenterFor(column), (IReadOnlyList<RoleRule>)definition.RoleRules, presentation);
                    foreach (StyledLine line in content.Lines) {
                        if (FindBar.Contains(line.PlainText, query)) { return true; }
                    }
                }
                return false;
            };
        }

        private List<(int Source, PresenterContext Presentation)> FindColumns(RenderContext context) {
            var result = new List<(int, PresenterContext)>();
            PresenterContext fallback = _grid.Presentation.CreateContext(context);
            PresenterContext[]? contexts = _page?.WindowColumnContexts(context);
            int gutter = contexts?.Length - _pageColumns.Count ?? 0;
            foreach (int column in ShownColumns()) {
                int index = _pageColumns.IndexOf(column);
                result.Add((column, index >= 0 && contexts != null ? contexts[index + gutter] : fallback));
            }
            return result;
        }

        private ICellPresenter? PresenterFor(int column) {
            TableColumn definition = _grid.Columns[column];
            return definition.Presenter ?? (StatusPresenters && _rows.Count > 0
                ? CellPresenters.ForStatus(definition.Key ?? Markup.Strip(definition.Header), Value(_rows[0], column)) : null);
        }

        internal void RenderRows(Region region, RenderContext context) {
            _bodyBounds = region.Bounds;
            if (region.Height <= 0 || region.Width <= 0) { return; }
            // Only the layout tells whether columns are hidden, so a change of that lays the rows out once more.
            CellBuffer buffer = LayOutRows(region, context, out int head, out bool footer, out string? hidden);
            if (hidden != null != _hidesColumns) {
                _hidesColumns = hidden != null;
                buffer = LayOutRows(region, context, out head, out footer, out hidden);
                if (hidden != null && !_hidesColumns) {
                    // The row that the free line brought in needs a narrower table, so the line stays free.
                    _hidesColumns = true;
                    buffer = LayOutRows(region, context, out head, out footer, out hidden);
                }
            }
            _positionLine = -1;
            region.Buffer.Blit(buffer, 0, 0, Math.Min(region.Width, buffer.Width), Math.Min(region.Height, buffer.Height), region.Bounds.X, region.Bounds.Y);
            if (_visible.Count == 0) {
                region.Write(0, Math.Min(region.Height - 1, head), PromptLabels.For(context.Profile.Language, context.Profile.Glyphs).NoMatches, context.Style(ThemeToken.Muted));
                return;
            }
            int focused = _cursor - _top;
            if (Focused && focused >= 0 && focused < _rowLines.Count && _rowLines[focused] < region.Height) {
                Style focus = context.Style(ThemeToken.Focus);
                int y = _rowLines[focused];
                for (int x = 0; x < region.Width; x++) {
                    Cell cell = region.Get(x, y);
                    region.SetStyle(x, y, context.HasColor ? cell.Style.WithBackgroundColor(focus.BackgroundColor).With(TextDecoration.Bold) : cell.Style.With(TextDecoration.Reverse));
                }
            }
            string? position = footer ? _quickSearch.Length > 0 ? "Search: " + _quickSearch
                : (_top + 1).ToString(Culture) + (context.Glyphs.Tier == Capabilities.GlyphTier.Ascii ? "-" : "–")
                + Math.Min(_top + _rowLines.Count, _visible.Count).ToString(Culture) + " of " + _visible.Count.ToString(Culture) : null;
            string? note = position == null ? hidden : position + (hidden == null ? string.Empty : context.Own(" · ") + hidden);
            if (note != null) {
                _positionLine = region.Height - 1;
                string text = TextWrapper.Truncate(note, region.Width, context.Ellipsis);
                region.Write(Math.Max(0, region.Width - DisplayWidth.Measure(text)), region.Height - 1, text, context.Style(ThemeToken.Muted));
            }
        }

        // Lays out the rows of the current page above the line that the position and the hidden columns share.
        private CellBuffer LayOutRows(Region region, RenderContext context, out int head, out bool footer, out string? hidden) {
            int count = Math.Max(1, region.Height - (_hidesColumns ? 3 : 2));
            footer = ShowPosition && _visible.Count > count || _quickSearch.Length > 0;
            if (footer && !_hidesColumns) { count = Math.Max(1, count - 1); }
            _pageRows = Math.Max(1, count - 1);
            if (_cursor < _top) { _top = _cursor; }
            else if (_cursor >= _top + count) { _top = _cursor - count + 1; }
            _top = Math.Max(0, Math.Min(_top, Math.Max(0, _visible.Count - count)));

            // The table negotiates columns over at most 128 sample rows plus this page. Pending sample
            // cells stay placeholders: only visible cells start work. No full-list presentation or layout.
            int sample = _visible.Count <= 128 ? 0 : Math.Min(128, _visible.Count);
            _pageColumns = ShownColumns();
            Table table = BuildPage(context, sample, count, columns: _pageColumns);
            _page = table;
            int start = sample == 0 ? _top : sample;
            CellBuffer buffer = table.RenderWindow(region.Width, start, count, context, out head, out _rowLines, out hidden);
            _rowEnds = new List<int>(_rowLines.Count);
            for (int i = 0; i < _rowLines.Count; i++) { _rowEnds.Add(i + 1 < _rowLines.Count ? _rowLines[i + 1] : buffer.Height); }
            return buffer;
        }

        internal Table Snapshot(RenderContext context) {
            Table table = BuildPage(context, 0, _visible.Count, snapshot: true);
            table.Title = Markup.Escape(_grid.Title);
            return table;
        }

        private Table BuildPage(RenderContext context, int sample, int count, bool snapshot = false, List<int>? columns = null) {
            var table = new Table { Border = TableBorder.Minimal, CardsBelow = 0, RecordViewRows = 0, Presentation = _grid.Presentation, StableWidths = false };
            bool focusGutter = !snapshot;
            if (focusGutter) { table.Column(new TableColumn(" ") { IsKey = true, Width = 1, Priority = int.MaxValue, HeaderSeparator = false }); }
            bool marks = !snapshot && _grid.OutputMode == GridSelection.Multiple;
            if (marks) { table.Column(new TableColumn(StatusPresenters ? context.Glyphs.Get(Glyph.Check) : " ") { IsKey = true, Width = 1, Alignment = HorizontalAlignment.Left, HeaderSeparator = false }); }
            List<int> shown = columns ?? ShownColumns();
            foreach (int c in shown) {
                TableColumn source = _grid.Columns[c];
                var column = new TableColumn(source.Header) {
                    Key = source.Key, Alignment = source.Alignment,
                    Presenter = PresenterFor(c),
                    Priority = source.Priority, IsKey = source.IsKey, Flexible = source.Flexible, Weight = source.Weight,
                    MinWidth = source.MinWidth, MaxWidth = source.MaxWidth, Width = source.Width,
                    Overflow = snapshot ? source.Overflow : ColumnOverflow.Truncate, MaxLines = snapshot ? source.MaxLines : 1
                };
                foreach (RoleRule rule in source.RoleRules) { column.RoleRules.Add(rule); }
                table.Column(column);
            }
            string check = Markup.Escape(context.Glyphs.Get(Glyph.Check));
            void Add(int visibleIndex, bool resolve) {
                GridRow row = _rows[_visible[visibleIndex]];
                var cells = new List<TableCell>();
                if (focusGutter) { cells.Add(new TableCell(Focused && visibleIndex == _cursor ? InteractiveGlyphs.For(context).Pointer : string.Empty)); }
                if (marks) { cells.Add(new TableCell(_marked.Contains(row.Id) ? "[accent bold]" + check + "[/]" : string.Empty)); }
                foreach (int c in shown) {
                    object? value = c < row.Values.Count ? row.Values[c] : System.Reflection.Missing.Value;
                    if (value is DataGridCell lazy) {
                        if (resolve) { _cells.Add(lazy); value = lazy.Resolve(_lifetime.Token, _cellChanged); }
                        else { value = lazy.Peek(); }
                    }
                    cells.Add(TableCell.FromValue(value));
                }
                table.Row(cells.ToArray());
            }
            if (sample == 0) {
                for (int i = 0; i < _visible.Count; i++) { Add(i, !snapshot && i >= _top && i < _top + count); }
            } else {
                for (int i = 0; i < sample; i++) { Add(i, false); }
                for (int i = _top; i < Math.Min(_visible.Count, _top + count); i++) { Add(i, true); }
            }
            return table;
        }

        /// <inheritdoc />
        protected override bool HandlePointerCore(InputEvent input, RenderContext context) {
            if (input.MouseAction == MouseAction.Up) { _dragAnchor = -1; }
            if (input.Column < _bodyBounds.X || input.Column >= _bodyBounds.Right || input.Row < _bodyBounds.Y || input.Row >= _bodyBounds.Bottom) { return false; }
            if (input.MouseAction == MouseAction.Wheel) { _cursor = Clamp(_cursor - Math.Sign(input.WheelDelta) * 3); return true; }
            int relative = input.Row - _bodyBounds.Y;
            if (input.MouseAction == MouseAction.Down && input.MouseButton == 1 && HeaderColumnAt(input.Column - _bodyBounds.X, relative) is int column) {
                // A click on a column header sorts by it, and a second click reverses the order (F3 and F4 on the keyboard).
                if (_sortColumn == column) { _descending = !_descending; } else { _sortColumn = column; _descending = false; }
                Rebuild();
                _pressOnRow = false;
                return true;
            }
            int hit = _rowLines.FindLastIndex(y => y <= relative);
            if (hit < 0 || hit + _top >= _visible.Count || relative >= _rowEnds[hit] || relative == _positionLine) { return false; }
            if (input.MouseAction == MouseAction.Down && input.MouseButton == 1) {
                _cursor = hit + _top; _dragAnchor = _cursor; _pressOnRow = true;
                if ((input.Modifiers & KeyModifiers.Control) != 0 && _grid.OutputMode == GridSelection.Multiple) {
                    object id = _rows[_visible[_cursor]].Id;
                    if (!_marked.Remove(id)) { _marked.Add(id); }
                    _markedSelection = null;
                }
                return true;
            }
            if (input.MouseAction == MouseAction.Move && _dragAnchor >= 0 && (input.HeldButtons & 1) != 0) {
                _cursor = hit + _top;
                if (_grid.OutputMode == GridSelection.Multiple) {
                    for (int i = Math.Min(_dragAnchor, _cursor); i <= Math.Max(_dragAnchor, _cursor); i++) { _marked.Add(_rows[_visible[i]].Id); }
                    _markedSelection = null;
                }
                return true;
            }
            return false;
        }

        // The grid column whose header holds the cell, or null.
        private int? HeaderColumnAt(int x, int y) {
            if (_page == null || !_page.WindowHeader(out int top, out int height, out int[] columns, out int[] starts, out int[] widths)) { return null; }
            if (y < top || y >= top + height) { return null; }
            // The page starts with the focus gutter, then the mark column for multiple selection.
            int leading = 1 + (_grid.OutputMode == GridSelection.Multiple ? 1 : 0);
            List<int> shown = ShownColumns();
            for (int v = 0; v < columns.Length; v++) {
                int source = columns[v] - leading;
                if (x >= starts[v] && x < starts[v] + widths[v] && source >= 0 && source < shown.Count) { return shown[source]; }
            }
            return null;
        }

        internal override void CancelPointer() => _dragAnchor = -1;
        // Only a double click on a row opens it; one on a header sorts twice instead.
        internal override bool OpensOnDoubleClick => _pressOnRow;
        private bool _pressOnRow;
        internal bool Pointer(InputEvent input, RenderContext context) => HandleInput(input, context);
    }
}
