using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Rendering;
using ConsoleMonster.Text;

namespace ConsoleMonster.Glyphs {
    public static partial class SymbolFallback {
        /// <summary>Enforces the destination repertoire even for caller text and custom drawing code.</summary>
        internal static string Constrain(string text, GlyphTier tier) {
            if (tier == GlyphTier.Full || string.IsNullOrEmpty(text)) return text;
            if (Kept(text, tier)) return text;
            // Colour codes in the data never show. Clean them as a whole, before their parts look like unknown characters.
            if (text.IndexOf('\u001B') >= 0 || text.IndexOf('\u009B') >= 0) text = TextSanitizer.Clean(text, preserveLineBreaks: true);
            var result = new StringBuilder(text.Length);
            foreach (TextCluster cluster in DisplayWidth.Clusters(text)) {
                string glyph = text.Substring(cluster.Start, cluster.Length);
                if (Kept(glyph, tier)) { result.Append(glyph); continue; }
                if (TryGet(glyph, tier, out string fallback)) { result.Append(Safe(fallback, tier)); continue; }
                if (KeptInUnicode(glyph, tier)) { result.Append(glyph); continue; }
                // Invisible format characters (a byte order mark, zero-width spaces and joiners) take no cell: drop them
                // rather than show a '?' for something the source never displayed.
                string visible = WithoutFormatCharacters(glyph);
                if (visible.Length == 0) continue;
                if (Kept(visible, tier)) { result.Append(visible); continue; }
                string plain = PlainForm(visible);
                if (Kept(plain, tier)) { result.Append(plain); continue; }
                if (tier != GlyphTier.Ascii) { result.Append("?"); continue; }
                // The plain form is accepted only for the cells it keeps; spelling it out in ASCII ("Æ" as "AE") would widen it.
                string ascii = Transliterate(plain);
                result.Append(plain != visible && DisplayWidth.Measure(ascii) != DisplayWidth.Measure(visible) ? Transliterate(visible) : ascii);
            }
            return result.ToString();
        }

        // A typographic variant reads as its plain form when the tier cannot show it: a non-breaking hyphen as a hyphen,
        // a thin or narrow no-break space as a space, a superscript digit as the digit. Compatibility normalisation supplies the plain
        // form; it is used only when it takes the same cells, so a layout measured with the original still lines up.
        private static string PlainForm(string glyph) {
            string plain;
            try { plain = glyph.Normalize(NormalizationForm.FormKC); }
            catch (System.ArgumentException) { return glyph; }
            // The non-breaking hyphen normalises to U+2010, which neither WGL4 nor ASCII holds; the figure dash has no
            // compatibility form at all. Both become a hyphen-minus, which takes one cell under every width profile.
            plain = plain.Replace('\u2010', '-').Replace('\u2011', '-').Replace('\u2012', '-');
            return DisplayWidth.Measure(plain) == DisplayWidth.Measure(glyph) ? plain : glyph;
        }

        private static string WithoutFormatCharacters(string glyph) {
            StringBuilder? kept = null;
            for (int i = 0; i < glyph.Length; i++) {
                bool format = glyph[i] != '\u00AD' && CharUnicodeInfo.GetUnicodeCategory(glyph[i]) == UnicodeCategory.Format; // a soft hyphen keeps its cell
                if (format && kept == null) kept = new StringBuilder(glyph, 0, i, glyph.Length);
                else if (!format) kept?.Append(glyph[i]);
            }
            return kept?.ToString() ?? glyph;
        }

        private static string Transliterate(string glyph) {
            string decomposed;
            try { decomposed = glyph.Normalize(NormalizationForm.FormD); }
            catch (System.ArgumentException) { return "?"; }
            var result = new StringBuilder(decomposed.Length);
            for (int i = 0; i < decomposed.Length; i++) {
                char c = decomposed[i];
                UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(decomposed, i);
                if (category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.SpacingCombiningMark || category == UnicodeCategory.EnclosingMark) continue;
                string? latin = c switch {
                    'ł' => "l", 'Ł' => "L", 'đ' => "d", 'Đ' => "D", 'ø' => "o", 'Ø' => "O", 'ß' => "ss",
                    'æ' => "ae", 'Æ' => "AE", 'œ' => "oe", 'Œ' => "OE", 'þ' => "th", 'Þ' => "TH", 'ð' => "d", 'Ð' => "D", '\u2012' => "-", '\u2013' => "-", _ => null
                };
                result.Append(latin ?? (Allowed(c, GlyphTier.Ascii) ? c.ToString() : "?"));
                if (char.IsHighSurrogate(c) && i + 1 < decomposed.Length && char.IsLowSurrogate(decomposed[i + 1])) i++;
            }
            return result.ToString();
        }

        private static bool Allowed(char c, GlyphTier tier) => c == '\n' || c == '\r' || c == '\t'
            || (tier == GlyphTier.Ascii ? c >= ' ' && c <= '~' : Wgl4Repertoire.Contains(c));

        internal static StyledText ForOutput(StyledText text, GlyphTier tier) {
            if (tier == GlyphTier.Full) return text;
            StyledText fallback = Apply(text, tier);
            var lines = new List<StyledLine>(fallback.Lines.Count);
            foreach (StyledLine line in fallback.Lines) {
                var spans = new List<TextSpan>(line.Count);
                foreach (TextSpan span in line) spans.Add(new TextSpan(Constrain(span.Text, tier), span.Style));
                lines.Add(new StyledLine(spans));
            }
            return new StyledText(lines);
        }
    }
}
