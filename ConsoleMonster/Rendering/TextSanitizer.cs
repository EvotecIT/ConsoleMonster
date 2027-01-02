using System;
using System.Text;

namespace ConsoleMonster.Rendering {
    /// <summary>
    /// Makes untrusted text safe for the line path (stream and plain output, narration, captured lines, markup lines):
    /// whole escape sequences are removed (CSI <c>ESC [ ... final</c>, OSC and other strings <c>ESC ] ... BEL</c> or <c>ESC ]... ESC \</c>, and
    /// two-character escapes), then the remaining C0 controls, DEL and C1 controls (U+0080 to U+009F) are dropped and tabs
    /// become four spaces. Only the output layer adds escape sequences, so Plain mode never emits any.
    /// </summary>
    internal static class TextSanitizer {
        private const char Escape = (char)0x1B;
        private const char Bell = (char)0x07;

        /// <summary>Appends <paramref name="text"/> without control characters or escape sequences.</summary>
        /// <param name="sb">The target.</param>
        /// <param name="text">The untrusted text.</param>
        /// <param name="preserveLineBreaks">Keep CR/LF for structured exports; escape sequences remain removed in full.</param>
        public static void Append(StringBuilder sb, string? text, bool preserveLineBreaks = false) => Append(sb, text, preserveLineBreaks, false);

        private static void Append(StringBuilder sb, string? text, bool preserveLineBreaks, bool preserveTabs) {
            if (string.IsNullOrEmpty(text)) {
                return;
            }
            if (IsClean(text!, preserveLineBreaks)) {
                sb.Append(text);
                return;
            }
            int i = 0;
            while (i < text!.Length) {
                char c = text[i];
                if (c == Escape) {
                    i = SkipEscape(text, i);
                    continue;
                }
                if (c == '\t' && !preserveTabs) {
                    sb.Append("    ");
                } else if (!IsControl(c) || c == '\t' || (preserveLineBreaks && (c == '\r' || c == '\n'))) {
                    sb.Append(c);
                }
                i++;
            }
        }

        /// <summary>Returns <paramref name="text"/> without control characters or escape sequences.</summary>
        /// <param name="text">The untrusted text.</param>
        /// <param name="preserveLineBreaks">Keep CR/LF for structured exports; escape sequences remain removed in full.</param>
        /// <returns>The safe text.</returns>
        public static string Clean(string? text, bool preserveLineBreaks = false) {
            if (string.IsNullOrEmpty(text) || IsClean(text!, preserveLineBreaks)) {
                return text ?? string.Empty;
            }
            StringBuilder sb = new StringBuilder(text!.Length);
            Append(sb, text, preserveLineBreaks);
            return sb.ToString();
        }

        /// <summary>Returns plain output as it was written, tabs and line breaks included, without other control characters or escape sequences.</summary>
        /// <param name="text">The untrusted text.</param>
        /// <returns>The safe text.</returns>
        public static string CleanOutput(string? text) {
            StringBuilder sb = new StringBuilder(text?.Length ?? 0);
            Append(sb, text, preserveLineBreaks: true, preserveTabs: true);
            return sb.ToString();
        }

        /// <summary>
        /// Joins the parts of a line, each cleaned by itself: an escape sequence without an end takes the rest of its own part
        /// and nothing of the others. A line with data and text around it is always built this way.
        /// </summary>
        /// <param name="parts">The parts.</param>
        /// <returns>The safe line.</returns>
        public static string JoinOutput(params string?[] parts) => string.Concat(Array.ConvertAll(parts, CleanOutput));

        private static bool IsClean(string text, bool preserveLineBreaks) {
            foreach (char c in text) {
                if ((IsControl(c) && !(preserveLineBreaks && (c == '\r' || c == '\n'))) || c == '\t') {
                    return false;
                }
            }
            return true;
        }

        private static bool IsControl(char c) => c < 0x20 || c == 0x7F || (c >= 0x80 && c <= 0x9F);

        /// <summary>Returns the index after the escape sequence that starts at <paramref name="start"/>.</summary>
        internal static int SkipEscape(string text, int start) {
            int i = start + 1;
            if (i >= text.Length) {
                return i;
            }
            char kind = text[i];
            if (kind == '[') {
                // CSI: parameter and intermediate bytes, then one final byte in 0x40..0x7E.
                i++;
                while (i < text.Length && text[i] != Escape && (text[i] < 0x40 || text[i] > 0x7E)) {
                    i++;
                }
                return End(i);
            }
            if (kind == ']' || kind == 'P' || kind == '_' || kind == '^' || kind == 'X') {
                // OSC, DCS, APC, PM, SOS: up to BEL or the string terminator ESC \.
                i++;
                while (i < text.Length) {
                    if (text[i] == Bell) {
                        return i + 1;
                    }
                    if (text[i] == Escape && i + 1 < text.Length && text[i + 1] == '\\') {
                        return i + 2;
                    }
                    i++;
                }
                return i;
            }
            // A short escape: ESC 7, ESC c, or a character set choice with intermediate bytes (ESC ( B).
            while (i < text.Length && text[i] >= 0x20 && text[i] <= 0x2F) {
                i++;
            }
            return End(i);

            // An escape here interrupts this sequence and starts the next one.
            int End(int final) => final < text.Length && text[final] != Escape ? final + 1 : final;
        }
    }
}
