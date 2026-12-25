using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Text {
    /// <summary>
    /// Text that already carries ANSI escape sequences (coloured command output, <c>$PSStyle</c>, captured logs). Its colours
    /// and text attributes become span styles; every other sequence, hyperlinks and cursor moves included, is removed whole.
    /// </summary>
    internal static class AnsiText {
        private const char Escape = (char)0x1B;

        internal static bool HasEscape(string text) => text.IndexOf(Escape) >= 0;

        /// <summary>Appends the visible text as spans.</summary>
        /// <param name="spans">The target.</param>
        /// <param name="text">The text.</param>
        /// <param name="style">The style underneath the text's own colours.</param>
        /// <param name="active">The colours in effect, carried from one piece of text to the next.</param>
        internal static void Append(List<TextSpan> spans, string text, Style style, ref Style active) {
            int offset = 0;
            while (offset < text.Length) {
                int escape = text.IndexOf(Escape, offset);
                int end = escape < 0 ? text.Length : escape;
                if (end > offset) {
                    spans.Add(new TextSpan(text.Substring(offset, end - offset), style.Combine(active)));
                }
                if (escape < 0) {
                    return;
                }
                offset = TextSanitizer.SkipEscape(text, escape);
                if (TryReadSgr(text, escape, offset, out int[] codes)) {
                    active = SgrDecoder.Apply(active, codes);
                }
            }
        }

        // ESC [ digits and semicolons m. Private and colon forms are not colours this reads.
        private static bool TryReadSgr(string text, int start, int end, out int[] codes) {
            codes = new int[0];
            if (end - start < 3 || text[start + 1] != '[' || text[end - 1] != 'm') {
                return false;
            }
            string[] parts = text.Substring(start + 2, end - start - 3).Split(';');
            int[] values = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++) {
                if (parts[i].Length > 0 && !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out values[i])) {
                    return false;
                }
            }
            codes = values;
            return true;
        }
    }
}
