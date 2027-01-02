using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Input;
using ConsoleMonster.Layout;

namespace ConsoleMonster.Interactive {
    /// <summary>Shared choice-list editing and rendering for layout selection inputs.</summary>
    public abstract class SelectionInputBase : InputControl, ILinkedSelection {
        private readonly ChoiceList _list;
        private readonly ChoicePane _pane;
        private readonly bool _multiple;
        private object? _value;
        private bool _pointerDown;
        private bool _dragged;
        private Choice? _pointerOrigin;
        private bool _open;
        private readonly CollectionFind _find = new CollectionFind();

        /// <summary>Creates a selection input backed by the canonical choice editor.</summary>
        /// <param name="key">The application-state key.</param>
        /// <param name="choices">The choices, configured before the application runs.</param>
        /// <param name="multiple">Whether more than one choice can be selected.</param>
        protected SelectionInputBase(string key, IEnumerable<Choice> choices, bool multiple) : this(key, choices, multiple, true) { }

        // Without chrome for a host that already frames and titles the list (the command palette).
        private protected SelectionInputBase(string key, IEnumerable<Choice> choices, bool multiple, bool chrome) : base(key, chrome) {
            _multiple = multiple;
            _list = new ChoiceList(choices, multiple);
            _pane = new ChoicePane(_list, new CaretSlot());
        }

        /// <summary>The preferred number of choice rows, at least one. Set before running.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The value is less than one.</exception>
        public int PageSize {
            get => _pane.PageSize;
            set {
                if (value < 1) { throw new ArgumentOutOfRangeException(nameof(value)); }
                _pane.PageSize = value;
            }
        }

        /// <summary>Shows single-choice items as radio buttons using the existing selection value. Multiple-selection inputs retain checkboxes.</summary>
        public bool Radio { get; set; }

        /// <summary>
        /// Shows one row with the current choice. Enter, Space, Down or a click opens the list over the content below it;
        /// choosing (or Enter for several choices) closes it, and so do Escape, Tab and a click elsewhere.
        /// </summary>
        public bool Dropdown { get; set; }

        /// <summary>Enables the find bar on / and Ctrl+F. Find moves the highlight and keeps committed choices.</summary>
        public bool Find { get => _find.Enabled; set => _find.Enabled = value; }

        /// <summary>
        /// The frame around the control and its label. <see cref="Glyphs.BoxStyle.None"/> draws the choices alone (a dropdown
        /// takes one row), so a surrounding layout can label and frame it.
        /// </summary>
        internal Glyphs.BoxStyle Border { get => Read(() => FrameBorder); set => Change(() => FrameBorder = value); }

        /// <summary>
        /// The app-state key shared with linked controls (see <see cref="ILinkedSelection"/>): moving through the list writes
        /// the highlighted choice's position there, in declaration order, and a new value there highlights that choice.
        /// Highlighting does not change the committed value.
        /// </summary>
        public string? LinkKey { get; set; }

        // The open dropdown's minimum width in cells, frame included, when its entries are wider than the closed control.
        internal int ListWidth { get; set; }

        int? ILinkedSelection.LinkIndex => Read(() => {
            Choice? focused = _list.FocusedChoice;
            if (focused == null) { return (int?)null; }
            for (int i = 0; i < _list.Choices.Count; i++) { if (ReferenceEquals(_list.Choices[i], focused)) { return i; } }
            return null;
        });

        void ILinkedSelection.FollowLink(int? index) => Change(() => {
            if (!index.HasValue || index.Value < 0 || index.Value >= _list.Choices.Count) { return; }
            _list.ClearFilter();
            _list.FocusChoice(_list.Choices[index.Value]);
            RefreshFind();
            _pane.InvalidatePreview();
        });

        /// <summary>Reads the single committed value under the control lock.</summary>
        /// <returns>The selected value, or null before a selection or after clearing it.</returns>
        protected object? ReadSingleValue() => Read(() => _value);

        /// <summary>Assigns an enabled choice's value, or null to clear an absent null choice.</summary>
        /// <param name="value">The value to commit.</param>
        /// <exception cref="ArgumentException">The value does not identify an enabled choice.</exception>
        protected void SetSingleValue(object? value) {
            Change(() => {
                Choice? choice = FindEnabled(value);
                if (choice == null && value != null) { throw new ArgumentException(AppMessages.Get("InvalidChoice"), nameof(value)); }
                _value = choice?.Value;
                _list.ClearFilter();
                _list.FocusChoice(choice);
                RefreshFind();
                _pane.InvalidatePreview();
            });
        }

        /// <summary>Reads a detached, read-only selection snapshot under the control lock.</summary>
        /// <returns>Selected values in declaration order.</returns>
        protected IReadOnlyList<object?> ReadMultipleValues() => Read(Snapshot);

        /// <summary>Replaces the selection with enabled choices matching the supplied values.</summary>
        /// <param name="values">The selected values. Duplicates are collapsed in declaration order.</param>
        /// <exception cref="ArgumentNullException">The values are null.</exception>
        /// <exception cref="ArgumentException">A value does not identify an enabled choice.</exception>
        protected void SetMultipleValues(IReadOnlyList<object?> values) {
            if (values == null) { throw new ArgumentNullException(nameof(values)); }
            Change(() => {
                HashSet<Choice> selected = new HashSet<Choice>();
                foreach (object? value in values) {
                    Choice? choice = FindEnabled(value);
                    if (choice == null) { throw new ArgumentException(AppMessages.Get("InvalidChoices"), nameof(values)); }
                    selected.Add(choice);
                }
                foreach (Choice choice in _list.Choices) { _list.SetSelected(choice, selected.Contains(choice)); }
                RefreshFind();
                _pane.InvalidatePreview();
            });
        }

        /// <inheritdoc />
        protected override object? ReadValueCore() => _multiple ? (object)Snapshot() : _value;

        /// <inheritdoc />
        protected override bool HandleInputCore(InputEvent input, RenderContext context) {
            Configure(context);
            if (Find && (!Dropdown || _open || CollectionFind.IsOpenKey(input))
                && _find.Handle(input, _list.FindRowCount, _list.FindCursor, _list.MatchesFind, _list.FocusFindRow, typeAhead: true)) {
                if (Dropdown) { _open = true; }
                _pane.InvalidatePreview();
                return true;
            }
            if (_find.Open) { return false; }
            if (Dropdown && !_open) {
                if (!input.Is(ConsoleKey.Enter) && !input.Is(ConsoleKey.Spacebar) && !input.Is(ConsoleKey.DownArrow) && !input.Is(ConsoleKey.DownArrow, KeyModifiers.Alt)) { return false; }
                _open = true;
                _pane.InvalidatePreview();
                return true;
            }
            bool handled;
            if (input.Is(ConsoleKey.Escape)) {
                handled = _list.ClearFilter();
                if (!handled && _open) { _open = false; _find.Discard(); handled = true; }
            } else if (_open && _multiple && input.Is(ConsoleKey.Enter)) {
                _open = false;
                _find.Discard();
                handled = true;
            } else if (input.Is(ConsoleKey.Enter) || (!_multiple && input.Is(ConsoleKey.Spacebar))) {
                if (_multiple) { _list.ToggleFocused(); }
                else { Close(Accept(_list.FocusedChoice)); }
                handled = true;
            } else {
                List<KeyBinding> bindings = new List<KeyBinding>();
                _list.AddBindings(bindings, context);
                handled = KeyFooter.Dispatch(bindings, input);
                if (!handled && _list.HandleText(input, out Choice? picked)) {
                    if (picked != null) {
                        if (_multiple) { _list.SetSelected(picked, !_list.IsSelected(picked)); }
                        else { Close(Accept(picked)); }
                    }
                    handled = true;
                }
            }
            if (handled) { _pane.InvalidatePreview(); }
            return handled;
        }

        /// <inheritdoc />
        protected override bool HandlePointerCore(InputEvent input, RenderContext context) {
            Configure(context);
            if (Dropdown) {
                if (input.MouseAction != MouseAction.Down || input.MouseButton != 1) { return false; }
                Rect bounds = Bounds;
                if (input.Column < bounds.X || input.Column >= bounds.Right || input.Row < bounds.Y || input.Row >= bounds.Bottom) { return false; }
                _open = !_open;
                if (!_open) { _find.Discard(); }
                return true;
            }
            return Point(input);
        }

        internal override bool HandlePopupPointerCore(InputEvent input, RenderContext context) {
            Configure(context);
            return _open && Point(input);
        }

        internal override void ClosePopupCore() { _open = false; _find.Discard(); CancelPointer(); }
        internal override void CloseFindCore() => _find.Close();

        internal override bool TakesEditingKey(KeyChord chord) => Read(() => _find.TakesEditingKey(chord));

        internal override bool Takes(KeyChord chord, RenderContext context) => Read(() => {
            Configure(context);
            if (_find.Open) { return _find.TakesEditingKey(chord); }
            if (_find.Takes(chord, typeAhead: true) && (!Dropdown || _open || CollectionFind.IsOpenKey(chord))) { return true; }
            bool plain = chord.Modifiers == KeyModifiers.None;
            if (Dropdown && !_open) {
                return plain && (chord.Key == ConsoleKey.Enter || chord.Key == ConsoleKey.Spacebar || chord.Key == ConsoleKey.DownArrow)
                    || chord.Equals(new KeyChord(ConsoleKey.DownArrow, KeyModifiers.Alt));
            }
            if (plain && chord.Key == ConsoleKey.Escape) { return _open || _list.IsFiltering; }
            // Typing filters the list, so characters and the filter's editing keys belong to it.
            if (LineEditor.Takes(chord) || plain && (chord.Key == ConsoleKey.Enter || chord.Key == ConsoleKey.Spacebar)) { return true; }
            List<KeyBinding> bindings = new List<KeyBinding>();
            _list.AddBindings(bindings, context);
            return bindings.Exists(binding => binding.Binds(chord));
        });
        internal override void AddOwnKeys(List<KeyBinding> keys, RenderContext context) {
            PromptLabels labels = PromptLabels.For(context.Profile.Language, context.Profile.Glyphs);
            if (Read(() => _find.AddKeys(keys, labels, typeAhead: true)) || !Dropdown) { return; }
            if (!Read(() => _open)) {
                keys.Add(new KeyBinding(labels.KeyOpen, () => { }, new KeyChord(ConsoleKey.Enter), new KeyChord(ConsoleKey.Spacebar), new KeyChord(ConsoleKey.DownArrow)) { Order = 1 });
                return;
            }
            keys.Add(new KeyBinding(labels.KeyMove, () => { }, new KeyChord(ConsoleKey.UpArrow), new KeyChord(ConsoleKey.DownArrow)) { KeyText = InteractiveGlyphs.For(context).KeyUpDown, Order = 1 });
            keys.Add(new KeyBinding(_multiple ? labels.KeyToggle : labels.KeySelect, () => { }, _multiple ? new KeyChord(ConsoleKey.Spacebar) : new KeyChord(ConsoleKey.Enter)) { Order = 2 });
            keys.Add(new KeyBinding(_multiple ? labels.KeyDone : labels.KeyClose, () => { }, _multiple ? new KeyChord(ConsoleKey.Enter) : new KeyChord(ConsoleKey.Escape)) { Order = 3 });
            if (_multiple) { keys.Add(new KeyBinding(labels.KeyClose, () => { }, new KeyChord(ConsoleKey.Escape)) { InFooter = false }); }
        }

        private void RefreshFind(bool contentChanged = true) {
            if (_find.Open) { _find.Refresh(_list.FindRowCount, _list.FindCursor, _list.MatchesFind, contentChanged); }
        }

        private bool Point(InputEvent input) {
            bool handled = _list.HandlePointer(input);
            if (input.MouseAction == MouseAction.Down && input.MouseButton == 1) {
                _pointerDown = handled; _dragged = false;
                _pointerOrigin = handled ? _list.FocusedChoice : null;
            }
            if (_pointerDown && input.MouseAction == MouseAction.Move && (input.HeldButtons & 1) != 0 && handled) {
                if (_multiple && !_dragged && _pointerOrigin != null) { _list.SetSelected(_pointerOrigin, true); }
                _dragged = true;
                if (_multiple && _list.FocusedChoice is Choice choice) { _list.SetSelected(choice, true); }
            }
            if (input.MouseAction == MouseAction.Up && input.MouseButton == 1) {
                if (_pointerDown && handled) {
                    if (_multiple) { if (!_dragged) { _list.ToggleFocused(); } }
                    else { Close(Accept(_list.FocusedChoice)); }
                }
                CancelPointer();
            }
            return handled;
        }

        internal override void CancelPointer() { _pointerDown = false; _dragged = false; _pointerOrigin = null; }
        // A double click on a row runs Enter, so an "open" binding on the list opens the row. A closed dropdown has no rows,
        // and in a multiple selection each click already toggles, so Enter would toggle the row a third time.
        internal override bool OpensOnDoubleClick => !Dropdown && !_multiple && _pointerDown;

        /// <inheritdoc />
        protected override Size MeasureContent(Constraints constraints, RenderContext context) {
            Configure(context);
            if (Dropdown) { return new Size(constraints.MaxWidth, Math.Min(1, constraints.MaxHeight)); }
            int findRows = _find.Open && Focused ? 1 : 0;
            Size pane = _pane.Measure(constraints.Shrink(0, findRows), context);
            return new Size(pane.Width, Math.Min(constraints.MaxHeight, pane.Height + findRows));
        }

        /// <inheritdoc />
        protected override void RenderContent(Region region, RenderContext context) {
            Configure(context);
            if (!Dropdown) {
                _pane.Caret.Clear();
                RefreshFind(contentChanged: false);
                _pane.Render(_find.ReserveRow(region, context, Focused), context);
                return;
            }
            DrawSummary(region, context);
            if (_open) { InputArrangement.RecordPopup(this, new Popup(this), ListWidth); }
        }

        // The closed dropdown: the chosen value (or a dash) and the dropdown mark, as form choice fields draw it.
        private void DrawSummary(Region region, RenderContext context) {
            if (region.Width <= 0 || region.Height <= 0) { return; }
            InteractiveGlyphs glyphs = InteractiveGlyphs.For(context);
            List<string> labels = new List<string>();
            foreach (Choice choice in _list.Choices) {
                if (_multiple ? _list.IsSelected(choice) : _value != null && labels.Count == 0 && Equals(choice.Value, _value)) { labels.Add(choice.Label); }
            }
            bool empty = labels.Count == 0;
            string shown = empty ? (_multiple ? _list.Labels.KeyNone : context.Own("—")) : string.Join(", ", labels.ToArray());
            string mark = " " + (_open ? glyphs.Up : glyphs.Dropdown);
            int width = Math.Max(1, region.Width - Text.DisplayWidth.Measure(mark));
            int x = region.Write(0, 0, Text.TextWrapper.Truncate(shown, width, context.Ellipsis), context.Style(empty ? Styling.ThemeToken.Muted : Styling.ThemeToken.Text));
            region.Write(Math.Max(x, region.Width - Text.DisplayWidth.Measure(mark)), 0, mark, context.Style(Focused ? Styling.ThemeToken.Accent : Styling.ThemeToken.Subtle));
        }

        private void Close(bool accepted) { if (accepted) { _open = false; if (Dropdown) { _find.Discard(); } } }

        private void Configure(RenderContext context) {
            if (Dropdown && (!Focused || !Enabled)) { _open = false; _find.Discard(); }
            _list.Labels = PromptLabels.For(context.Profile.Language, context.Profile.Glyphs);
            _list.Focused = Focused && Enabled;
            _list.Radio = Radio && !_multiple;
            _list.RadioValue = _value;
        }

        private bool Accept(Choice? choice) {
            if (choice == null) { return false; }
            if (!choice.IsEnabled) {
                _list.Message = PromptLabels.Format(_list.Labels.Disabled, choice.DisabledReason);
                return false;
            }
            _value = choice.Value;
            return true;
        }

        // The open list, drawn by the app overlay layer in a bordered box under the control.
        private sealed class Popup : IWidget {
            private readonly SelectionInputBase _owner;
            internal Popup(SelectionInputBase owner) { _owner = owner; }
            public Size Measure(Constraints constraints, RenderContext context) => _owner.Read(() => {
                _owner.Configure(context);
                int chrome = _owner._find.Open ? 3 : 2;
                Size pane = _owner._pane.Measure(constraints.Shrink(4, chrome), context);
                return new Size(constraints.MaxWidth, Math.Min(constraints.MaxHeight, pane.Height + chrome));
            });
            public void Render(Region region, RenderContext context) => _owner.Read(() => {
                _owner.Configure(context);
                _owner._pane.Caret.Clear();
                new Panel(new PopupContent(_owner)) { BorderRole = Styling.ThemeToken.Accent }.Render(region, context);
                return true;
            });
        }

        private sealed class PopupContent : IWidget {
            private readonly SelectionInputBase _owner;
            internal PopupContent(SelectionInputBase owner) { _owner = owner; }
            public Size Measure(Constraints constraints, RenderContext context) => _owner._pane.Measure(constraints, context);
            public void Render(Region region, RenderContext context) {
                _owner.RefreshFind(contentChanged: false);
                _owner._pane.Render(_owner._find.ReserveRow(region, context, _owner.Focused), context);
            }
        }

        private Choice? FindEnabled(object? value) {
            foreach (Choice choice in _list.Choices) {
                if (choice.IsEnabled && Equals(choice.Value, value)) { return choice; }
            }
            return null;
        }

        private IReadOnlyList<object?> Snapshot() {
            List<object?> values = new List<object?>();
            foreach (Choice choice in _list.SelectedChoices) { values.Add(choice.Value); }
            return values.AsReadOnly();
        }
    }
}
