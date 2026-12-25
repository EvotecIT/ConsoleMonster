using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using ConsoleMonster.Canvas;
using ConsoleMonster.Sessions;

namespace ConsoleMonster.Headless {
    /// <summary>
    /// Masks secrets on a screen before it leaves the process (debug socket, browser host): the recording redactor's
    /// built-in patterns plus any configured ones, matched row by row, with matched cells replaced by <c>*</c>. Link
    /// targets that hold a secret are dropped. A list of secrets is followed over the rows
    /// of indented JSON while the row with its name is on the screen; any other secret split across two rows is not recognised.
    /// </summary>
    internal static class ScreenRedaction {
        internal static CellBuffer Apply(CellBuffer frame, RecordingRedactor redactor) {
            CellBuffer? copy = null;
            StringBuilder row = new StringBuilder();
            List<int> columns = new List<int>();
            Dictionary<string, bool> links = new Dictionary<string, bool>();
            SecretListState lists = new SecretListState();
            for (int y = 0; y < frame.Height; y++) {
                row.Clear();
                columns.Clear();
                for (int x = 0; x < frame.Width; x++) {
                    Cell cell = frame[x, y];
                    string? link = cell.Style.Link;
                    if (link != null) {
                        if (!links.TryGetValue(link, out bool secret)) { secret = redactor.MatchRanges(link).Count > 0; links[link] = secret; }
                        if (secret) {
                            copy ??= Copy(frame);
                            copy.SetStyle(x, y, copy[x, y].Style.WithLink(null));
                        }
                    }
                    if (cell.IsContinuation) { continue; }
                    string glyph = string.IsNullOrEmpty(cell.Glyph) ? " " : cell.Glyph;
                    foreach (char c in glyph) { row.Append(c); columns.Add(x); }
                }
                // Trailing blanks are padding, not text: a match that runs to the end of the line stops at its last character.
                string text = row.ToString().TrimEnd();
                List<KeyValuePair<int, int>> ranges = redactor.MatchRanges(text);
                try {
                    if (RecordingRedactor.ListItemRange(text, lists) is KeyValuePair<int, int> items) { ranges.Add(items); }
                } catch (RegexMatchTimeoutException) { ranges.Add(new KeyValuePair<int, int>(0, text.Length)); }
                foreach (KeyValuePair<int, int> range in ranges) {
                    copy ??= Copy(frame);
                    for (int i = range.Key; i < range.Key + range.Value && i < columns.Count; i++) {
                        int x = columns[i];
                        var style = copy[x, y].Style.WithLink(null);
                        copy.Set(x, y, "*", style);
                        if (frame[x, y].Width == 2 && x + 1 < frame.Width) { copy.Set(x + 1, y, "*", style); }
                    }
                }
            }
            return copy ?? frame;
        }

        private static CellBuffer Copy(CellBuffer frame) {
            CellBuffer copy = new CellBuffer(frame.Width, frame.Height);
            copy.CopyFrom(frame);
            return copy;
        }
    }
}
