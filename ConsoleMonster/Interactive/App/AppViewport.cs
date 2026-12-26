using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;

namespace ConsoleMonster.Interactive {
    /// <summary>Keeps focused inputs visible when a stacked application exceeds the terminal height.</summary>
    internal sealed class AppViewport : IContainer {
        private readonly object _gate = new object();
        private readonly IWidget _content;
        private readonly FocusManager _focus;
        private readonly int _reservedRows;
        private int _scroll;
        // Pointer targets recorded before this viewport; a content pass drawn again replaces its own.
        private int _mark;
        private Rect _bounds;
        private InputControl? _lastFocus;
        private bool _revealRequested = true;
        private Size _lastSize;
        private readonly InputArrangement _arrangement = new InputArrangement();
        [ThreadStatic] private static int? _frameVersion;

        /// <summary>For the view left in the scrollback: nothing in it has the focus any more.</summary>
        internal void Unfocus() {
            _unfocused = true;
            foreach (InputControl control in _focus.Controls) { control.Focused = false; }
        }
        private bool _unfocused;

        /// <summary>An inline area can be taller than its content, to make room for an open list or dialog; the content does not stretch into it.</summary>
        internal bool KeepsContentHeight { get; set; }

        internal AppViewport(IWidget content, FocusManager focus, int reservedRows = 0, AppState? state = null) { _content = content; _focus = focus; _reservedRows = reservedRows; _arrangement.State = state; }
        public IReadOnlyList<IWidget> Children => new[] { _content };

        public Size Measure(Constraints constraints, RenderContext context) {
            lock (_gate) {
                using IDisposable state = _arrangement.StateScope();
                ConstrainInputs(constraints.MaxHeight);
                Size natural = _content.Measure(new Constraints(constraints.MaxWidth), context);
                return new Size(natural.Width, Math.Min(natural.Height, constraints.MaxHeight));
            }
        }

        public void Render(Region region, RenderContext context) {
            lock (_gate) {
                using IDisposable state = _arrangement.StateScope();
                _bounds = region.Bounds;
                _mark = PointerTargets.Mark();
                if (region.Width == 0 || region.Height == 0) { return; }
                ConstrainInputs(region.Height);
                int natural = _content.Measure(new Constraints(region.Width), context).Height;
                if (KeepsContentHeight && natural < region.Height) {
                    region = region.Sub(0, 0, region.Width, Math.Max(1, natural));
                    _bounds = region.Bounds;
                }
                int height = Math.Max(region.Height, natural);
                int arrangedAt = _frameVersion ?? _focus.Version;
                _frameVersion = null;
                if (natural > region.Height && RenderShrunk(region, context, natural, arrangedAt)) { return; }
                CellBuffer canvas = new CellBuffer(region.Width, height);
                _arrangement.Focused = _unfocused ? null : _focus.Current;
                using (_arrangement.Begin(region.Bounds.X, region.Bounds.Y - _scroll, region.Bounds)) { PointerTargets.Rewind(_mark); _content.Render(new Region(canvas), context); }
                InputControl? beforeFocus = _focus.Current;
                _focus.SetMounted(_arrangement.Mounted, arrangedAt);
                int before = _scroll;
                Rect? focused = _arrangement.FocusBounds;
                bool reveal = _revealRequested || _focus.Current != _lastFocus || _lastSize.Width != region.Width || _lastSize.Height != region.Height;
                _lastFocus = _focus.Current; _lastSize = new Size(region.Width, region.Height); _revealRequested = false;
                if (reveal && focused.HasValue) {
                    if (focused.Value.Y < region.Bounds.Y) { _scroll += focused.Value.Y - region.Bounds.Y; }
                    else if (focused.Value.Bottom > region.Bounds.Bottom) { _scroll += focused.Value.Bottom - region.Bounds.Bottom; }
                }
                _scroll = Math.Max(0, Math.Min(_scroll, height - region.Height));
                if (before != _scroll || beforeFocus != _focus.Current) {
                    canvas = new CellBuffer(region.Width, height);
                    _arrangement.Focused = _unfocused ? null : _focus.Current;
                    using (_arrangement.Begin(region.Bounds.X, region.Bounds.Y - _scroll, region.Bounds)) { PointerTargets.Rewind(_mark); _content.Render(new Region(canvas), context); }
                }
                region.Buffer.Blit(canvas, 0, _scroll, region.Width, region.Height, region.Bounds.X, region.Bounds.Y);
            }
        }

        // Content taller than the viewport first gets the viewport's height: rows shrink from the last one and panels keep
        // their borders around less content. That is kept when every input a scrolled frame would show still gets its
        // rows (at least its border and one line); otherwise the content keeps its height and scrolls to the focused input.
        private bool RenderShrunk(Region region, RenderContext context, int natural, int arrangedAt) {
            CellBuffer full = new CellBuffer(region.Width, natural);
            _arrangement.Focused = _unfocused ? null : _focus.Current;
            using (LayoutNotes.Pause())
            using (Widgets.ScrollView.Probing())
            using (_arrangement.Begin(region.Bounds.X, region.Bounds.Y, region.Bounds)) { PointerTargets.Rewind(_mark); _content.Render(new Region(full), context); }
            Dictionary<InputControl, int> wanted = _arrangement.Heights();
            CellBuffer fit = new CellBuffer(region.Width, region.Height);
            // The fit is a probe too until it is accepted: a rejected fit must not move a nested scroll view.
            using (Widgets.ScrollView.Probing())
            using (_arrangement.Begin(region.Bounds.X, region.Bounds.Y, region.Bounds)) { PointerTargets.Rewind(_mark); _content.Render(new Region(fit), context); }
            Dictionary<InputControl, int> got = _arrangement.Heights();
            HashSet<InputControl> inputs = new HashSet<InputControl>(_focus.Controls);
            foreach (KeyValuePair<InputControl, int> input in wanted) {
                if (!inputs.Contains(input.Key)) { continue; }
                if (!got.TryGetValue(input.Key, out int rows) || rows < Math.Min(input.Value, 3)) { return false; }
            }
            _focus.SetMounted(_arrangement.Mounted, arrangedAt);
            // Accepted: drawn once more for real, so scroll views keep this frame's state (and focus the reconciled input).
            fit = new CellBuffer(region.Width, region.Height);
            _arrangement.Focused = _unfocused ? null : _focus.Current;
            using (_arrangement.Begin(region.Bounds.X, region.Bounds.Y, region.Bounds)) { PointerTargets.Rewind(_mark); _content.Render(new Region(fit), context); }
            _scroll = 0;
            region.Buffer.Blit(fit, 0, 0, region.Width, region.Height, region.Bounds.X, region.Bounds.Y);
            return true;
        }

        internal bool FocusAt(int column, int row) {
            lock (_gate) {
                if (column < _bounds.X || column >= _bounds.Right || row < _bounds.Y || row >= _bounds.Bottom) { return false; }
                return _arrangement.FocusAt(_focus, column, row);
            }
        }

        internal Input.InputEvent TranslatePointer(InputControl control, Input.InputEvent input) {
            lock (_gate) { return _arrangement.Translate(control, input); }
        }

        internal bool Scroll(Input.InputEvent input) {
            lock (_gate) {
                if (_arrangement.ScrollAt(input)) { return true; }
                return false;
            }
        }
        internal bool ScrollBy(int rows) { lock (_gate) { return _arrangement.ScrollBy(rows); } }
        internal InputArrangement.ScrollbarDrag? ScrollbarAt(Input.InputEvent input) { lock (_gate) { return _arrangement.ScrollbarAt(input); } }
        internal Rect? FrameBounds(InputControl control) { lock (_gate) { return _arrangement.BoundsOf(control); } }
        // The overlay passes the focus version its snapshot was published with, so a frame drawing an older snapshot than
        // the current focus can never reconcile focus against the inputs it shows.
        internal void BeginFrame(int? focusVersion) => _frameVersion = focusVersion ?? _focus.Version;
        internal InputArrangement.Popup[] Popups() { lock (_gate) { return new List<InputArrangement.Popup>(_arrangement.Popups).ToArray(); } }
        internal bool HandleContainerInput(Input.InputEvent input) { lock (_gate) { return _arrangement.HandleContainerInput(input, _focus.Current); } }

        internal void RevealFocus() {
            lock (_gate) { _revealRequested = true; RevealNested(_content); }
        }
        private static void RevealNested(IWidget widget) {
            if (widget is Widgets.ScrollView scroll) { scroll.RevealFocus(); }
            if (widget is IContainer container) { foreach (IWidget child in container.Children) { RevealNested(child); } }
        }
        internal void Reset() { lock (_gate) { ConstrainInputs(Constraints.Unbounded); } }

        private static void ConstrainScrollViews(IWidget content, int height) {
            if (content is Widgets.ScrollView scroll) { scroll.ViewportHeight = height; }
            if (content is IContainer container) { foreach (IWidget child in container.Children) { ConstrainScrollViews(child, height); } }
        }

        private void ConstrainInputs(int height) {
            int contentHeight = height == Constraints.Unbounded ? height : Math.Max(1, height - _reservedRows);
            foreach (InputControl control in _focus.Controls) { control.ViewportHeight = contentHeight; }
            ConstrainScrollViews(_content, contentHeight);
        }
    }
}
