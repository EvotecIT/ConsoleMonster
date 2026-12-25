using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ConsoleMonster.Sessions {
    /// <summary>Whether the lines read so far end inside a list under a secret's name, and how deep, or right after such a name.</summary>
    internal sealed class SecretListState {
        internal int Depth { get; set; }

        /// <summary>The last text read is a secret's name and its colon; the value is on a later line.</summary>
        internal bool AfterName { get; set; }

        /// <summary>The quote of a text that the last line left open, or '\0'. It matters only while the rest of that line is followed.</summary>
        internal char Quote { get; set; }

        /// <summary>The backslashes before that quote.</summary>
        internal int QuoteLevel { get; set; }

        /// <summary>The backslashes at the end of the visible text read so far.</summary>
        internal int Backslashes { get; set; }

        internal bool IsActive => Depth > 0 || AfterName;

        internal void Set(SecretListState other) {
            Depth = other.Depth;
            AfterName = other.AfterName;
            Quote = other.Quote;
            QuoteLevel = other.QuoteLevel;
            Backslashes = other.Backslashes;
        }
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
                    at = SkipItems(plain, first, ref depth, state, out bool hasText);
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
                at = SkipItems(plain, open.Index + open.Length, ref depth, state, out _);
            }
            state.Depth = depth;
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
        private static int SkipItems(string plain, int at, ref int depth, SecretListState state, out bool hasText) {
            hasText = false;
            while (at < plain.Length && depth > 0) {
                char c = plain[at++];
                if (c == '[') { depth++; }
                else if (c == ']') { depth--; }
                else if (c == '"' || c == '\'') {
                    hasText = true;
                    int level = c == '"' ? BackslashesBefore(plain, at - 1) : 0;
                    at = SkipText(plain, at, c, level, out bool closed);
                    if (!closed) { state.Quote = c; state.QuoteLevel = level; }
                }
            }
            return at;
        }

        // From the character after a text's opening quote to the one after its closing quote. In JSON inside a string the
        // quotes themselves are escaped (\"a\"), so a text ends at a quote with as many backslashes as opened it. More of
        // them are escaped backslashes and quotes in the text; fewer end the string around it.
        private static int SkipText(string plain, int at, char quote, int level, out bool closed) {
            for (; at < plain.Length; at++) {
                if (plain[at] == quote && ClosesText(quote, BackslashesBefore(plain, at), level)) { closed = true; return at + 1; }
            }
            closed = false;
            return plain.Length;
        }

        private static bool ClosesText(char quote, int backslashes, int level) => quote == '\''
            || backslashes < level || (backslashes - level) % (2 * (level + 1)) == 0;

        private static int BackslashesBefore(string plain, int at) {
            int count = 0;
            while (at - count > 0 && plain[at - count - 1] == '\\') { count++; }
            return count;
        }

        /// <summary>Follows lists through text that is left out of the recording. Without an answer in time, items that come next count as a secret list's.</summary>
        internal static void FollowLists(string text, SecretListState lists) {
            SecretListState reached = new SecretListState();
            try { FollowOpenList(text, 0, lists, reached, new bool[text.Length], new List<SourceRange>(), stopAtIncomplete: true); }
            catch (RegexMatchTimeoutException) { reached.Depth = System.Math.Max(System.Math.Max(1, lists.Depth), reached.Depth); }
            lists.Set(reached);
        }

        /// <summary>Whether a line that began after an open list does not read as one of its items, so that the list has ended.</summary>
        internal static bool EndsList(string text) {
            foreach (TerminalInterpretation interpretation in Interpretations) {
                string plain = VisibleText(text, stopAtIncomplete: true, out _, out _, interpretation);
                int first = 0;
                while (first < plain.Length && plain[first] <= ' ') { first++; }
                if (first == plain.Length || ReadsAsItem(plain, first)) { return false; }
            }
            return true;
        }

        /// <summary>The last visible characters of text, without a terminal control that has not ended.</summary>
        internal static string VisibleTail(string text, int length) {
            string plain = VisibleText(text, stopAtIncomplete: true, out _, out _, Interpretations[0]);
            return plain.Length > length ? plain.Substring(plain.Length - length) : plain;
        }

        /// <summary>Follows an open list through one more visible character of a line that is left out of the recording.</summary>
        internal static void FollowList(char c, SecretListState lists) {
            int backslashes = lists.Backslashes;
            lists.Backslashes = c == '\\' ? backslashes + 1 : 0;
            if (lists.AfterName) {
                if (c <= ' ') { return; }
                lists.AfterName = false;
                if (c == '[') { lists.Depth = 1; }
            } else if (lists.Depth == 0) { return; }
            else if (lists.Quote != '\0') {
                if (c == lists.Quote && ClosesText(c, backslashes, lists.QuoteLevel)) { lists.Quote = '\0'; }
            } else if (c == '"' || c == '\'') {
                lists.Quote = c;
                lists.QuoteLevel = c == '"' ? backslashes : 0;
            } else if (c == '[') { lists.Depth++; }
            else if (c == ']') { lists.Depth--; }
        }

        /// <summary>Whether text ends right after a secret's name, so that its value may be a list on the next line.</summary>
        internal static bool EndsInListName(string text) {
            SecretListState lists = new SecretListState();
            MaskOpenList(text, 0, lists, new bool[text.Length], new List<SourceRange>());
            return lists.AfterName;
        }

        private static void MaskOpenList(string text, int startAt, SecretListState lists, bool[] masked, List<SourceRange> ranges) {
            SecretListState reached = new SecretListState();
            FollowOpenList(text, startAt, lists, reached, masked, ranges, stopAtIncomplete: false);
            lists.Set(reached);
        }

        // Fills in what is reached as it goes, so that a timeout keeps what was found before it.
        private static void FollowOpenList(string text, int startAt, SecretListState lists, SecretListState reached, bool[] masked, List<SourceRange> ranges, bool stopAtIncomplete) {
            bool afterName = false;
            foreach (TerminalInterpretation interpretation in Interpretations) {
                string plain = VisibleText(text, stopAtIncomplete, out List<int> positions, out _, interpretation);
                SecretListState state = new SecretListState { Depth = lists.Depth, AfterName = lists.AfterName };
                KeyValuePair<int, int>? items = ListItemRange(plain, state);
                if (interpretation == Interpretations[0] || state.Depth > reached.Depth) { reached.Backslashes = BackslashesBefore(plain, plain.Length); }
                if (state.Depth > reached.Depth) {
                    reached.Depth = state.Depth;
                    reached.Quote = state.Quote;
                    reached.QuoteLevel = state.QuoteLevel;
                }
                afterName |= state.AfterName;
                if (items == null) { continue; }
                int last = items.Value.Key + items.Value.Value - 1;
                for (int i = items.Value.Key; i <= last; i++) { masked[positions[i]] = true; }
                if (positions[last] >= startAt) { ranges.Add(new SourceRange(System.Math.Max(startAt, positions[items.Value.Key]), positions[last] + 1)); }
            }
            reached.AfterName = afterName && reached.Depth == 0;
        }
    }
}
