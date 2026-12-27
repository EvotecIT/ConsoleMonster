using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace ConsoleMonster.Sessions {
    /// <summary>
    /// Follows a shell's terminal output and keeps the text of the last command that showed anything, as the screen showed
    /// it: redrawn progress lines count once, erased text is gone and a line that wrapped is one line again. The shell marks
    /// where commands start and end with private controls that carry a secret, so other output cannot pass for a mark.
    /// </summary>
    internal sealed class ShellTranscript {
        internal const string Run = "run", End = "end", Read = "read", Resume = "resume", Ask = "ask;";
        private const int MaximumMark = 256;
        private readonly object _gate = new object();
        private readonly string _prefix;
        private readonly VtScreen _screen;
        private readonly int _lineLimit;
        private readonly HashSet<string> _questions = new HashSet<string>(StringComparer.Ordinal);
        // The running command's rows that are no longer on the screen.
        private readonly Queue<Row> _rows = new Queue<Row>();
        private string _held = string.Empty;
        private bool _running;
        private bool _cut;
        private int _startRow;
        private int _startColumn;
        // What the running command showed before it said what it copied, and whether that message is still being written.
        private ShellOutput? _earlier;
        private bool _paused;
        private ShellOutput? _last;

        /// <param name="secret">The secret every mark carries.</param>
        /// <param name="width">The terminal's width.</param>
        /// <param name="height">The terminal's height.</param>
        /// <param name="lineLimit">How many rows to keep of one command; the first ones are dropped.</param>
        internal ShellTranscript(string secret, int width, int height, int lineLimit) {
            _prefix = Prefix(secret);
            _lineLimit = lineLimit;
            _screen = new VtScreen(width, height, keepScrollback: false) { RowScrolledOff = RowScrolledOff, ScreenCleared = ScreenCleared };
        }

        /// <summary>The control a shell writes to its terminal.</summary>
        internal static string Mark(string secret, string mark) => Prefix(secret) + mark + "\a";

        private static string Prefix(string secret) => SessionCastWriter.ControlPrefix + "shell;" + secret + ";";

        /// <summary>Follows output and passes it on without the marks.</summary>
        internal void Accept(string text, Action<string> write) {
            text = _held + text;
            _held = string.Empty;
            int start = 0;
            while (true) {
                int mark = text.IndexOf(_prefix, start, StringComparison.Ordinal);
                if (mark < 0) {
                    int held = Unfinished(text, start);
                    Show(text.Substring(start, held - start), write);
                    _held = text.Substring(held);
                    return;
                }
                Show(text.Substring(start, mark - start), write);
                int content = mark + _prefix.Length;
                int end = text.IndexOfAny(new[] { '\a', '\u001b' }, content);
                if (end < 0 || (text[end] == '\u001b' && end + 1 == text.Length)) {
                    if (text.Length - content < MaximumMark) { _held = text.Substring(mark); }
                    return;
                }
                Apply(text.Substring(content, end - content));
                start = end + (text[end] == '\a' ? 1 : 2);
            }
        }

        // Where a mark may have started at the end of the text.
        private int Unfinished(string text, int start) {
            for (int i = Math.Max(start, text.Length - _prefix.Length + 1); i < text.Length; i++) {
                if (text[i] == '\u001b' && string.CompareOrdinal(text, i, _prefix, 0, text.Length - i) == 0) { return i; }
            }
            return text.Length;
        }

        private void Show(string text, Action<string> write) {
            if (text.Length == 0) { return; }
            write(text);
            lock (_gate) { _screen.Feed(text); }
        }

        private void Apply(string mark) {
            lock (_gate) {
                if (mark == Run) { Start(); }
                else if (mark == End) { Finish(0); }
                // The line editor starts right after a prompt that did not mark the end; that prompt's line is not output.
                else if (mark == Read) { Finish(1); }
                else if (mark == Resume && _paused) { Begin(); }
                else if (mark.StartsWith(Ask, StringComparison.Ordinal)) {
                    _questions.Add(mark.Substring(Ask.Length));
                    Monitor.PulseAll(_gate);
                }
            }
        }

        private void Start() {
            _running = true;
            _earlier = null;
            Begin();
        }

        private void Begin() {
            _rows.Clear();
            _cut = _paused = false;
            _screen.MainCursor(out _startColumn, out _startRow, out _);
            _screen.ForgetLowestRow();
        }

        private void Finish(int promptRows) {
            if (!_running) { return; }
            ShellOutput output = Output(promptRows);
            _running = _paused = false;
            _rows.Clear();
            _earlier = null;
            if (output.Text.Length > 0) { _last = output; }
        }

        /// <summary>Resizes the followed terminal.</summary>
        internal void Resize(int width, int height) {
            lock (_gate) {
                _screen.MainCursor(out _, out int row, out _);
                // With another width terminals wrap the rows again, each in its own way, so the rows above the cursor count as
                // they are now. With another height they only move, and a command can still redraw them.
                if (_running && (width != _screen.Width || (_screen.OnAlternate && row >= height))) {
                    for (int y = _startRow; y < row; y++) { Keep(MainRow(y)); }
                    if (row > _startRow) { _startRow = row; _startColumn = 0; }
                }
                _screen.ResizeAroundCursor(width, height);
                _startRow = Math.Min(_startRow, height - 1);
            }
        }

        /// <summary>
        /// What the last command showed, once everything before the question was followed: the running command when it has
        /// shown something, otherwise the one before. Null when there is nothing.
        /// </summary>
        /// <param name="question">The question's name, which the shell also marks in its output.</param>
        /// <param name="keep">Whether the running command's own later output is a message about this text rather than output.</param>
        /// <param name="wait">How long to wait for the mark.</param>
        internal ShellOutput? Answer(string question, bool keep, TimeSpan wait) {
            lock (_gate) {
                DateTime end = DateTime.UtcNow + wait;
                while (!_questions.Remove(question)) {
                    TimeSpan left = end - DateTime.UtcNow;
                    if (left <= TimeSpan.Zero) { break; }
                    Monitor.Wait(_gate, left);
                }
                ShellOutput? answer = _last;
                if (_running) {
                    ShellOutput output = Output(0);
                    if (output.Text.Length > 0) { answer = output; }
                    if (keep) { _earlier = output; _paused = true; }
                }
                return answer;
            }
        }

        private void RowScrolledOff(string text, VtScreen.RowEnd end) {
            if (!_running) { return; }
            if (_startRow > 0) { _startRow--; return; }
            Keep(new Row(Cut(text), end));
            _startColumn = 0;
        }

        private void ScreenCleared() {
            _earlier = _paused ? _earlier : null;
            _rows.Clear();
            _cut = false;
            _startRow = _startColumn = 0;
        }

        private Row MainRow(int y) {
            string text = _screen.MainRow(y, out VtScreen.RowEnd end);
            return new Row(y == _startRow ? Cut(text) : text, end);
        }

        // The command's first row may start behind text that was there before.
        private string Cut(string text) => _startColumn == 0 ? text : TextFrom(text, _startColumn);

        private static string TextFrom(string text, int column) {
            foreach (Text.TextCluster cluster in Text.DisplayWidth.Clusters(text)) {
                if (column <= 0) { return text.Substring(cluster.Start); }
                column -= cluster.Width;
            }
            return string.Empty;
        }

        private void Keep(Row row) {
            _rows.Enqueue(row);
            if (_rows.Count > _lineLimit) { _rows.Dequeue(); _cut = true; }
        }

        private ShellOutput Output(int promptRows) {
            if (_paused) { return _earlier!; }
            _screen.MainCursor(out _, out int last, out _);
            // A command may leave the cursor above its last row. An unmarked prompt was written too, so there only the cursor tells.
            if (promptRows == 0) { last = Math.Min(Math.Max(last, _screen.LowestRow), _screen.Height - 1); }
            List<string> lines = new List<string>();
            StringBuilder line = new StringBuilder();
            foreach (Row row in _rows) { Add(row, line, lines); }
            for (int y = _startRow; y <= last - promptRows; y++) { Add(MainRow(y), line, lines); }
            if (line.Length > 0) { lines.Add(line.ToString().TrimEnd()); }
            int first = 0, end = lines.Count;
            while (first < end && lines[first].Length == 0) { first++; }
            while (end > first && lines[end - 1].Length == 0) { end--; }
            string text = string.Join("\n", lines.GetRange(first, end - first));
            if (_earlier == null || _earlier.Text.Length == 0) { return new ShellOutput(text, _cut); }
            string[] all = (text.Length == 0 ? _earlier.Text : _earlier.Text + "\n" + text).Split('\n');
            // The limit counts for the whole command, also when it copies its own output on the way.
            int extra = Math.Max(0, all.Length - _lineLimit - _screen.Height);
            return new ShellOutput(string.Join("\n", all, extra, all.Length - extra), _cut || _earlier.Cut || extra > 0);
        }

        private static void Add(Row row, StringBuilder line, List<string> lines) {
            line.Append(row.Text);
            if (row.End == VtScreen.RowEnd.Continues) { return; }
            if (row.End == VtScreen.RowEnd.ContinuesAfterBlank) { line.Length = Math.Max(0, line.Length - 1); return; }
            lines.Add(line.ToString().TrimEnd());
            line.Clear();
        }

        private readonly struct Row {
            internal Row(string text, VtScreen.RowEnd end) { Text = text; End = end; }
            internal string Text { get; }
            internal VtScreen.RowEnd End { get; }
        }
    }

    /// <summary>What one command showed in a recorded shell.</summary>
    internal sealed class ShellOutput {
        internal ShellOutput(string text, bool cut) { Text = text; Cut = cut; }
        /// <summary>The text, lines separated by a line feed.</summary>
        internal string Text { get; }
        /// <summary>Whether the start is missing because the output was longer than what is kept.</summary>
        internal bool Cut { get; }
    }
}
