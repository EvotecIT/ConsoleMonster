using System;
using System.Collections.Generic;
using System.Text;
using ConsoleMonster.Input;

namespace ConsoleMonster.Interactive.Editing {
    /// <summary>Why an edit was refused. The buffer is unchanged.</summary>
    internal enum EditProblem { Characters, TooLong }

    /// <summary>An edit the buffer refused, so nothing is dropped or cut without the user knowing.</summary>
    internal sealed class EditException : Exception {
        internal EditException(EditProblem problem) : base(problem.ToString()) { Problem = problem; }
        internal EditProblem Problem { get; }
        internal string Describe(PromptLabels labels) => Problem == EditProblem.TooLong ? labels.EditorTooLong : labels.EditorBadCharacters;
    }

    /// <summary>The text being edited with its undo history. Tabs are kept; the caret and rows live in <see cref="Editor"/>.</summary>
    internal sealed class EditBuffer {
        private readonly struct Snapshot {
            internal Snapshot(string text, int caret) { Text = text; Caret = caret; }
            internal string Text { get; }
            internal int Caret { get; }
        }

        private const int HistorySteps = 512;
        private const int HistorySize = 4 * 1024 * 1024;
        private readonly List<Snapshot> _undo = new List<Snapshot>();
        private readonly List<Snapshot> _redo = new List<Snapshot>();
        private int _historySize;
        // Where the last typed character ended: the next one typed there belongs to the same undo step.
        private int _typedTo = -1;

        internal EditBuffer(string text, int limit = int.MaxValue) {
            // The displayed text drops control characters, and both texts must keep the same offsets.
            Validate(text);
            Limit = limit;
            Text = text;
            Editor = new TextAreaEditor(Display(text));
            Editor.MoveTo(0);
        }

        internal TextAreaEditor Editor { get; }
        internal string Text { get; private set; }

        /// <summary>The most characters the text may have.</summary>
        internal int Limit { get; set; }

        /// <summary>Spaces the Tab key inserts, up to the next stop; zero inserts a tab character.</summary>
        internal int IndentSize { get; set; }

        internal bool ReadOnly { get; set; }

        internal bool CanUndo => _undo.Count > 0;
        internal bool CanRedo => _redo.Count > 0;

        // Keep a single whitespace character for each tab so word navigation and
        // deletion respect tab boundaries. EditSurface marks those cells visually.
        private static string Display(string text) => text.Replace('\t', ' ');

        internal static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

        /// <summary>Shows another text, without the history of the one before it.</summary>
        internal void Load(string text) {
            Validate(text);
            _undo.Clear(); _redo.Clear();
            _historySize = 0;
            Set(text, 0);
        }

        private void Set(string text, int caret) {
            Text = text;
            Editor.Text = Display(text);
            Editor.MoveTo(caret);
            _typedTo = -1;
        }

        /// <summary>The caret's one-based logical line and column, whatever the terminal width wraps.</summary>
        internal void Position(out int line, out int column) {
            int caret = Editor.Caret, start = 0;
            line = 1;
            for (int at = Text.IndexOf('\n'); at >= 0 && at < caret; at = Text.IndexOf('\n', at + 1)) { line++; start = at + 1; }
            column = caret - start + 1;
        }

        // Logical lines are independent of terminal width and the editor's soft wrapping.
        internal bool GoToLine(int line) {
            if (line < 1) { return false; }
            int offset = 0;
            for (int i = 1; i < line; i++) {
                int end = Text.IndexOf('\n', offset);
                if (end < 0) { return false; }
                offset = end + 1;
            }
            Editor.ClearSelection();
            Editor.MoveTo(offset);
            return true;
        }

        internal void SelectAll() {
            Editor.PlaceCaret(0, false);
            Editor.PlaceCaret(Text.Length, true);
        }

        internal string SelectedText => Text.Substring(Editor.SelectionStart, Editor.SelectionEnd - Editor.SelectionStart);

        internal bool Handle(InputEvent input) {
            bool typed = input.Kind == InputEventKind.Key && input.IsText;
            string? insert = input.Kind == InputEventKind.Paste ? Lines(input.Text ?? string.Empty)
                : input.Is(ConsoleKey.Tab) ? Indent()
                : input.Kind == InputEventKind.Key && input.Key == ConsoleKey.Enter && (input.Modifiers & KeyModifiers.Control) == 0 ? "\n"
                : input.IsText ? input.Char.ToString() : null;
            if (ReadOnly && (insert != null || input.Kind == InputEventKind.Key && (input.Key == ConsoleKey.Backspace || input.Key == ConsoleKey.Delete))) { return true; }
            if (insert != null) {
                Insert(insert, typed);
                return true;
            }
            var before = new Snapshot(Text, Editor.Caret);
            if (!Editor.Handle(input)) { return false; }
            int removed = Text.Length - Editor.Length;
            if (removed > 0) {
                Text = Text.Remove(Editor.Caret, removed);
                Record(before);
            }
            return true;
        }

        private string Indent() {
            if (IndentSize <= 0) { return "\t"; }
            int start = Editor.SelectionStart;
            int column = start - (start == 0 ? 0 : Text.LastIndexOf('\n', start - 1) + 1);
            return new string(' ', IndentSize - column % IndentSize);
        }

        /// <summary>Replaces the selection, or inserts at the caret, as one undo step. Typed characters join the word before them.</summary>
        internal void Insert(string insert, bool typed = false) {
            if (insert.Length == 0) { return; }
            var before = new Snapshot(Text, Editor.Caret);
            int start = Editor.SelectionStart, end = Editor.SelectionEnd;
            if (insert.Length > (long)Limit - Text.Length + end - start) { throw new EditException(EditProblem.TooLong); }
            Validate(insert);
            bool joins = typed && end == start && start == _typedTo && _undo.Count > 0 && _redo.Count == 0
                && (char.IsWhiteSpace(insert[0]) || !char.IsWhiteSpace(Text[start - 1]));
            if (end > start) { Editor.Handle(InputEvent.Press(ConsoleKey.Delete)); }
            Editor.ClearSelection();
            Editor.Insert(Display(insert));
            Text = Text.Remove(start, end - start).Insert(start, insert);
            if (!joins) { Record(before); }
            _typedTo = typed ? Editor.Caret : -1;
        }

        internal void DeleteSelection() {
            if (Editor.HasSelection) { Handle(InputEvent.Press(ConsoleKey.Delete)); }
        }

        // Consume the same literal, non-overlapping matches shown by FindBar. Build
        // the complete result before changing either the buffer or the undo stack.
        internal void Replace(FindBar find, string replacement, bool all) {
            if (find.Current < 0 || ReadOnly) { return; }
            Validate(replacement);
            Validate(find.Query);
            int first = all ? 0 : find.Current;
            int count = all ? find.Matches.Count : 1;
            long length = Text.Length + (long)count * (replacement.Length - find.Query.Length);
            if (length > Limit) { throw new EditException(EditProblem.TooLong); }

            var result = new StringBuilder((int)length);
            int start = 0;
            int caret = 0;
            for (int index = first; index < first + count; index++) {
                FindBar.Match match = find.Matches[index];
                result.Append(Text, start, match.Start - start).Append(replacement);
                if (index == find.Current) { caret = result.Length; }
                start = match.Start + match.Length;
            }
            result.Append(Text, start, Text.Length - start);
            var before = new Snapshot(Text, Editor.Caret);
            Set(result.ToString(), caret);
            Record(before);
        }

        private static void Validate(string insert) {
            for (int i = 0; i < insert.Length; i++) {
                char ch = insert[i];
                if (char.IsSurrogate(ch)) {
                    if (!char.IsSurrogatePair(insert, i)) { throw new EditException(EditProblem.Characters); }
                    i++;
                    continue;
                }
                if (char.IsControl(ch) && ch != '\n' && ch != '\t') { throw new EditException(EditProblem.Characters); }
            }
        }

        private void Record(Snapshot before) {
            _typedTo = -1;
            if (Text == before.Text) { return; }
            _redo.Clear();
            _undo.Add(before);
            _historySize += before.Text.Length;
            while (_undo.Count > HistorySteps || (_historySize > HistorySize && _undo.Count > 1)) {
                _historySize -= _undo[0].Text.Length;
                _undo.RemoveAt(0);
            }
        }

        internal bool Restore(bool redo) {
            List<Snapshot> from = redo ? _redo : _undo;
            if (from.Count == 0 || ReadOnly) { return false; }
            Snapshot next = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            (redo ? _undo : _redo).Add(new Snapshot(Text, Editor.Caret));
            _historySize += redo ? Text.Length : -next.Text.Length;
            Set(next.Text, next.Caret);
            return true;
        }
    }
}
