using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ConsoleMonster.Sessions {
    /// <summary>Whether the lines read so far end inside a list under a secret's name, and how deep, or right after such a name.</summary>
    internal sealed class SecretListState {
        internal int Depth { get; set; }

        /// <summary>The last text read is a secret's name and its colon; the value is on a later line.</summary>
        internal bool AfterName { get; set; }

        /// <summary>
        /// The depth after text that is left out of the recording. A list may be open there, so what reads as its items is masked
        /// until a line that does not, whatever brackets come before it.
        /// </summary>
        internal const int Unknown = 1 << 30;

        internal bool IsActive => Depth > 0 || AfterName;
    }

    internal sealed partial class RecordingRedactor {
        /// <summary>
        /// The texts of a list that began on an earlier line, as in indented JSON. The list ends at its own bracket, or at the
        /// first line that does not read as a list item, so a stray bracket cannot hide the output after it.
        /// </summary>
        internal static KeyValuePair<int, int>? ListItemRange(string plain, SecretListState state) {
            int depth = state.Depth;
            bool afterName = state.AfterName;
            int at = 0;
            KeyValuePair<int, int>? items = null;
            if (depth > 0 || afterName) {
                int first = 0;
                while (first < plain.Length && plain[first] <= ' ') { first++; }
                if (first == plain.Length) { return null; }
                if (afterName) {
                    afterName = false;
                    if (plain[first] == '[') { depth = 1; first++; }
                }
                if (depth == 0 || (first < plain.Length && plain[first] > ' ' && !ReadsAsItem(plain, first))) { depth = 0; }
                else {
                    at = SkipItems(plain, first, ref depth, out bool hasText);
                    int end = depth == 0 ? at - 1 : at;
                    while (end > first && (plain[end - 1] <= ' ' || plain[end - 1] == ',')) { end--; }
                    if (hasText && end > first) { items = new KeyValuePair<int, int>(first, end - first); }
                }
            }
            string content = plain.TrimEnd();
            bool endsInName = content.Length > 0 && (content[content.Length - 1] == ':' || content[content.Length - 1] == '=');
            while (depth == 0 && at < content.Length && (endsInName || content.IndexOf('[', at) >= 0)) {
                int from = at;
                Match open = RetryInterrupted(() => ListOpening.Match(content, from));
                if (!open.Success) { break; }
                if (content[open.Index + open.Length - 1] != '[') { afterName = true; break; }
                depth = 1;
                at = SkipItems(plain, open.Index + open.Length, ref depth, out _);
            }
            state.Depth = state.Depth == SecretListState.Unknown && depth > 0 ? SecretListState.Unknown : depth;
            state.AfterName = afterName;
            return items;
        }

        private static bool ReadsAsItem(string plain, int at) {
            char c = plain[at];
            if (c == '-') { return at + 1 < plain.Length && char.IsDigit(plain[at + 1]); }
            if ("\"'[]{},".IndexOf(c) >= 0 || char.IsDigit(c)) { return true; }
            if (c == '\\') {
                while (at < plain.Length && plain[at] == '\\') { at++; }
                return at < plain.Length && plain[at] == '"';
            }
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
                    at = SkipText(plain, at, c);
                }
            }
            return at;
        }

        // From the character after a text's opening quote to the one after its closing quote. In JSON inside a string the
        // quotes themselves are escaped (\"a\"), so a text ends at a quote with as many backslashes as opened it. More of
        // them are escaped backslashes and quotes in the text; fewer end the string around it.
        private static int SkipText(string plain, int at, char quote) {
            int level = BackslashesBefore(plain, at - 1);
            for (; at < plain.Length; at++) {
                if (plain[at] != quote) { continue; }
                int count = BackslashesBefore(plain, at);
                if (quote == '\'' || count < level || (count - level) % (2 * (level + 1)) == 0) { return at + 1; }
            }
            return plain.Length;
        }

        private static int BackslashesBefore(string plain, int at) {
            int count = 0;
            while (at - count > 0 && plain[at - count - 1] == '\\') { count++; }
            return count;
        }

        /// <summary>Follows lists through a whole line that is left out of the recording.</summary>
        internal static void FollowLists(string line, SecretListState lists) {
            try { MaskOpenList(line, 0, lists, new bool[line.Length], new List<SourceRange>()); }
            catch (RegexMatchTimeoutException) { lists.Depth = SecretListState.Unknown; }
        }

        /// <summary>Whether the start of a line after an open list already shows that it is not one of the list's items.</summary>
        internal static bool EndsList(string text) {
            foreach (TerminalInterpretation interpretation in Interpretations) {
                string plain = VisibleText(text, stopAtIncomplete: true, out _, out _, interpretation);
                int first = 0;
                while (first < plain.Length && plain[first] <= ' ') { first++; }
                // The next characters can still make an item of the first few, such as a minus sign or a backslash.
                int next = first;
                while (next < plain.Length && plain[next] == '\\') { next++; }
                if (plain.Length - next < 8 || ReadsAsItem(plain, first)) { return false; }
            }
            return true;
        }

        /// <summary>Whether text ends right after a secret's name, so that its value may be a list on the next line.</summary>
        internal static bool EndsInListName(string text) {
            SecretListState lists = new SecretListState();
            MaskOpenList(text, 0, lists, new bool[text.Length], new List<SourceRange>());
            return lists.AfterName;
        }

        private static void MaskOpenList(string text, int startAt, SecretListState lists, bool[] masked, List<SourceRange> ranges) {
            int deepest = 0;
            bool afterName = false;
            foreach (TerminalInterpretation interpretation in Interpretations) {
                string plain = VisibleText(text, stopAtIncomplete: false, out List<int> positions, out _, interpretation);
                SecretListState state = new SecretListState { Depth = lists.Depth, AfterName = lists.AfterName };
                KeyValuePair<int, int>? items = ListItemRange(plain, state);
                deepest = System.Math.Max(deepest, state.Depth);
                afterName |= state.AfterName;
                if (items == null) { continue; }
                int last = items.Value.Key + items.Value.Value - 1;
                for (int i = items.Value.Key; i <= last; i++) { masked[positions[i]] = true; }
                if (positions[last] >= startAt) { ranges.Add(new SourceRange(System.Math.Max(startAt, positions[items.Value.Key]), positions[last] + 1)); }
            }
            lists.Depth = deepest;
            lists.AfterName = afterName && deepest == 0;
        }
    }
}
