using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Highlighting;
using ConsoleMonster.Input;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Interactive {
    /// <summary>What the margin of a <see cref="SourceView"/> shows beside a line.</summary>
    internal enum SourceMark {
        /// <summary>Nothing.</summary>
        None,
        /// <summary>A breakpoint.</summary>
        Breakpoint,
        /// <summary>A breakpoint with a condition.</summary>
        Conditional,
        /// <summary>A breakpoint that is turned off.</summary>
        Disabled
    }

    /// <summary>
    /// Read-only source code in an app: highlighted lines with numbers, a movable cursor line, a margin of marks and the line
    /// a program is on. Lines are one-based, as editors and PowerShell count them. / finds text.
    /// </summary>
    internal sealed class SourceView : InputControl {
        private const int ContextRows = 3;
        private readonly CollectionFind _find = new CollectionFind { Enabled = true };
        private readonly Dictionary<int, SourceMark> _marks = new Dictionary<int, SourceMark>();
        private string _text = string.Empty;
        private string[] _lines = { string.Empty };
        private ITextHighlighter? _highlighter;
        private List<StyledLine>? _styled;
        private RenderContext? _styledFor;
        private int _cursor = 1;
        private int _current;
        private int _top = 1;
        private int _offset;
        private int _rows = 1;
        private int _codeWidth;
        private bool _reveal;
        private Rect _body;

        internal SourceView(string key) : base(key, false) { }

        /// <summary>Raised when the margin beside a line is clicked, with the line number.</summary>
        internal event Action<int>? MarginClicked;

        /// <summary>The line the keyboard is on.</summary>
        internal int SelectedLine {
            get => Read(() => _cursor);
            set => Change(() => { _cursor = Clamp(value); _reveal = true; });
        }

        /// <summary>The line the program is on, or zero when it is not in this source.</summary>
        internal int CurrentLine => Read(() => _current);

        /// <summary>The role that colours the current line's marker: Warn while paused, Fail on an error.</summary>
        internal ThemeToken CurrentRole { get; set; } = ThemeToken.Warn;

        internal int LineCount => Read(() => _lines.Length);

        /// <summary>Shows a source. The same text keeps its highlighting and scroll position.</summary>
        internal void SetSource(string text, ITextHighlighter? highlighter) => Change(() => {
            text = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
            if (text == _text && ReferenceEquals(highlighter, _highlighter)) { return; }
            _text = text;
            _lines = text.Split('\n');
            _highlighter = highlighter;
            _styled = null;
            _current = 0; _cursor = 1; _top = 1; _offset = 0;
            _find.Discard();
        });

        /// <summary>Marks the line the program is on, moves the cursor there and brings it into view; zero removes the marker.</summary>
        internal void SetCurrent(int line) => Change(() => {
            _current = line <= 0 ? 0 : Clamp(line);
            if (_current > 0) { _cursor = _current; _reveal = true; }
        });

        internal void SetMarks(IEnumerable<KeyValuePair<int, SourceMark>> marks) => Change(() => {
            _marks.Clear();
            foreach (KeyValuePair<int, SourceMark> mark in marks) { _marks[mark.Key] = mark.Value; }
        });

        private int Clamp(int line) => Math.Max(1, Math.Min(_lines.Length, line));

        /// <inheritdoc />
        protected override object? ReadValueCore() => _cursor;

        private bool Matches(int index, string query) => FindBar.Contains(_lines[index], query);

        /// <inheritdoc />
        protected override bool HandleInputCore(InputEvent input, RenderContext context) {
            if (_find.Handle(input, _lines.Length, _cursor - 1, Matches, index => Move(index + 1), typeAhead: false)) { return true; }
            if (_find.Open) { return false; }
            if (input.Is(ConsoleKey.UpArrow)) { Move(_cursor - 1); }
            else if (input.Is(ConsoleKey.DownArrow)) { Move(_cursor + 1); }
            else if (input.Is(ConsoleKey.PageUp)) { Move(_cursor - Math.Max(1, _rows - 1)); }
            else if (input.Is(ConsoleKey.PageDown)) { Move(_cursor + Math.Max(1, _rows - 1)); }
            else if (input.Is(ConsoleKey.Home)) { Move(1); _offset = 0; }
            else if (input.Is(ConsoleKey.End)) { Move(_lines.Length); }
            else if (input.Is(ConsoleKey.LeftArrow)) { _offset = Math.Max(0, _offset - 4); }
            else if (input.Is(ConsoleKey.RightArrow)) { _offset = Math.Min(Math.Max(0, LongestLine(context) - _codeWidth), _offset + 4); }
            else { return false; }
            return true;
        }

        // As drawn: tabs are wider there than in the text.
        private int LongestLine(RenderContext context) {
            int longest = 0;
            List<StyledLine> styled = Styled(context);
            for (int i = _top - 1; i < _top - 1 + _rows && i < styled.Count; i++) { longest = Math.Max(longest, styled[i].Width); }
            return longest;
        }

        private void Move(int line) { _cursor = Clamp(line); _reveal = true; }

        internal override void CloseFindCore() => _find.Close();
        internal override bool TakesEditingKey(KeyChord chord) => Read(() => _find.TakesEditingKey(chord));

        internal override bool Takes(KeyChord chord, RenderContext context) => Read(() => {
            if (_find.Takes(chord, typeAhead: false)) { return true; }
            if (chord.Modifiers != KeyModifiers.None || chord.IsCharacter) { return false; }
            switch (chord.Key) {
                case ConsoleKey.UpArrow: case ConsoleKey.DownArrow: case ConsoleKey.PageUp: case ConsoleKey.PageDown:
                case ConsoleKey.Home: case ConsoleKey.End: case ConsoleKey.LeftArrow: case ConsoleKey.RightArrow:
                    return true;
            }
            return false;
        });

        internal override void AddOwnKeys(List<KeyBinding> keys, RenderContext context) =>
            Read(() => _find.AddKeys(keys, PromptLabels.For(context.Profile.Language, context.Profile.Glyphs), typeAhead: false));

        /// <inheritdoc />
        protected override bool HandlePointerCore(InputEvent input, RenderContext context) {
            if (input.Column < _body.X || input.Column >= _body.Right || input.Row < _body.Y || input.Row >= _body.Bottom) { return false; }
            if (input.MouseAction == MouseAction.Wheel) {
                _top = Math.Max(1, Math.Min(LastTop(), _top - Math.Sign(input.WheelDelta) * 3));
                return true;
            }
            int line = _top + input.Row - _body.Y;
            if (input.MouseAction != MouseAction.Down || input.MouseButton != 1 || line > _lines.Length) { return false; }
            _cursor = line;
            if (input.Column < _body.X + 2) { MarginClicked?.Invoke(line); }
            return true;
        }

        private int LastTop() => Math.Max(1, _lines.Length - _rows + 1);

        /// <inheritdoc />
        protected override Size MeasureContent(Constraints constraints, RenderContext context) =>
            new Size(constraints.MaxWidth, Math.Min(constraints.MaxHeight, _lines.Length));

        /// <inheritdoc />
        protected override void RenderContent(Region region, RenderContext context) {
            if (region.Width <= 0 || region.Height <= 0) { return; }
            if (_find.Open) { _find.Refresh(_lines.Length, _cursor - 1, Matches); }
            region = _find.ReserveRow(region, context, Focused);
            _body = region.Bounds;
            Scroll(region.Height);
            List<StyledLine> styled = Styled(context);
            bool ascii = context.Glyphs.Tier == GlyphTier.Ascii;
            int digits = Math.Max(2, _lines.Length.ToString(CultureInfo.InvariantCulture).Length);
            Style muted = context.Style(ThemeToken.Muted);
            // Pointer, mark, line number, arrow, code. A narrow pane gives up the number first.
            int code = 2 + digits + 1 + 2;
            bool numbers = region.Width >= code + 8;
            if (!numbers) { code = 4; }
            _codeWidth = Math.Max(1, region.Width - code);
            for (int row = 0; row < region.Height && _top + row <= _lines.Length; row++) {
                int line = _top + row;
                bool current = line == _current;
                bool cursor = line == _cursor && Focused && Enabled;
                Style arrow = context.Style(CurrentRole).With(TextDecoration.Bold);
                Style background = context.Style(cursor ? ThemeToken.Focus : ThemeToken.SurfaceAccent);
                bool filled = (current || cursor) && !background.BackgroundColor.IsDefault;
                if (filled) { region.Fill(0, row, region.Width, 1, " ", Style.Plain.WithBackgroundColor(background.BackgroundColor)); }
                Style On(Style style) => filled ? style.WithBackgroundColor(background.BackgroundColor) : style;
                if (cursor) { region.Write(0, row, InteractiveGlyphs.For(context).Pointer, On(context.Style(ThemeToken.Focus))); }
                if (_marks.TryGetValue(line, out SourceMark mark) && region.Width > 1) {
                    region.Write(1, row, MarkGlyph(mark, context.Glyphs.Tier), On(context.Style(mark == SourceMark.Disabled ? ThemeToken.Muted : ThemeToken.Fail)));
                }
                if (numbers) { region.Write(2, row, line.ToString(CultureInfo.InvariantCulture).PadLeft(digits), On(current ? arrow : muted)); }
                if (current && region.Width >= code) { region.Write(code - 2, row, ascii ? "=>" : context.Glyphs.Tier == GlyphTier.Full ? "▶" : "►", On(arrow)); }
                if (line <= styled.Count) { WriteCode(region, code, row, styled[line - 1], On, context); }
            }
        }

        internal static string MarkGlyph(SourceMark mark, GlyphTier tier) {
            switch (mark) {
                case SourceMark.Breakpoint: return tier == GlyphTier.Ascii ? "*" : "●";
                case SourceMark.Conditional: return tier == GlyphTier.Ascii ? "?" : tier == GlyphTier.Full ? "◆" : "♦";
                case SourceMark.Disabled: return tier == GlyphTier.Ascii ? "o" : "○";
                default: return " ";
            }
        }

        private void WriteCode(Region region, int left, int row, StyledLine line, Func<Style, Style> on, RenderContext context) {
            int width = region.Width - left;
            if (width <= 0) { return; }
            if (_offset == 0) {
                List<TextSpan> spans = new List<TextSpan>();
                foreach (TextSpan span in TextWrapper.Truncate(line, width, context.Ellipsis)) { spans.Add(new TextSpan(span.Text, on(span.Style))); }
                region.Write(left, row, new StyledLine(spans));
                return;
            }
            int column = -_offset;
            foreach (TextSpan span in line) {
                foreach (TextCell cell in DisplayWidth.Cells(span.Text)) {
                    if (column >= 0 && column + cell.Width <= width) { region.Put(left + column, row, cell.Glyph, on(span.Style), cell.Width); }
                    column += cell.Width;
                }
            }
        }

        private void Scroll(int rows) {
            bool resized = rows != _rows;
            _rows = rows;
            if (_reveal || resized) {
                // Keep a few lines visible around the cursor, so the lines about to run are in view while stepping.
                int margin = Math.Min(ContextRows, Math.Max(0, (rows - 1) / 2));
                if (_cursor < _top || _cursor >= _top + rows) { _top = _cursor - rows / 3; }
                else if (_cursor < _top + margin) { _top = _cursor - margin; }
                else if (_cursor > _top + rows - 1 - margin) { _top = _cursor - rows + 1 + margin; }
                _reveal = false;
            }
            _top = Math.Max(1, Math.Min(LastTop(), _top));
        }

        private List<StyledLine> Styled(RenderContext context) {
            if (_styled == null || !ReferenceEquals(_styledFor?.Theme, context.Theme) || _styledFor!.Depth != context.Depth || _styledFor.Glyphs.Tier != context.Glyphs.Tier) {
                _styled = HighlightStyles.ToLines(_text, _highlighter, context);
                _styledFor = context;
            }
            return _styled;
        }
    }
}
