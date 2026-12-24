using System;
using System.Collections.Generic;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Highlighting;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Rendering {
    /// <summary>Finds visible URL/path tokens in literal log and markup rows using the existing smart tokenizer.</summary>
    internal static class HyperlinkText {
        // Longer lines are data, not prose with an address to click.
        private const int MaxAttachLength = 8192;
        private static readonly SmartHighlighter Tokens = new SmartHighlighter();

        /// <summary>
        /// Puts the target of every address in a line on its spans. Used before a line is wrapped or shortened, because an
        /// address read back from the pieces would lead somewhere else.
        /// </summary>
        internal static StyledLine Attach(StyledLine line, string text) {
            if (text.Length > MaxAttachLength || (text.IndexOf('/') < 0 && text.IndexOf('\\') < 0 && text.IndexOf('@') < 0)) {
                return line;
            }
            // The same delimiters as in Find; the replacement keeps every position.
            string source = text.Replace('│', ' ').Replace('┃', ' ').Replace('║', ' ');
            List<KeyValuePair<HighlightToken, string>>? links = null;
            foreach (HighlightToken token in Tokens.Tokenize(source)) {
                string? target = Target(token, source, GlyphTier.Full);
                if (target != null) {
                    (links ??= new List<KeyValuePair<HighlightToken, string>>()).Add(new KeyValuePair<HighlightToken, string>(token, target));
                }
            }
            if (links == null) {
                return line;
            }
            List<TextSpan> spans = new List<TextSpan>();
            int offset = 0;
            foreach (TextSpan span in line) {
                int end = offset + span.Text.Length;
                int position = offset;
                foreach (KeyValuePair<HighlightToken, string> link in links) {
                    int left = Math.Max(position, link.Key.Start);
                    int right = Math.Min(end, link.Key.Start + link.Key.Length);
                    if (right <= left || span.Style.Link != null) {
                        continue;
                    }
                    if (left > position) {
                        spans.Add(new TextSpan(text.Substring(position, left - position), span.Style));
                    }
                    spans.Add(new TextSpan(text.Substring(left, right - left), span.Style.WithDetectedLink(link.Value)));
                    position = right;
                }
                if (position < end) {
                    spans.Add(new TextSpan(text.Substring(position, end - position), span.Style));
                }
                offset = end;
            }
            return new StyledLine(spans);
        }

        // Null for a token that is not an address, or one that was shortened: the rest of its address is unknown.
        private static string? Target(HighlightToken token, string text, GlyphTier tier) {
            if (token.Role != HighlightRole.Link && token.Role != HighlightRole.Identifier) {
                return null;
            }
            int end = token.Start + token.Length;
            if (text.IndexOf(TextWrapper.Ellipsis, token.Start, token.Length, StringComparison.Ordinal) >= 0
                || string.CompareOrdinal(text, end, TextWrapper.Ellipsis, 0, 1) == 0
                || (tier == GlyphTier.Ascii && (string.CompareOrdinal(text, end, "...", 0, 3) == 0 || text.IndexOf("...", token.Start, token.Length, StringComparison.Ordinal) >= 0))) {
                return null;
            }
            return HyperlinkTarget.From(token.Link ?? text.Substring(token.Start, token.Length));
        }

        /// <summary>Maps terminal columns to targets, so wide glyphs and partial frame updates retain the correct link.</summary>
        internal static string?[] Find(CellBuffer buffer, int row) {
            StringBuilder text = new StringBuilder();
            List<int> columns = new List<int>();
            for (int x = 0; x < buffer.Width; x++) {
                Cell cell = buffer[x, row];
                if (cell.IsContinuation) {
                    continue;
                }
                // Table borders delimit values, just like spaces; they must never become part of a file or URL target.
                string glyph = cell.Glyph == "│" || cell.Glyph == "┃" || cell.Glyph == "║" ? " " : cell.Glyph;
                text.Append(glyph);
                for (int i = 0; i < glyph.Length; i++) {
                    columns.Add(x);
                }
            }
            string source = text.ToString();
            string?[] targets = new string?[buffer.Width];
            foreach (HighlightToken token in Tokens.Tokenize(source)) {
                string? target = Target(token, source, buffer.GlyphTier);
                if (target == null) {
                    continue;
                }
                for (int i = token.Start; i < token.Start + token.Length; i++) {
                    targets[columns[i]] = target;
                }
            }
            return targets;
        }
    }
}
