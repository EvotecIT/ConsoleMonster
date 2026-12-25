using System;

namespace ConsoleMonster.Text {
    /// <summary>Matches names against <c>*</c> (any text) and <c>?</c> (one character), ignoring case. Everything else, brackets included, is literal.</summary>
    internal static class WildcardText {
        /// <summary>Whether the whole text matches the pattern.</summary>
        /// <param name="text">The text.</param>
        /// <param name="pattern">The pattern.</param>
        /// <returns>True on a match.</returns>
        internal static bool IsMatch(string text, string pattern) {
            int t = 0, p = 0, star = -1, mark = -1;
            while (t < text.Length) {
                if (p < pattern.Length && pattern[p] == '*') {
                    star = p++;
                    mark = t;
                } else if (p < pattern.Length && (pattern[p] == '?' || pattern[p] == text[t] || string.Compare(pattern, p, text, t, 1, StringComparison.OrdinalIgnoreCase) == 0)) {
                    t++;
                    p++;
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
    }
}
