using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ConsoleMonster.Sessions {
    /// <summary>Whether the lines read so far end inside a list under a secret's name, and how deep.</summary>
    internal sealed class SecretListState {
        internal int Depth { get; set; }
    }

    internal sealed partial class RecordingRedactor {
        /// <summary>
        /// The texts of a list that began on an earlier line, as in indented JSON. The list ends at its own bracket, or at the
        /// first line that does not read as a list item, so a stray bracket cannot hide the output after it.
        /// </summary>
        internal static KeyValuePair<int, int>? ListItemRange(string plain, ref int depth) {
            int at = 0;
            KeyValuePair<int, int>? items = null;
            if (depth > 0) {
                int first = 0;
                while (first < plain.Length && (plain[first] <= ' ')) { first++; }
                if (first == plain.Length) { return null; }
                if (!ReadsAsItem(plain, first)) { depth = 0; }
                else {
                    at = SkipItems(plain, first, ref depth, out bool hasText);
                    int end = depth == 0 ? at - 1 : at;
                    while (end > first && (plain[end - 1] <= ' ' || plain[end - 1] == ',')) { end--; }
                    if (hasText && end > first) { items = new KeyValuePair<int, int>(first, end - first); }
                }
            }
            while (depth == 0 && at < plain.Length && plain.IndexOf('[', at) >= 0) {
                int from = at;
                Match open = RetryInterrupted(() => ListOpening.Match(plain, from));
                if (!open.Success) { break; }
                depth = 1;
                at = SkipItems(plain, open.Index + open.Length, ref depth, out _);
            }
            return items;
        }

        private static bool ReadsAsItem(string plain, int at) {
            char c = plain[at];
            if (c == '-') { return at + 1 < plain.Length && char.IsDigit(plain[at + 1]); }
            if ("\"'[]{},".IndexOf(c) >= 0 || char.IsDigit(c)) { return true; }
            foreach (string word in new[] { "true", "false", "null" }) {
                if (string.CompareOrdinal(plain, at, word, 0, word.Length) == 0) { return true; }
            }
            return false;
        }

        // Stops after the bracket that closes the list, or at the end of the line. Brackets inside a text do not count.
        private static int SkipItems(string plain, int at, ref int depth, out bool hasText) {
            hasText = false;
            while (at < plain.Length && depth > 0) {
                char c = plain[at++];
                if (c == '[') { depth++; }
                else if (c == ']') { depth--; }
                else if (c == '"' || c == '\'') {
                    hasText = true;
                    while (at < plain.Length && plain[at] != c) { at += plain[at] == '\\' && c == '"' ? 2 : 1; }
                    at = at < plain.Length ? at + 1 : plain.Length;
                }
            }
            return at;
        }

        private static void MaskOpenList(string text, int startAt, SecretListState lists, bool[] masked, List<SourceRange> ranges) {
            int deepest = 0;
            foreach (TerminalInterpretation interpretation in Interpretations) {
                string plain = VisibleText(text, stopAtIncomplete: false, out List<int> positions, out _, interpretation);
                int depth = lists.Depth;
                KeyValuePair<int, int>? items = ListItemRange(plain, ref depth);
                deepest = System.Math.Max(deepest, depth);
                if (items == null) { continue; }
                int last = items.Value.Key + items.Value.Value - 1;
                for (int i = items.Value.Key; i <= last; i++) { masked[positions[i]] = true; }
                if (positions[last] >= startAt) { ranges.Add(new SourceRange(System.Math.Max(startAt, positions[items.Value.Key]), positions[last] + 1)); }
            }
            lists.Depth = deepest;
        }
    }
}
