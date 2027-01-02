using System;
using System.Collections;
using ConsoleMonster.Canvas;
using ConsoleMonster.Input;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Interactive {
    /// <summary>A focusable layout control. Value edits and rendering are serialized; configuration is set before running.</summary>
    public abstract class InputControl : IWidget {
        private readonly object _gate = new object();
        private readonly bool _chrome;
        private bool _enabled = true;
        private bool _focused;
        private Rect _bounds;
        private Rect _contentBounds;
        private int _viewportHeight = Constraints.Unbounded;

        /// <summary>Creates a named control.</summary>
        /// <param name="key">The unique application-state key.</param>
        /// <param name="chrome">Whether to draw the public control's border and label.</param>
        protected InputControl(string key, bool chrome = true) {
            if (string.IsNullOrWhiteSpace(key)) { throw new ArgumentException(AppMessages.Get("ControlName"), nameof(key)); }
            Key = key;
            _chrome = chrome;
        }

        /// <summary>The state key used by the application.</summary>
        public string Key { get; }

        /// <summary>The visible label, or null to use the name.</summary>
        public string? Label { get; set; }

        /// <summary>The current validation message below the control, or null.</summary>
        public string? ValidationMessage { get; set; }

        /// <summary>Focus order; equal values preserve declaration order.</summary>
        public int TabIndex { get; set; }

        /// <summary>Whether the control accepts input and participates in focus traversal.</summary>
        internal bool Enabled {
            get { lock (_gate) { return _enabled; } }
            set { lock (_gate) { _enabled = value; } Invalidate(); }
        }

        /// <summary>Whether this control is excluded from input and focus traversal.</summary>
        public bool Disabled {
            get => !Enabled;
            set => Enabled = !value;
        }

        /// <summary>The frame around a chrome control; <see cref="Glyphs.BoxStyle.None"/> draws the content alone so a surrounding panel can frame it.</summary>
        private protected Glyphs.BoxStyle FrameBorder { get; set; } = Glyphs.BoxStyle.Rounded;

        /// <summary>Whether a frameless control shows the focus marker; not needed next to a heading that shows it.</summary>
        internal bool MarksFocus { get; set; } = true;

        private bool Chrome => _chrome && FrameBorder != Glyphs.BoxStyle.None;

        /// <summary>Whether this control owns keyboard focus.</summary>
        public bool Focused {
            get { lock (_gate) { return _focused; } }
            internal set {
                lock (_gate) {
                    bool blurred = _focused && !value;
                    _focused = value;
                    if (blurred) { CloseFindCore(); }
                }
                Invalidate();
            }
        }

        /// <summary>Keys that apply while this control has focus. They reach the control before its own keys (so Enter can open the selected row) and feed the app footer.</summary>
        public System.Collections.Generic.IList<KeyBinding> Bindings { get; } = new System.Collections.Generic.List<KeyBinding>();

        /// <summary>The committed value, independent of the concrete control's value type.</summary>
        public object? CurrentValue => Read(ReadValueCore);

        /// <summary>Raised synchronously after a value changes, once per edit; caret-only movement does not change values.</summary>
        public event EventHandler<AppValueChangedEventArgs>? Changed;

        internal event Action<InputControl>? FocusRequested;
        internal event Action? Invalidated;
        internal event Action<AppValueChangedEventArgs>? ValueCommitted;
        internal Rect Bounds { get { lock (_gate) { return _bounds; } } }
        internal virtual Caret? CurrentCaret => null;
        internal int ViewportHeight { set { lock (_gate) { _viewportHeight = value; } } }

        /// <summary>Requests keyboard focus from the containing application.</summary>
        public void Focus() {
            if (!Enabled) { return; }
            if (FocusRequested != null) { FocusRequested(this); }
            else { Focused = true; }
        }

        /// <summary>Applies one normalized input event.</summary>
        /// <param name="input">The input event.</param>
        /// <param name="context">The active render profile and theme.</param>
        /// <returns>Whether the control handled the event.</returns>
        public bool HandleInput(InputEvent input, RenderContext context) {
            if (input == null) { throw new ArgumentNullException(nameof(input)); }
            if (context == null) { throw new ArgumentNullException(nameof(context)); }
            object? before;
            object? after;
            bool handled;
            lock (_gate) {
                if (!_enabled) { return false; }
                before = ReadValueCore();
                handled = input.Kind == InputEventKind.Mouse ? HandlePointerCore(input, context) : HandleInputCore(input, context);
                after = ReadValueCore();
            }
            Notify(before, after);
            if (handled) { Invalidate(); }
            return handled;
        }

        /// <summary>Reads control state under its render/edit lock.</summary>
        /// <typeparam name="T">The returned value type.</typeparam>
        /// <param name="read">The state reader.</param>
        /// <returns>The state snapshot.</returns>
        protected T Read<T>(Func<T> read) { lock (_gate) { return read(); } }

        /// <summary>Commits a programmatic value edit and raises a change notification after releasing the lock.</summary>
        /// <param name="edit">The state edit.</param>
        protected void Change(Action edit) {
            object? before;
            object? after;
            lock (_gate) { before = ReadValueCore(); edit(); after = ReadValueCore(); }
            Notify(before, after);
            Invalidate();
        }

        /// <summary>Reads the concrete value while the control is locked.</summary>
        /// <returns>The value.</returns>
        protected abstract object? ReadValueCore();

        /// <summary>Handles input while the control is locked.</summary>
        /// <param name="input">The normalized input.</param>
        /// <param name="context">The active profile and theme.</param>
        /// <returns>Whether the input was handled.</returns>
        protected abstract bool HandleInputCore(InputEvent input, RenderContext context);

        /// <summary>Handles pointer input while the same value/render lock is held. Coordinates are in the control's arranged buffer.</summary>
        protected virtual bool HandlePointerCore(InputEvent input, RenderContext context) => false;
        internal virtual void CancelPointer() { }
        // What a pointer drag edits. A prompt builds its text box again for each frame around the same editor, so the
        // editor, not the box, keeps a drag across frames.
        internal virtual object PointerIdentity => this;
        // Lists, trees and grids: a double click on a row presses Enter, so it opens the row the way the keyboard does.
        internal virtual bool OpensOnDoubleClick => false;

        // A focus stop that only moves between views (a tab strip); initial focus goes to the first other control.
        internal virtual bool NavigationOnly => false;

        // A pointer event inside this control's popup on the app overlay layer, in frame coordinates.
        internal bool HandlePopupInput(InputEvent input, RenderContext context) {
            object? before;
            object? after;
            bool handled;
            lock (_gate) {
                if (!_enabled) { return false; }
                before = ReadValueCore();
                handled = HandlePopupPointerCore(input, context);
                after = ReadValueCore();
            }
            Notify(before, after);
            if (handled) { Invalidate(); }
            return handled;
        }

        internal void ClosePopup() {
            lock (_gate) { ClosePopupCore(); }
            Invalidate();
        }

        // Keys the control itself takes right now (an open dropdown takes Enter and Escape). The app footer lists them and hides
        // the bindings they shadow; the control still handles them itself.
        internal virtual void AddOwnKeys(System.Collections.Generic.List<KeyBinding> keys, RenderContext context) { }
        // Whether the focused control would take this key itself, so the app footer does not list a binding it hides.
        // Kept next to each control's key handling.
        internal virtual bool Takes(KeyChord chord, RenderContext context) => false;
        // Whether the focused control types with Tab, so that Tab reaches it instead of moving the focus. Shift+Tab always moves back.
        internal virtual bool TakesTab => false;
        // An open editor takes its editing keys even if the control has a custom action on the same key.
        internal virtual bool TakesEditingKey(KeyChord chord) => false;
        internal virtual bool HandlePopupPointerCore(InputEvent input, RenderContext context) => false;
        // The wheel over a focused control that zooms (a chart) reaches it before a scroll view around it scrolls.
        internal virtual bool TakesWheel => false;
        // Text the app footer shows while this control has focus, such as the values under a chart's crosshair.
        internal virtual StyledLine? FooterStatus(RenderContext context) => null;

        internal void CloseFind() {
            lock (_gate) { CloseFindCore(); }
            Invalidate();
        }

        internal virtual void CloseFindCore() { }
        internal virtual void ClosePopupCore() { }

        /// <summary>Measures the existing control content without its border.</summary>
        /// <param name="constraints">Available content size.</param>
        /// <param name="context">The render context.</param>
        /// <returns>The content size.</returns>
        protected abstract Size MeasureContent(Constraints constraints, RenderContext context);

        /// <summary>Draws the existing control content under the render/edit lock.</summary>
        /// <param name="region">The content rectangle.</param>
        /// <param name="context">The render context.</param>
        protected abstract void RenderContent(Region region, RenderContext context);

        /// <inheritdoc />
        public Size Measure(Constraints constraints, RenderContext context) {
            lock (_gate) {
                constraints = constraints.Height(Math.Min(constraints.MaxHeight, _viewportHeight));
                int extra = Chrome ? 2 + (string.IsNullOrEmpty(ValidationMessage) ? 0 : 1) : 0;
                Size content = MeasureContent(Chrome ? constraints.Shrink(4, extra) : constraints, context);
                return new Size(constraints.MaxWidth, Math.Min(constraints.MaxHeight, content.Height + extra));
            }
        }

        /// <inheritdoc />
        public void Render(Region region, RenderContext context) {
            lock (_gate) {
                _bounds = region.Bounds;
                InputArrangement.Record(this, region.Bounds);
                // In a standalone prompt or form the control takes the pointer inside its area; an app routes it through focus.
                PointerTargets.RecordRegion(region.Bounds, input => HandleInput(input, context), null, CancelPointer,
                    "control:" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(PointerIdentity).ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (!Chrome) {
                    if (_chrome) {
                        int gutter = Math.Min(2, region.Width);
                        Region content = region.Sub(gutter, 0, region.Width - gutter, region.Height);
                        _contentBounds = content.Bounds;
                        RenderContent(content, context);
                        if (_focused && _enabled && MarksFocus) region.Write(0, 0, InteractiveGlyphs.For(context).Pointer, context.Style(ThemeToken.Focus));
                        if (_enabled) { DrawCaret(region.Buffer, context); }
                    } else RenderContent(region, context);
                    return;
                }
                string title = Label ?? Key;
                if (!_enabled) { title = PromptLabels.Format(PromptLabels.For(context.Profile.Language, context.Profile.Glyphs).Disabled, title); }
                else if (_focused) { title = InteractiveGlyphs.For(context).Pointer + " " + title; }
                int errorRows = string.IsNullOrEmpty(ValidationMessage) ? 0 : 1;
                Panel panel = new Panel(new Content(this), Markup.Escape(title)) {
                    Border = FrameBorder,
                    BorderRole = _focused && _enabled ? ThemeToken.Accent : ThemeToken.Border
                };
                panel.Render(region.Sub(0, 0, region.Width, Math.Max(0, region.Height - errorRows)), context);
                if (errorRows > 0 && region.Height > 0) {
                    region.Write(1, region.Height - 1, TextWrapper.Truncate(ChoicePane.Problem(ValidationMessage!, context), Math.Max(0, region.Width - 2), context.Ellipsis));
                }
                if (!_enabled) {
                    for (int y = 0; y < region.Height; y++) {
                        for (int x = 0; x < region.Width; x++) {
                            int px = region.Bounds.X + x;
                            int py = region.Bounds.Y + y;
                            Cell cell = region.Buffer[px, py];
                            region.Buffer.SetStyle(px, py, cell.Style.WithColor(context.Style(ThemeToken.Muted).Color).With(TextDecoration.Dim));
                        }
                    }
                } else { DrawCaret(region.Buffer, context); }
            }
        }

        private void DrawCaret(CellBuffer buffer, RenderContext context) {
            if (!_focused || !(CurrentCaret is Caret caret) || caret.X < _contentBounds.X || caret.X >= _contentBounds.Right || caret.Y < _contentBounds.Y || caret.Y >= _contentBounds.Bottom) { return; }
            Cell cell = buffer[caret.X, caret.Y];
            if (context.HasColor) { buffer.SetStyle(caret.X, caret.Y, cell.Style.With(TextDecoration.Reverse)); }
            else { DrawPlainCaret(buffer, caret, cell.Style); }
        }

        // Publishes, on the input thread, a value that drawing changed. True when consumers were told.
        internal virtual bool CommitLayoutValue() => false;

        private protected void Notify(object? before, object? after) {
            if (!ValuesEqual(before, after)) {
                AppValueChangedEventArgs change = new AppValueChangedEventArgs(Key, before, after);
                ValueCommitted?.Invoke(change);
                Changed?.Invoke(this, change);
            }
        }

        internal static bool ValuesEqual(object? left, object? right) {
            if (ReferenceEquals(left, right)) { return true; }
            if (left is IEnumerable a && right is IEnumerable b && !(left is string) && !(right is string)) {
                IEnumerator x = a.GetEnumerator();
                IEnumerator y = b.GetEnumerator();
                try {
                    while (x.MoveNext()) { if (!y.MoveNext() || !Equals(x.Current, y.Current)) { return false; } }
                    return !y.MoveNext();
                } finally { (x as IDisposable)?.Dispose(); (y as IDisposable)?.Dispose(); }
            }
            return Equals(left, right);
        }

        internal void Invalidate() => Invalidated?.Invoke();

        private void DrawPlainCaret(CellBuffer buffer, Caret caret, Style style) {
            // Insert the marker into a snapshot so a wide grapheme is never split by an in-place shift.
            int width = _contentBounds.Right - caret.X;
            if (width <= 0) { return; }
            Cell[] tail = new Cell[width];
            for (int x = 0; x < width; x++) { tail[x] = buffer[caret.X + x, caret.Y]; }
            for (int x = 0; x < width; x++) { buffer.Set(caret.X + x, caret.Y, " ", style); }
            buffer.Set(caret.X, caret.Y, "|", style);
            for (int x = 0; x < width; x++) {
                Cell cell = tail[x];
                if (!cell.IsContinuation && x + 1 + cell.Width <= width) { buffer.Set(caret.X + x + 1, caret.Y, cell.Glyph, cell.Style, cell.Width); }
            }
        }

        private sealed class Content : IWidget {
            private readonly InputControl _owner;
            internal Content(InputControl owner) { _owner = owner; }
            public Size Measure(Constraints constraints, RenderContext context) => _owner.MeasureContent(constraints, context);
            public void Render(Region region, RenderContext context) { _owner._contentBounds = region.Bounds; _owner.RenderContent(region, context); }
        }
    }
}
