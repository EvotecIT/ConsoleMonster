using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Input;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Interactive {
    /// <summary>An embeddable, budgeted object tree using the explorer's lazy nodes, cycle guards and expansion limits.</summary>
    public sealed class TreeSelect : InputControl, ILinkedSelection {
        private readonly ObjectExplorer _explorer;
        private readonly HashSet<ExplorerNode> _expanded = new HashSet<ExplorerNode>();
        private readonly List<(ExplorerNode Node, int Depth, int Position)> _visible = new List<(ExplorerNode, int, int)>();
        private readonly CollectionFind _find = new CollectionFind();
        private readonly Stack<(ExplorerNode Root, int Cursor)> _history = new Stack<(ExplorerNode, int)>();
        private readonly LineEditor _search = new LineEditor();
        private ExplorerNode _root;
        private int _cursor;
        private int _top;
        private int _pageRows = 12;
        private Rect _body;

        /// <summary>Creates a retained tree over an existing lazy explorer model.</summary>
        public TreeSelect(string key, ObjectExplorer explorer) : base(key) {
            _explorer = explorer ?? throw new ArgumentNullException(nameof(explorer));
            _root = explorer.Root; Label = explorer.Title; Refresh();
        }
        /// <summary>The subtree currently being browsed.</summary>
        public ExplorerNode Root => _root;
        /// <summary>The selected original node and its path.</summary>
        public ExplorerNode Selected => Read(() => _visible.Count == 0 ? _root : _visible[Math.Min(_cursor, _visible.Count - 1)].Node);
        /// <summary>The number of currently visible nodes, bounded by InspectorOptions.MaxNodes.</summary>
        public int VisibleCount => Read(() => _visible.Count);
        /// <summary>The app-state key shared with linked controls. Positions are in the expanded subtree before filtering.</summary>
        public string? LinkKey { get; set; }
        /// <summary>Enables the find bar on / and Ctrl+F over the visible nodes.</summary>
        public bool Find { get => _find.Enabled; set => _find.Enabled = value; }

        /// <summary>
        /// Reads a node's members somewhere else (another thread) and calls back on the app thread when they are cached, or null
        /// to read them here. Members of objects that belong to another runspace must be read there.
        /// </summary>
        internal Action<ExplorerNode, Action>? Loader { get; set; }

        // Nodes whose members are still being read; closing one meanwhile keeps it closed.
        private readonly HashSet<ExplorerNode> _opening = new HashSet<ExplorerNode>();

        /// <summary>Whether typed characters filter the tree. Off leaves them to the app's own keys.</summary>
        internal bool TypeToFilter { get; set; } = true;

        /// <summary>The frame around the tree; None leaves framing to the layout around it.</summary>
        internal Glyphs.BoxStyle Border { get => Read(() => FrameBorder); set => Change(() => FrameBorder = value); }

        /// <summary>The paths of the open nodes, for opening the same ones in a later tree.</summary>
        internal IReadOnlyCollection<string> ExpandedPaths => Read(() => {
            HashSet<string> paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (ExplorerNode node in _expanded) { paths.Add(node.Path); }
            return paths;
        });

        /// <summary>Shows another tree with the given nodes open, keeping the cursor on the same path when it still exists.</summary>
        internal void SetRoot(ExplorerNode root, IEnumerable<ExplorerNode> expanded) => Change(() => {
            string? selected = _visible.Count == 0 ? null : _visible[_cursor].Node.Path;
            _root = root ?? throw new ArgumentNullException(nameof(root));
            _expanded.Clear();
            _opening.Clear();
            foreach (ExplorerNode node in expanded) { _expanded.Add(node); }
            _history.Clear();
            Refresh();
            int found = _visible.FindIndex(row => string.Equals(row.Node.Path, selected, StringComparison.Ordinal));
            _cursor = Math.Max(0, found);
            Refresh();
        });

        internal string EmptyText { get; set; } = "No matching members";

        /// <summary>Opens the selected node, or closes it when it is open.</summary>
        internal void Toggle() => Change(() => { if (_expanded.Contains(Selected) || _opening.Contains(Selected)) { CollapseCore(); } else { ExpandCore(); } });

        int? ILinkedSelection.LinkIndex => Read(() => _visible.Count == 0 ? (int?)null : _visible[_cursor].Position);

        void ILinkedSelection.FollowLink(int? index) => Change(() => {
            if (!index.HasValue) { return; }
            int target = _visible.FindIndex(row => row.Position == index.Value);
            if (target >= 0) { _cursor = target; }
        });

        internal bool HasHistory => _history.Count > 0;
        /// <summary>Natural viewport rows.</summary>
        public int Height { get; set; } = 20;
        /// <summary>The substring search over node names and bounded display values.</summary>
        public string Filter { get => Read(() => _search.Text); set => Change(() => { _search.Text = value ?? string.Empty; _cursor = 0; Refresh(); }); }
        /// <summary>Moves within the flattened visible nodes.</summary>
        public void Move(int amount) => Change(() => MoveCore(amount));
        /// <summary>Expands the selected node within the model's budget.</summary>
        public void Expand() => Change(ExpandCore);
        /// <summary>Collapses the selected node or its expanded parent.</summary>
        public void Collapse() => Change(CollapseCore);
        /// <summary>Browses the selected node as a new subtree.</summary>
        public void Drill() => Change(DrillCore);
        /// <summary>Returns to the previous subtree and cursor.</summary>
        public void Back() => Change(BackCore);
        /// <inheritdoc />
        protected override object? ReadValueCore() => _visible.Count == 0 ? null : _visible[Math.Min(_cursor, _visible.Count - 1)].Node;
        /// <inheritdoc />
        protected override Size MeasureContent(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(constraints.MaxHeight, Math.Max(1, Height)));
        /// <inheritdoc />
        protected override void RenderContent(Region region, RenderContext context) {
            if (_find.Open) { _find.Refresh(_visible.Count, _cursor, MatchesFind); }
            RenderBody(_find.ReserveRow(region, context, Focused), context);
        }
        /// <inheritdoc />
        protected override bool HandleInputCore(InputEvent input, RenderContext context) {
            if (Find && _find.Handle(input, _visible.Count, _cursor, MatchesFind, index => _cursor = index, typeAhead: true)) { return true; }
            if (_find.Open) { return false; }
            if (input.Is(ConsoleKey.UpArrow)) { MoveCore(-1); }
            else if (input.Is(ConsoleKey.DownArrow)) { MoveCore(1); }
            else if (input.Is(ConsoleKey.PageUp)) { MoveCore(-_pageRows); }
            else if (input.Is(ConsoleKey.PageDown)) { MoveCore(_pageRows); }
            else if (input.Is(ConsoleKey.RightArrow)) { ExpandCore(); }
            else if (input.Is(ConsoleKey.LeftArrow)) { CollapseCore(); }
            else if (input.Is(ConsoleKey.Enter)) { DrillCore(); }
            else if (input.Is(ConsoleKey.Backspace) && _search.IsEmpty) { BackCore(); }
            else if (input.Is(ConsoleKey.Escape) && !_search.IsEmpty) { _search.Text = string.Empty; Refresh(); }
            else if (TypeToFilter && _search.Handle(input)) { _cursor = 0; Refresh(); }
            else { return false; }
            return true;
        }
        internal override void CloseFindCore() => _find.Close();

        internal override bool TakesEditingKey(KeyChord chord) => Read(() => _find.TakesEditingKey(chord));

        internal override bool Takes(KeyChord chord, RenderContext context) => Read(() => {
            if (_find.Open) { return _find.TakesEditingKey(chord); }
            if ((TypeToFilter ? LineEditor.Takes(chord) : chord.Modifiers == KeyModifiers.None && (chord.Key == ConsoleKey.LeftArrow || chord.Key == ConsoleKey.RightArrow)) || _find.Takes(chord, typeAhead: true)) { return true; }
            switch (chord.Key) {
                case ConsoleKey.UpArrow: case ConsoleKey.DownArrow: case ConsoleKey.PageUp: case ConsoleKey.PageDown: case ConsoleKey.Enter:
                    return true;
                case ConsoleKey.Escape: return !_search.IsEmpty;
            }
            return false;
        });
        /// <inheritdoc />
        protected override bool HandlePointerCore(InputEvent input, RenderContext context) {
            if (input.Column < _body.X || input.Column >= _body.Right || input.Row < _body.Y || input.Row >= _body.Bottom) { return false; }
            if (input.MouseAction == MouseAction.Wheel) { MoveCore(-Math.Sign(input.WheelDelta) * 3); return true; }
            int row = input.Row - _body.Y + _top;
            if (input.MouseAction == MouseAction.Down && input.MouseButton == 1 && row < _visible.Count) { _cursor = row; return true; }
            return false;
        }
        internal override bool OpensOnDoubleClick => true;

        internal override void AddOwnKeys(List<KeyBinding> keys, RenderContext context) =>
            Read(() => _find.AddKeys(keys, PromptLabels.For(context.Profile.Language, context.Profile.Glyphs), typeAhead: true));

        private bool MatchesFind(int index, string query) {
            ExplorerNode node = _visible[index].Node;
            return FindBar.Contains(node.Name, query) || FindBar.Contains(node.DisplayValue().Text, query);
        }
        private void MoveCore(int amount) { _cursor = Math.Max(0, Math.Min(_visible.Count - 1, _cursor + amount)); }
        private void ExpandCore() {
            ExplorerNode node = Selected;
            if (!node.CanExpand) { return; }
            if (Loader == null) { Open(node); }
            else {
                _opening.Add(node);
                Loader(node, () => Change(() => { if (_opening.Remove(node) && BelongsToRoot(node)) { Open(node); } }));
            }
        }
        private void Open(ExplorerNode node) { _expanded.Add(node); Refresh(); }
        // A tree shown while the members were being read replaces the node they belong to.
        private bool BelongsToRoot(ExplorerNode node) {
            for (ExplorerNode? at = node; at != null; at = at.Parent) { if (ReferenceEquals(at, _root)) { return true; } }
            return false;
        }
        private void CollapseCore() {
            ExplorerNode selected = Selected;
            if (_opening.Remove(selected)) { return; }
            if (!_expanded.Remove(selected) && selected.Parent != null && selected.Parent != _root) {
                _expanded.Remove(selected.Parent);
                Refresh();
                _cursor = Math.Max(0, _visible.FindIndex(n => ReferenceEquals(n.Node, selected.Parent)));
            }
            Refresh();
        }
        private void DrillCore() {
            if (_visible.Count == 0 || !Selected.CanExpand) { return; }
            _history.Push((_root, _cursor));
            _root = Selected;
            _cursor = 0;
            _search.Text = string.Empty;
            Refresh();
        }
        private void BackCore() {
            if (_history.Count == 0) { return; }
            (_root, _cursor) = _history.Pop();
            _search.Text = string.Empty;
            Refresh();
        }
        private void Refresh(bool arranging = false) {
            _visible.Clear();
            int position = 0;
            Add(_root, 0, ref position);
            if (_visible.Count == 0 && _search.Text.Length == 0 && !_root.CanExpand) { _visible.Add((_root, 0, 0)); }
            _cursor = Math.Max(0, Math.Min(_cursor, _visible.Count - 1));
            if (_cursor < _top) { _top = _cursor; }
            if (_cursor >= _top + _pageRows) { _top = _cursor - _pageRows + 1; }
            if (!arranging && _find.Open) { _find.Refresh(_visible.Count, _cursor, MatchesFind, contentChanged: true); }
        }
        private void Add(ExplorerNode parent, int depth, ref int position) {
            foreach (ExplorerNode node in parent.Children) {
                if (_visible.Count >= Math.Max(1, _explorer.Options.MaxNodes)) { break; }
                int index = position++;
                string filter = _search.Text;
                if (filter.Length == 0 || node.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 || node.DisplayValue().Text.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) { _visible.Add((node, depth, index)); }
                if (_expanded.Contains(node)) { Add(node, depth + 1, ref position); }
            }
        }

        internal void RenderBody(Region region, RenderContext context) {
            _body = region.Bounds;
                bool limited = _root.HasMore;
                int memberRows = Math.Max(0, region.Height - (limited ? 1 : 0));
                _pageRows = Math.Max(1, memberRows);
                Refresh(arranging: true);
                // The rows carry the focus pointer; without one the text does.
                if (_visible.Count == 0) { region.Write(0, 0, TextBlockLine((MarksFocus ? "" : Focused ? "> " : "  ") + (limited ? context.Own("… member limit reached") : _search.Text.Length == 0 ? EmptyText : "No matching members"), context, ThemeToken.Muted)); return; }
                int keyWidth = 0;
                foreach ((ExplorerNode node, int depth, int _) in _visible) {
                    keyWidth = Math.Max(keyWidth, 4 + depth * 2 + DisplayWidth.Measure(node.Name));
                }
                keyWidth = Math.Min(keyWidth, Math.Max(1, region.Width * 2 / 3));
                for (int row = 0; row < memberRows && row + _top < _visible.Count; row++) {
                    int index = row + _top;
                    (ExplorerNode node, int depth, int _) = _visible[index];
                    bool focused = Focused && index == _cursor;
                    string marker = node.CanExpand ? (_expanded.Contains(node) ? "- " : "+ ") : "  ";
                    bool linked = Enabled && !string.IsNullOrEmpty(LinkKey) && index == _cursor;
                    string key = (focused || linked ? "> " : "  ") + new string(' ', depth * 2) + marker + node.Name;
                    Style style = context.Style(focused ? ThemeToken.Focus : node.Error != null ? ThemeToken.Fail : ThemeToken.Text);
                    (string value, bool descriptor) = node.DisplayValue();
                    value = Values.Placeholders.Resolve(value, context.Glyphs.Tier);
                    Style valueStyle = context.Style(node.Error != null ? ThemeToken.Fail : descriptor ? ThemeToken.Muted : ThemeToken.Text);
                    if (focused) { valueStyle = valueStyle.WithBackgroundColor(style.BackgroundColor); }
                    StyledLine keyLine = TextWrapper.Truncate(StyledLine.From(key, style), keyWidth, context.Ellipsis);
                    List<TextSpan> spans = new List<TextSpan>(keyLine) {
                        new TextSpan(new string(' ', keyWidth - keyLine.Width + 2), style),
                        new TextSpan(value, valueStyle)
                    };
                    if (focused) { region.Fill(0, row, region.Width, 1, " ", style); }
                    region.Write(0, row, TextWrapper.Truncate(new StyledLine(spans), region.Width, context.Ellipsis));
                }
                if (_root.HasMore && region.Height > 1) { region.Write(0, region.Height - 1, TextBlockLine(context.Own("… more items (limit)"), context, ThemeToken.Muted)); }
        }
        private static StyledLine TextBlockLine(string text, RenderContext context, ThemeToken token) => new StyledLine(new[] { new TextSpan(text, context.Style(token)) });
    }
}
