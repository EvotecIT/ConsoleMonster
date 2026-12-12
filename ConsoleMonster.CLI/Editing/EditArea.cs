using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Highlighting;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Text;

namespace ConsoleMonster.CLI.Editing {
    // Let TextArea own wrapping, caret, selection, scrolling and pointer hit testing.
    // Overlay token colours and search matches on its visible rows without adding links.
    internal sealed class EditArea : IWidget {
        private readonly EditBuffer _buffer;
        private readonly FindBar _find;
        private readonly ITextHighlighter? _syntax;
        private string? _source;
        private IReadOnlyList<HighlightToken> _tokens = Array.Empty<HighlightToken>();
        internal TextArea Input { get; }

        internal EditArea(EditBuffer buffer, CaretSlot caret, FindBar find, ITextHighlighter? syntax) {
            _buffer = buffer;
            _find = find;
            _syntax = syntax;
            Input = new TextArea(buffer.Editor, caret);
        }

        public Size Measure(Constraints constraints, RenderContext context) => Input.Measure(constraints, context);

        public void Render(Region region, RenderContext context) {
            Input.Render(region, context);
            if (region.Width < 4 || region.Height < 1) { return; }
            if (_syntax != null && !ReferenceEquals(_source, _buffer.Text)) {
                _source = _buffer.Text;
                _tokens = _syntax.Tokenize(_source);
            }
            var matches = _find.Matches;
            if (_tokens.Count == 0 && matches.Count == 0 && !_buffer.Text.Contains('\t')) { return; }

            TextAreaEditor editor = _buffer.Editor;
            string display = editor.Text;
            int token = 0, match = 0;
            for (int y = 0; y < region.Height && Input.ScrollRow + y < editor.Rows.Count; y++) {
                int[] range = editor.Rows[Input.ScrollRow + y];
                string line = display[range[0]..range[1]].TrimEnd('\n');
                int x = 2;
                foreach (TextCluster cluster in DisplayWidth.Clusters(line)) {
                    int offset = range[0] + cluster.Start;
                    int width = editor.ProjectedWidth(line.Substring(cluster.Start, cluster.Length));
                    if (_buffer.Text[offset] == '\t' && x < region.Width) {
                        region.Write(x, y, context.Glyphs.Get(Glyphs.Glyph.ArrowRight), region.Get(x, y).Style, width);
                    }
                    while (token < _tokens.Count && _tokens[token].Start + _tokens[token].Length <= offset) { token++; }
                    while (match < matches.Count && matches[match].Start + matches[match].Length <= offset) { match++; }
                    if (token < _tokens.Count && _tokens[token].Start <= offset) {
                        var style = HighlightStyles.For(_tokens[token].Role, context);
                        for (int cell = x; cell < Math.Min(region.Width, x + width); cell++) {
                            region.SetStyle(cell, y, region.Get(cell, y).Style.WithColor(style.Color).With(style.Decoration));
                        }
                    }
                    if (match < matches.Count && matches[match].Start <= offset) {
                        _find.HighlightCells(region, y, x, x + width, match == _find.Current, context);
                    }
                    x += width;
                }
            }
        }
    }
}
