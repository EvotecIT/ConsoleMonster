using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Rendering {
    /// <summary>Shared encoding of cell runs into text with SGR changes, used by every output.</summary>
    internal static class CellEncoder {
        /// <summary>Encodes a direct styled line with the same link policy as widget frames and live redraws.</summary>
        internal static void AppendStyled(StringBuilder sb, StyledLine line, ColorDepth depth, bool hyperlinks, TerminalProfile? profile = null) {
            using (Glyphs.SymbolFallback.KeepCodePageText(profile)) {
                AppendStyledText(sb, line, depth, hyperlinks, profile);
            }
        }

        private static void AppendStyledText(StringBuilder sb, StyledLine line, ColorDepth depth, bool hyperlinks, TerminalProfile? profile) {
            if (!hyperlinks) {
                foreach (TextSpan span in line) {
                    SgrEncoder.Append(sb, span.Style, depth, profile);
                    sb.Append(Glyphs.SymbolFallback.Constrain(TextSanitizer.Clean(span.Text), profile?.Glyphs ?? GlyphTier.Full));
                }
                return;
            }
            List<TextSpan> spans = new List<TextSpan>(line.Count);
            for (int i = 0; i < line.Count; i++) {
                spans.Add(new TextSpan(Glyphs.SymbolFallback.Constrain(TextSanitizer.Clean(line[i].Text), profile?.Glyphs ?? GlyphTier.Full), line[i].Style));
            }
            StyledLine clean = new StyledLine(spans);
            int width = clean.Width;
            CellBuffer buffer = new CellBuffer(width, 1);
            // Region owns segmentation across styled spans (combining marks, surrogate pairs and ZWJ sequences).
            new Region(buffer).Write(0, 0, clean);
            Style? current = null;
            AppendRun(sb, buffer, 0, 0, width, depth, ref current, hyperlinks: true, profile: profile);
        }

        /// <summary>
        /// Appends cells <paramref name="start"/>..<paramref name="endExclusive"/> of a row, emitting SGR only when the
        /// style changes. <paramref name="current"/> tracks the active style across calls; <c>null</c> means unknown.
        /// </summary>
        /// <remarks>
        /// With <paramref name="anchor"/> (VT outputs), every cell that follows a glyph whose terminal width cannot be
        /// trusted (emoji, ZWJ sequences, flags, CJK, East Asian Ambiguous symbols) is placed with an absolute column move
        /// (<c>CHA</c>), and an untrusted wide glyph is written over two blanks. If the terminal draws such a glyph wider or
        /// narrower than measured, only that glyph's own cells are affected; the rest of the row stays in its columns.
        /// With <paramref name="document"/>, an address that was cut or wrapped gets no link: its target would say more than the text.
        /// </remarks>
        public static void AppendRun(StringBuilder sb, CellBuffer buffer, int y, int start, int endExclusive, ColorDepth depth, ref Style? current, bool anchor = false, bool hyperlinks = false, TerminalProfile? profile = null, bool document = false) {
            using (Glyphs.SymbolFallback.KeepCodePageText(profile)) {
                AppendCells(sb, buffer, y, start, endExclusive, depth, ref current, anchor, hyperlinks, profile, document);
            }
        }

        private static void AppendCells(StringBuilder sb, CellBuffer buffer, int y, int start, int endExclusive, ColorDepth depth, ref Style? current, bool anchor, bool hyperlinks, TerminalProfile? profile, bool document) {
            bool drifting = false;
            string? link = null;
            string? raw = null;
            bool rawPart = false;
            string? target = null;
            string?[]? detected = hyperlinks ? HyperlinkText.Find(buffer, y) : null;
            for (int x = start; x < endExclusive; x++) {
                Cell cell = buffer[x, y];
                if (cell.IsContinuation) {
                    continue;
                }
                // Terminal file links are allowed; document exporters keep their separate web/mail scheme policy.
                string? address = cell.Style.Link ?? detected?[x];
                // A file made for sharing links a detected address only where the row shows all of it.
                bool part = cell.Style.LinkIsDetected && !string.Equals(address, detected?[x], StringComparison.Ordinal);
                if (document && part) { address = null; }
                if (hyperlinks && (!ReferenceEquals(raw, address) || part != rawPart)) {
                    raw = address;
                    rawPart = part;
                    target = HyperlinkTarget.IsSafe(raw) ? raw : HyperlinkTarget.From(raw);
                    if (profile != null && profile.Glyphs != GlyphTier.Full) { target = HyperlinkTarget.ToAscii(target); }
                    if (target != null) { target = (part ? HyperlinkTarget.PartParameter : string.Empty) + ";" + target; }
                }
                if (hyperlinks && !string.Equals(link, target, StringComparison.Ordinal)) {
                    // OSC 8: open (or close, with an empty target) a hyperlink around the following cells.
                    sb.Append('\u001b').Append("]8;").Append(target ?? ";").Append('\u001b').Append('\\');
                    link = target;
                }
                if (depth != ColorDepth.None && (!current.HasValue || !current.Value.Equals(cell.Style))) {
                    SgrEncoder.Append(sb, cell.Style, depth, profile);
                    current = cell.Style;
                }
                bool trusted = !anchor || GlyphTrust.IsTrusted(cell.Glyph);
                if (drifting) {
                    AppendColumn(sb, x);
                    drifting = false;
                }
                if (cell.Width == 2 && x + 1 >= endExclusive) {
                    sb.Append(' ');
                    continue;
                }
                if (!trusted && cell.Width == 2) {
                    // Blank both cells first: a terminal that draws the glyph one cell wide leaves a blank, not stale text.
                    sb.Append("  ");
                    AppendColumn(sb, x);
                }
                sb.Append(Glyphs.SymbolFallback.Constrain(cell.Glyph, profile?.Glyphs ?? GlyphTier.Full));
                drifting = !trusted;
            }
            if (link != null) {
                sb.Append('\u001b').Append("]8;;").Append('\u001b').Append('\\');
            }
        }

        /// <summary>Returns the exclusive end of the meaningful content in a row (trailing plain blanks trimmed).</summary>
        public static int ContentEnd(CellBuffer buffer, int y, ColorDepth depth) {
            for (int x = buffer.Width - 1; x >= 0; x--) {
                Cell cell = buffer[x, y];
                if (cell.IsContinuation) {
                    return x + 1;
                }
                if (cell.Glyph != " ") {
                    return x + 1;
                }
                if (depth != ColorDepth.None && (!cell.Style.BackgroundColor.IsDefault || (cell.Style.Decoration & (TextDecoration.Underline | TextDecoration.Reverse | TextDecoration.Strikethrough)) != 0)) {
                    return x + 1;
                }
            }
            return 0;
        }

        // CHA: cursor to an absolute column on the current row (1-based). Works for live frames and print-once lines alike.
        private static void AppendColumn(StringBuilder sb, int x) {
            sb.Append('\u001b').Append('[').Append((x + 1).ToString(CultureInfo.InvariantCulture)).Append('G');
        }
    }
}
