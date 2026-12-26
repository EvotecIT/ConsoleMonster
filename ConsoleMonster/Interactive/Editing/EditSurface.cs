using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Highlighting;
using ConsoleMonster.Input;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Interactive.Editing {
    /// <summary>
    /// Draws an <see cref="EditBuffer"/>. <see cref="TextArea"/> owns wrapping, caret, selection, scrolling and pointer hit
    /// testing; this adds line numbers, token colours, tabs and search matches on its visible rows.
    /// </summary>
    internal sealed class EditSurface {
        private readonly EditBuffer _buffer;
        private readonly FindBar _find;
        private ITextHighlighter? _syntax;
        private string? _source;
        private IReadOnlyList<HighlightToken> _tokens = Array.Empty<HighlightToken>();

        internal EditSurface(EditBuffer buffer, CaretSlot caret, FindBar find) {
            _buffer = buffer;
            _find = find;
            Input = new TextArea(buffer.Editor, caret);
        }

        internal TextArea Input { get; }

        private bool _complete;

        internal bool LineNumbers { get; set; }

        internal ITextHighlighter? Syntax {
            get => _syntax;
            set {
                if (ReferenceEquals(_syntax, value)) { return; }
                _syntax = value;
                _source = null;
                _tokens = Array.Empty<HighlightToken>();
            }
        }

        /// <summary>Scrolls by rows; the caret follows only when it would leave the view.</summary>
        internal void Scroll(int rows) {
            TextAreaEditor editor = _buffer.Editor;
            // The text can have changed since the last frame.
            editor.Relayout();
            int shown = editor.PageRows + 1;
            int top = Math.Max(0, Math.Min(editor.Rows.Count - shown, Input.ScrollRow + rows));
            Input.ScrollRow = top;
            int caret = editor.CaretRow;
            if (caret < top) { editor.MoveRows(top - caret); }
            else if (caret >= top + shown) { editor.MoveRows(top + shown - 1 - caret); }
        }

        internal void Draw(Region region, RenderContext context) {
            string text = _buffer.Text;
            int gutter = 0;
            if (LineNumbers) {
                gutter = Math.Max(3, _buffer.Editor.LineCount.ToString(CultureInfo.InvariantCulture).Length) + 1;
                // A narrow pane gives its columns to the text.
                if (region.Width < gutter + 12) { gutter = 0; }
            }
            Region area = gutter == 0 ? region : region.Sub(gutter, 0, region.Width - gutter, region.Height);
            _buffer.Editor.PageRows = Math.Max(1, region.Height - 1);
            Input.Draw(area, context);
            if (area.Width < 4 || area.Height < 1) { return; }
            if (gutter > 0) { DrawNumbers(region, gutter - 1, text, context); }
            if (_syntax != null && !ReferenceEquals(_source, text)) {
                _tokens = _syntax is RegexHighlighter rules ? rules.Update(text, _source, _tokens, ref _complete) : _syntax.Tokenize(text);
                _source = text;
            }
            IReadOnlyList<FindBar.Match> matches = _find.Matches;
            if (_tokens.Count == 0 && matches.Count == 0 && text.IndexOf('\t') < 0) { return; }

            TextAreaEditor editor = _buffer.Editor;
            string display = editor.Text;
            int first = Input.ScrollRow < editor.Rows.Count ? editor.Rows[Input.ScrollRow][0] : 0;
            int token = FirstEnding(_tokens.Count, i => _tokens[i].Start + _tokens[i].Length, first);
            int match = FirstEnding(matches.Count, i => matches[i].Start + matches[i].Length, first);
            for (int y = 0; y < area.Height && Input.ScrollRow + y < editor.Rows.Count; y++) {
                int[] range = editor.Rows[Input.ScrollRow + y];
                string line = display.Substring(range[0], range[1] - range[0]).TrimEnd('\n');
                int x = 2;
                foreach (TextCluster cluster in DisplayWidth.Clusters(line)) {
                    int offset = range[0] + cluster.Start;
                    int width = editor.ProjectedWidth(line.Substring(cluster.Start, cluster.Length));
                    if (text[offset] == '\t' && x < area.Width) {
                        area.Write(x, y, context.Glyphs.Get(Glyphs.Glyph.ArrowRight), context.HasColor ? Muted(area.Get(x, y).Style, context) : area.Get(x, y).Style, width);
                    }
                    while (token < _tokens.Count && _tokens[token].Start + _tokens[token].Length <= offset) { token++; }
                    while (match < matches.Count && matches[match].Start + matches[match].Length <= offset) { match++; }
                    if (token < _tokens.Count && _tokens[token].Start <= offset) {
                        Style style = HighlightStyles.For(_tokens[token].Role, context);
                        for (int cell = x; cell < Math.Min(area.Width, x + width); cell++) {
                            area.SetStyle(cell, y, area.Get(cell, y).Style.WithColor(style.Color).With(style.Decoration));
                        }
                    }
                    if (match < matches.Count && matches[match].Start <= offset) {
                        _find.HighlightCells(area, y, x, x + width, match == _find.Current, context);
                    }
                    x += width;
                }
            }
        }

        private static Style Muted(Style style, RenderContext context) => style.WithColor(context.Style(ThemeToken.Muted).Color);

        // The first span that ends after the first drawn character; everything before it is above the view.
        private static int FirstEnding(int count, Func<int, int> end, int offset) {
            int low = 0, high = count;
            while (low < high) {
                int middle = (low + high) / 2;
                if (end(middle) <= offset) { low = middle + 1; } else { high = middle; }
            }
            return low;
        }

        private void DrawNumbers(Region region, int digits, string text, RenderContext context) {
            List<int[]> rows = _buffer.Editor.Rows;
            _buffer.Position(out int current, out _);
            int line = 1;
            for (int y = 0; y < region.Height && Input.ScrollRow + y < rows.Count; y++) {
                int start = rows[Input.ScrollRow + y][0];
                if (y == 0) { for (int i = 0; i < start; i++) { if (text[i] == '\n') { line++; } } }
                // A wrapped row continues the line above it.
                if (start > 0 && text[start - 1] != '\n') { continue; }
                if (y > 0) { line++; }
                region.Write(0, y, line.ToString(CultureInfo.InvariantCulture).PadLeft(digits), context.Style(line == current ? ThemeToken.Accent : ThemeToken.Muted));
            }
        }
    }
}
