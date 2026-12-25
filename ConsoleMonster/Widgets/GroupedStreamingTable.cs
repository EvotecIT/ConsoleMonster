using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Rendering;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    /// <summary>
    /// Streams contiguous groups with fixed sampled column widths and one aggregate summary at each group boundary.
    /// Keeps at most 200 sampled rows and the current aggregate, rather than buffering a group or the whole input.
    /// A repeated group key after another group starts a new group. Early disposal does not declare a group complete.
    /// </summary>
    /// <typeparam name="T">The input record.</typeparam>
    /// <typeparam name="TState">The caller-owned aggregate state; use bounded state to retain bounded memory.</typeparam>
    public sealed class GroupedStreamingTable<T, TState> {
        private readonly List<TableColumn> _columns;
        private readonly Func<T, string> _group;
        private readonly Func<T, TableCell[]> _row;
        private readonly Func<string, TState> _seed;
        private readonly Func<TState, T, TState> _aggregate;
        private readonly Func<string, TState, long, IWidget?> _summary;

        /// <summary>Creates a streaming table. The summary is invoked exactly once per fully read contiguous group.</summary>
        /// <param name="columns">Data columns, copied without modifying the caller's definitions.</param>
        /// <param name="group">The plain text group key, compared ordinally.</param>
        /// <param name="row">Projects one record to cells in column order.</param>
        /// <param name="seed">Creates an aggregate when a group opens.</param>
        /// <param name="aggregate">Updates the aggregate for one record.</param>
        /// <param name="summary">Creates the closed group's summary using key, aggregate and row count; null omits it.</param>
        public GroupedStreamingTable(IEnumerable<TableColumn> columns, Func<T, string> group, Func<T, TableCell[]> row,
            Func<string, TState> seed, Func<TState, T, TState> aggregate, Func<string, TState, long, IWidget?> summary) {
            if (columns == null) throw new ArgumentNullException(nameof(columns));
            _columns = new List<TableColumn>();
            foreach (TableColumn column in columns) _columns.Add(RoleTable.CopyColumn(column ?? throw new ArgumentException("Columns cannot be null.", nameof(columns))));
            if (_columns.Count == 0) throw new ArgumentException("At least one column is required.", nameof(columns));
            _group = group ?? throw new ArgumentNullException(nameof(group));
            _row = row ?? throw new ArgumentNullException(nameof(row));
            _seed = seed ?? throw new ArgumentNullException(nameof(seed));
            _aggregate = aggregate ?? throw new ArgumentNullException(nameof(aggregate));
            _summary = summary ?? throw new ArgumentNullException(nameof(summary));
        }

        /// <summary>Rows sampled once for stable widths, from 1 to 200 (default 200). Does not grow with group size.</summary>
        public int SampleRows {
            get => _sampleRows;
            set {
                if (value < 1 || value > 200) throw new ArgumentOutOfRangeException(nameof(value));
                _sampleRows = value;
            }
        }
        private int _sampleRows = 200;

        /// <summary>Culture, clock and time zone used by cell presenters.</summary>
        public Presenters.PresentationOptions Presentation { get; set; } = new Presenters.PresentationOptions();

        /// <summary>Table border style for this stream (ordinary streams retain no border).</summary>
        public TableBorder Border { get; set; } = TableBorder.None;

        /// <summary>Whether each group repeats the column header; false prints one header before the first group.</summary>
        public bool RepeatHeaderPerGroup { get; set; } = true;

        /// <summary>
        /// Lazily renders group headings, data rows and closure summaries. Disposing the result disposes the input.
        /// The first block reads at most <see cref="SampleRows"/> records; subsequent records stream one at a time.
        /// Columns hidden by the sampled layout are named once. Widths stay fixed for this enumeration.
        /// </summary>
        /// <param name="source">The ordered record stream; it is enumerated once.</param>
        /// <param name="width">Output width in cells.</param>
        /// <param name="context">The existing render capabilities, theme and glyphs.</param>
        /// <returns>Append-only rendered blocks in input order.</returns>
        public IEnumerable<CellBuffer> RenderChunks(IEnumerable<T> source, int width, RenderContext context) {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (width < 1) throw new ArgumentOutOfRangeException(nameof(width));
            if (context == null) throw new ArgumentNullException(nameof(context));
            return Rendering.FrameComposer.RenderStream(Read(source, width, context), context);
        }

        private IEnumerable<CellBuffer> Read(IEnumerable<T> source, int width, RenderContext context) {
            using (IEnumerator<T> input = source.GetEnumerator()) {
                Feed feed = new Feed(this, Sample(input), width, context);
                if (feed.IsEmpty) yield break;
                foreach (CellBuffer block in feed.Open()) yield return block;
                while (input.MoveNext()) {
                    foreach (CellBuffer block in feed.Add(input.Current)) yield return block;
                }
                foreach (CellBuffer block in feed.Close()) yield return block;
            }
        }

        // Read lazily: the feed projects each record before the source moves on and may reuse the same instance.
        private IEnumerable<T> Sample(IEnumerator<T> input) {
            for (int i = 0; i < SampleRows && input.MoveNext(); i++) yield return input.Current;
        }

        /// <summary>
        /// The same stream for a caller whose records arrive on their own schedule: the sample fixes the widths, then each
        /// record is added as it comes. Enumerate every returned sequence completely, in call order.
        /// </summary>
        internal sealed class Feed {
            private readonly GroupedStreamingTable<T, TState> _owner;
            private readonly int _width;
            private readonly RenderContext _context;
            private readonly List<Entry> _sample = new List<Entry>();
            private readonly List<TableColumn> _frozen = new List<TableColumn>();
            private readonly TableLayout _layout;
            private readonly bool _cards;
            private readonly int[] _selected;
            private string? _active;
            private bool _hasGroup;
            private TState _state = default!;
            private long _count;
            private TableCell[]? _previousCells;

            internal Feed(GroupedStreamingTable<T, TState> owner, IEnumerable<T> sample, int width, RenderContext context) {
                _owner = owner;
                _width = width;
                _context = context;
                Table measuring = owner.NewTable(owner._columns, true);
                foreach (T item in sample) {
                    Entry entry = owner.Project(item);
                    _sample.Add(entry);
                    measuring.Row(entry.Cells);
                }
                _layout = measuring.StreamingLayout(width, context);
                _cards = _layout.Mode == TableMode.Cards;
                _selected = _layout.Visible;
                if (_cards) {
                    _selected = new int[owner._columns.Count];
                    for (int c = 0; c < _selected.Length; c++) _selected[c] = c;
                } else if (_layout.Below.Count > 0) {
                    int[] complete = new int[_selected.Length + _layout.Below.Count];
                    Array.Copy(_selected, complete, _selected.Length);
                    _layout.Below.CopyTo(complete, _selected.Length);
                    _selected = complete;
                }
                foreach (int c in _selected) {
                    TableColumn copy = RoleTable.CopyColumn(owner._columns[c]);
                    int v = _frozen.Count;
                    if (!_cards && v < _layout.Visible.Length) {
                        copy.Width = _layout.Widths[v];
                        copy.MinWidth = null;
                        copy.MaxWidth = null;
                        copy.Alignment = _layout.Alignments[v];
                    } else if (!_cards) {
                        copy.Placement = ColumnPlacement.Below;
                        copy.BelowWidth = int.MaxValue;
                    }
                    _frozen.Add(copy);
                }
            }

            /// <summary>Whether the sample had no records; there is nothing to open then.</summary>
            internal bool IsEmpty => _sample.Count == 0;

            /// <summary>The hidden-column note, the header and the sampled rows.</summary>
            internal IEnumerable<CellBuffer> Open() {
                if (_layout.HiddenMarker != null) yield return FrameComposer.RenderBlock(TextBlock.Plain(_layout.HiddenMarker.PlainText, ThemeToken.Muted), _width, _context);
                if (!_owner.RepeatHeaderPerGroup && !_cards) yield return FrameComposer.RenderBlock(_owner.NewTable(_frozen, true), _width, _context);
                foreach (Entry entry in _sample) {
                    foreach (CellBuffer block in Add(entry)) yield return block;
                }
                _sample.Clear();
            }

            /// <summary>One more record, after the previous group's summary when it starts a new group.</summary>
            internal IEnumerable<CellBuffer> Add(T item) => Add(_owner.Project(item));

            /// <summary>The last group's summary.</summary>
            internal IEnumerable<CellBuffer> Close() {
                if (_hasGroup) {
                    IWidget? summary = _owner._summary(_active!, _state, _count);
                    if (summary != null) yield return FrameComposer.RenderBlock(summary, _width, _context);
                }
            }

            private IEnumerable<CellBuffer> Add(Entry entry) {
                bool opening = !_hasGroup || !string.Equals(_active, entry.Group, StringComparison.Ordinal);
                if (opening) {
                    foreach (CellBuffer block in Close()) yield return block;
                    _active = entry.Group;
                    _state = _owner._seed(_active);
                    _count = 0;
                    _hasGroup = true;
                    _previousCells = null;
                    if (_active.Length > 0) yield return FrameComposer.RenderBlock(new TextBlock("[bold]" + Markup.Escape(_active) + "[/]") { IsMarkup = true, Role = _owner.Border == TableBorder.Rule ? ThemeToken.Strong : ThemeToken.Accent }, _width, _context);
                }
                _state = _owner._aggregate(_state, entry.Item);
                _count++;
                Table body = _owner.NewTable(_frozen, _owner.RepeatHeaderPerGroup && opening);
                body.AlwaysCards = _cards;
                TableCell[] cells = new TableCell[_selected.Length];
                for (int v = 0; v < cells.Length; v++) {
                    int c = _selected[v];
                    TableCell cell = entry.Cells[c];
                    TableCell? previous = _previousCells == null ? null : _previousCells[c];
                    bool repeats = previous != null && cell.HasValue == previous.HasValue && (cell.HasValue ? Equals(cell.Value, previous.Value) : cell.Markup == previous.Markup);
                    cells[v] = _owner._columns[c].DimRepeats && repeats ? cell.WithTone(Tone.Muted) : cell;
                }
                _previousCells = entry.Cells;
                body.Row(cells);
                yield return FrameComposer.RenderBlock(body, _width, _context);
            }
        }

        private Table NewTable(IEnumerable<TableColumn> columns, bool header) {
            Table table = new Table {
                Border = Border, RecordViewRows = 0, CardsBelow = 60, ShowHeader = header,
                HeaderSeparator = Border == TableBorder.Rule, StableWidths = false, Presentation = Presentation
            };
            foreach (TableColumn column in columns) table.Column(column);
            return table;
        }

        private Entry Project(T item) {
            string group = _group(item) ?? throw new InvalidOperationException("A group key cannot be null.");
            TableCell[] cells = _row(item) ?? throw new InvalidOperationException("A row cannot be null.");
            if (cells.Length != _columns.Count) throw new InvalidOperationException("A row must contain one cell per column.");
            TableCell[] copy = (TableCell[])cells.Clone();
            for (int c = 0; c < copy.Length; c++) copy[c] = copy[c] ?? new TableCell(string.Empty);
            return new Entry(item, group, copy);
        }

        private sealed class Entry {
            internal Entry(T item, string group, TableCell[] cells) { Item = item; Group = group; Cells = cells; }
            internal T Item { get; }
            internal string Group { get; }
            internal TableCell[] Cells { get; }
        }
    }
}
