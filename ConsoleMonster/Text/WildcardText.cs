using System;

namespace ConsoleMonster.Text {
    /// <summary>Matches names against <c>*</c> (any text) and <c>?</c> (one character), ignoring case. Everything else, brackets included, is literal.</summary>
    internal static class WildcardText {
        /// <summary>Whether the whole text matches the pattern.</summary>
        /// <param name="text">The text.</param>
        /// <param name="pattern">The pattern.</param>
        /// <returns>True on a match.</returns>
        internal static bool IsMatch(string text, string pattern) {
            int t = 0, p = 0, star = -1, mark = -1, length;
            while (t < text.Length) {
                if (p < pattern.Length && pattern[p] == '*') {
                    star = p++;
                    mark = t;
                } else if (p < pattern.Length && (length = MatchedAt(text, t, pattern, p)) > 0) {
                    t += length;
                    p += length;
                } else if (star >= 0) {
                    p = star + 1;
                    t = ++mark;
                } else {
                    return false;
                }
            }
            while (p < pattern.Length && pattern[p] == '*') { p++; }
            return p == pattern.Length;
        }

        // How many characters match here: a surrogate pair is compared whole, since its halves have no case of their own.
        private static int MatchedAt(string text, int t, string pattern, int p) {
            if (pattern[p] == '?') { return 1; }
            int length = char.IsSurrogatePair(text, t) && char.IsSurrogatePair(pattern, p) ? 2 : 1;
            return string.Compare(pattern, p, text, t, length, StringComparison.OrdinalIgnoreCase) == 0 ? length : 0;
        }
    }
}
