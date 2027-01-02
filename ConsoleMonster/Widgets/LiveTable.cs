using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    /// <summary>
    /// A table whose rows change while a live session runs: rows have stable keys and are added, updated, removed or
    /// cleared through a <see cref="LiveTableHandle"/> (thread-safe, through the update queue). The <see cref="Table"/>
    /// defines the columns, presenters and options; its column widths only grow (<see cref="Widgets.Table.StableWidths"/>),
    /// so rows never jitter while values change. Optionally only the most recent <see cref="MaxRows"/> rows are kept, and
    /// rows can be kept sorted by a column.
    /// Live operations (Key = row key): <c>add</c> and <c>update</c> (Payload = the values; both insert or replace),
    /// <c>group</c> (Text = the group heading of an existing row), <c>remove</c>, <c>clear</c>. A recording keeps the
    /// tab-separated text form of the values, the type of numbers, dates, durations and true/false values, and the status of a cell.
    /// </summary>
    public sealed partial class LiveTable : LiveWidget {
        // Row keys in the order they were added, which is also the order MaxRows drops them in.
        private readonly List<string> _order = new List<string>();
        private readonly Dictionary<string, object?[]> _rows = new Dictionary<string, object?[]>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _rowGroups = new Dictionary<string, string>(StringComparer.Ordinal);
        // How a row writes the heading of its group, in the culture of the run. Groups are told apart by the title alone.
        private readonly Dictionary<string, string> _rowHeadings = new Dictionary<string, string>(StringComparer.Ordinal);
        private int _maxRows;
        private int? _sortColumn;
        private bool _sortDescending;
        private bool _sortGroups;
        private bool _dirty = true;
        private string[] _keys = Array.Empty<string>();
        private string _filter = string.Empty;
        private string[] _visibleKeys = Array.Empty<string>();

        /// <summary>Creates a live table.</summary>
        /// <param name="table">The table that defines the columns and options (its own rows are replaced).</param>
        /// <param name="widgetId">The live name (default <c>table</c>).</param>
        public LiveTable(Table table, string widgetId = "table") : base(widgetId) {
            Table = table ?? throw new ArgumentNullException(nameof(table));
            // A live table keeps its grid shape: no record view for a single row, no cards in narrow windows.
            Table.StableWidths = true;
            Table.RecordViewRows = 0;
            Table.CardsBelow = 0;
        }

        /// <summary>The table that defines the columns, presenters and options.</summary>
        public Table Table { get; }

        /// <summary>Keeps only the most recently added rows (0, the default, keeps them all): a bounded "recent N" window.</summary>
        public int MaxRows {
            get => _maxRows;
            set { _maxRows = value; Trim(); }
        }

        /// <summary>The column index to keep rows sorted by, or null (default) for insertion order.</summary>
        public int? SortColumn {
            get => _sortColumn;
            set { _sortColumn = value; _dirty = true; }
        }

        /// <summary>Whether <see cref="SortColumn"/> sorts from the largest value down.</summary>
        public bool SortDescending {
            get => _sortDescending;
            set { _sortDescending = value; _dirty = true; }
        }

        /// <summary>Whether groups (see <see cref="SetGroup"/>) are sorted by title. False (default) keeps the order they first appear in.</summary>
        public bool SortGroups {
            get => _sortGroups;
            set { _sortGroups = value; _dirty = true; }
        }

        /// <summary>Only show rows whose cell values contain each literal word before formatting, ignoring case. Empty restores the full table.</summary>
        public string Filter {
            get => _filter;
            set { _filter = value ?? string.Empty; _dirty = true; }
        }

        /// <summary>Currently matching row keys, in display order. Hidden rows remain available for updates.</summary>
        public IReadOnlyList<string> VisibleKeys {
            get { Rebuild(); return Array.AsReadOnly(_visibleKeys); }
        }

        /// <summary>The row keys in display order.</summary>
        public IReadOnlyList<string> Keys {
            get {
                Rebuild();
                return Array.AsReadOnly(_keys);
            }
        }

        /// <summary>A handle that changes rows through a dispatcher (a live session).</summary>
        /// <param name="dispatcher">The dispatcher.</param>
        /// <returns>The handle.</returns>
        public LiveTableHandle Handle(ILiveDispatcher dispatcher) => new LiveTableHandle(dispatcher, WidgetId);

        /// <summary>Adds or replaces a row directly (not thread-safe; use a handle while a session runs).</summary>
        /// <param name="key">The row key.</param>
        /// <param name="values">The values, one per column.</param>
        public void Set(string key, params object?[] values) {
            if (key == null) {
                throw new ArgumentNullException(nameof(key));
            }
            if (!_rows.ContainsKey(key)) {
                _order.Add(key);
            }
            _rows[key] = values ?? new object?[0];
            Trim();
            _dirty = true;
        }

        /// <summary>
        /// Puts a row under a group heading directly (not thread-safe; use a handle while a session runs). The row stays in
        /// its group while its values change. Once any row has a group, rows without one are shown under "(none)".
        /// </summary>
        /// <param name="key">The row key. An unknown key changes nothing.</param>
        /// <param name="title">The heading as plain text, or null to take the row out of its group.</param>
        public void SetGroup(string key, string? title) => SetGroupAs(key, title, null);

        internal void SetGroupAs(string key, string? title, string? heading) {
            if (key == null) { throw new ArgumentNullException(nameof(key)); }
            if (!_rows.ContainsKey(key)) { return; }
            if (title == null) { _rowGroups.Remove(key); }
            else { _rowGroups[key] = title; }
            if (title == null || heading == null || heading == title) { _rowHeadings.Remove(key); }
            else { _rowHeadings[key] = heading; }
            _dirty = true;
        }

        /// <summary>Removes a row directly (not thread-safe; use a handle while a session runs).</summary>
        /// <param name="key">The row key.</param>
        /// <returns>Whether the row existed.</returns>
        public bool Remove(string key) {
            if (key == null || !_rows.Remove(key)) {
                return false;
            }
            _order.Remove(key);
            _rowGroups.Remove(key);
            _rowHeadings.Remove(key);
            _dirty = true;
            return true;
        }

        /// <summary>Removes every row directly (column widths stay).</summary>
        public void Clear() {
            _rows.Clear();
            _order.Clear();
            _rowGroups.Clear();
            _rowHeadings.Clear();
            _dirty = true;
        }

        /// <inheritdoc />
        public override void Apply(LiveEvent liveEvent) {
            switch (liveEvent.Operation) {
                case "add":
                case "update":
                    if (liveEvent.Key != null) {
                        Set(liveEvent.Key, Values(liveEvent));
                    }
                    break;
                case "group":
                    if (liveEvent.Key != null) {
                        SetGroupAs(liveEvent.Key, liveEvent.Text, liveEvent.Payload as string);
                    }
                    break;
                case "remove":
                    if (liveEvent.Key != null) {
                        Remove(liveEvent.Key);
                    }
                    break;
                case "clear":
                    Clear();
                    break;
                case "filter":
                    Filter = liveEvent.Text ?? string.Empty;
                    break;
            }
        }

        /// <inheritdoc />
        public override string? Describe(LiveEvent liveEvent) {
            if ((liveEvent.Operation == "add" || liveEvent.Operation == "update") && liveEvent.Key != null && _rows.TryGetValue(liveEvent.Key, out object?[]? values) && Matches(values, FilterWords())) {
                List<string> parts = new List<string>();
                foreach (object? value in values) {
                    parts.Add(Convert.ToString(Plain(value), CultureInfo.InvariantCulture) ?? string.Empty);
                }
                return string.Join("  ", parts.ToArray());
            }
            return null;
        }

        /// <inheritdoc />
        public override Size Measure(Constraints constraints, RenderContext context) {
            Rebuild();
            return Table.Measure(constraints, context);
        }

        /// <inheritdoc />
        public override void Render(Region region, RenderContext context) {
            Rebuild();
            Table.Render(region, context);
        }

        /// <summary>The text form of row values that recordings keep (tab-separated plain text).</summary>
        /// <param name="values">The values.</param>
        /// <returns>The text.</returns>
        public static string TextOf(object?[] values) {
            if (values == null) {
                throw new ArgumentNullException(nameof(values));
            }
            string[] parts = new string[values.Length];
            for (int i = 0; i < values.Length; i++) {
                parts[i] = Convert.ToString(Plain(values[i]), CultureInfo.InvariantCulture)?.Replace('\t', ' ') ?? string.Empty;
            }
            return string.Join("\t", parts);
        }

        private static object?[] Values(LiveEvent liveEvent) {
            if (liveEvent.Payload is object?[] values) {
                return values;
            }
            if (liveEvent.Payload is IEnumerable enumerable && !(liveEvent.Payload is string)) {
                List<object?> list = new List<object?>();
                foreach (object? value in enumerable) {
                    list.Add(value);
                }
                return list.ToArray();
            }
            return (liveEvent.Text ?? string.Empty).Split('\t');
        }

        // The bounded window keeps the most recently added rows.
        private void Trim() {
            if (MaxRows <= 0) {
                return;
            }
            int extra = _order.Count - MaxRows;
            if (extra <= 0) { return; }
            for (int i = 0; i < extra; i++) {
                _rows.Remove(_order[i]);
                _rowGroups.Remove(_order[i]);
                _rowHeadings.Remove(_order[i]);
            }
            _order.RemoveRange(0, extra);
            _dirty = true;
        }

        private void Rebuild() {
            if (!_dirty) {
                return;
            }
            // Both sorts are stable: equal rows keep the order they were added in.
            IEnumerable<string> rows = _order;
            if (SortColumn.HasValue) {
                int column = SortColumn.Value;
                Comparer<object?> compare = SortDescending ? Comparer<object?>.Create((a, b) => Compare(b, a)) : Comparer<object?>.Create(Compare);
                rows = rows.OrderBy(key => Plain(Cell(_rows[key], column)), compare);
            }
            Dictionary<string, int>? position = null;
            string[] headings = Array.Empty<string>();
            if (_rowGroups.Count > 0) {
                List<string> titles = _order.Select(GroupOf).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (SortGroups) { titles = GroupTitles.Sort(titles, StringComparer.OrdinalIgnoreCase); }
                position = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (string title in titles) { position.Add(title, position.Count); }
                Dictionary<string, string> written = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, string> row in _rowHeadings) { written[GroupOf(row.Key)] = row.Value; }
                headings = GroupTitles.Headings(titles, written);
                rows = rows.OrderBy(key => position[GroupOf(key)]);
            }
            _keys = rows.ToArray();
            Table.ClearRows();
            string[] words = FilterWords();
            _visibleKeys = words.Length == 0 ? _keys : _keys.Where(key => Matches(_rows[key], words)).ToArray();
            string? group = null;
            foreach (string key in _visibleKeys) {
                if (_rowGroups.Count > 0 && !string.Equals(GroupOf(key), group, StringComparison.OrdinalIgnoreCase)) {
                    group = GroupOf(key);
                    Table.Group(Markup.Escape(headings[position![group]]));
                }
                Table.Values(_rows[key]);
            }
            _dirty = false;
        }

        private string GroupOf(string key) => _rowGroups.TryGetValue(key, out string? title) ? title : GroupTitles.None;

        private string[] FilterWords() => _filter.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);

        private bool Matches(object?[] values, string[] words) {
            if (words.Length == 0) { return true; }
            CultureInfo culture = Table.Presentation.Culture ?? CultureInfo.CurrentCulture;
            string[] cells = values.Select(value => SearchText(value, culture)).ToArray();
            return words.All(word => cells.Any(cell => cell.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        private static string SearchText(object? value, CultureInfo culture) => Presenters.PresenterValues.ToText(Plain(value), culture);

        // The value behind a typed cell, or the text of a formatted one. A column that the row does not have is empty.
        private static object? Plain(object? value) {
            if (value is TableCell cell) { value = cell.HasValue ? cell.Value : Markup.Strip(cell.Markup); }
            return value is RichText rich ? rich.PlainText : value is System.Reflection.Missing ? null : value;
        }

        private static object? Cell(object?[] values, int column) => column >= 0 && column < values.Length ? values[column] : null;

        private static int Compare(object? a, object? b) {
            if (a == null || b == null) {
                return a == null ? (b == null ? 0 : -1) : 1;
            }
            if (Presenters.DatePresenter.CompareInstants(a, b) is int dates) { return dates; }
            if (!(a is string) && a is IComparable comparable && a.GetType() == b.GetType()) {
                return comparable.CompareTo(b);
            }
            if (IsNumber(a) && IsNumber(b)) {
                // NaN and infinities are refused there; as doubles they have a place beside every number.
                return Presenters.PresenterValues.TryCompareNumbers(a, b, out int order) ? order
                    : Convert.ToDouble(a, CultureInfo.InvariantCulture).CompareTo(Convert.ToDouble(b, CultureInfo.InvariantCulture));
            }
            return string.Compare(Convert.ToString(a, CultureInfo.InvariantCulture), Convert.ToString(b, CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsNumber(object value) => !(value is Enum) && Type.GetTypeCode(value.GetType()) is TypeCode code && code >= TypeCode.SByte && code <= TypeCode.Decimal;
    }

    /// <summary>Changes the rows of a <see cref="LiveTable"/> through the live session's update queue (thread-safe).</summary>
    public sealed partial class LiveTableHandle : LiveHandle {
        /// <summary>Creates a handle.</summary>
        /// <param name="dispatcher">The dispatcher (a live session).</param>
        /// <param name="widgetId">The live table name.</param>
        public LiveTableHandle(ILiveDispatcher dispatcher, string widgetId) : base(dispatcher, widgetId) {
        }

        /// <summary>Adds a row (or replaces the row with that key).</summary>
        /// <param name="key">The stable row key.</param>
        /// <param name="values">The values, one per column (raw values go through the column presenters).</param>
        public void AddRow(string key, params object?[] values) => Send("add", key, values);

        /// <summary>Replaces the values of the row with that key (or adds it).</summary>
        /// <param name="key">The row key.</param>
        /// <param name="values">The new values.</param>
        public void UpdateRow(string key, params object?[] values) => Send("update", key, values);

        /// <summary>Puts the row with that key under a group heading, where it stays while its values change.</summary>
        /// <param name="key">The row key. An unknown key changes nothing.</param>
        /// <param name="title">The heading as plain text, or null to take the row out of its group.</param>
        public void SetGroup(string key, string? title) => Post("group", key ?? throw new ArgumentNullException(nameof(key)), title);

        /// <summary>Removes the row with that key.</summary>
        /// <param name="key">The row key.</param>
        public void RemoveRow(string key) => Update(new WidgetUpdate { Key = key, RemoveRow = true });

        /// <summary>Removes every row; the column widths stay.</summary>
        public void Clear() => Update(new WidgetUpdate { ClearRows = true });

        /// <summary>Changes the visible rows without removing any row data.</summary>
        public void SetFilter(string filter) => Update(new WidgetUpdate { Filter = filter });

        private void Send(string operation, string key, object?[] values) {
            if (key == null) {
                throw new ArgumentNullException(nameof(key));
            }
            object?[] copy = values == null ? new object?[0] : (object?[])values.Clone();
            Update(new WidgetUpdate { Row = new ConsoleTableRow { Key = key, Values = copy } });
        }
    }
}
