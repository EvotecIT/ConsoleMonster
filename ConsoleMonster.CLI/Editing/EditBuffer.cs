using System;
using System.Collections.Generic;
using System.Text;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;

namespace ConsoleMonster.CLI.Editing {
    internal sealed class EditBuffer {
        private readonly record struct Snapshot(string Text, int Caret);
        private readonly List<Snapshot> _undo = new List<Snapshot>();
        private readonly List<Snapshot> _redo = new List<Snapshot>();
        private int _historySize;
        internal TextAreaEditor Editor { get; }
        internal string Text { get; private set; }

        internal EditBuffer(string text) {
            Text = text;
            Editor = new TextAreaEditor(Display(text));
            Editor.MoveTo(0);
        }

        // Keep a single whitespace character for each tab so word navigation and
        // deletion respect tab boundaries. EditArea marks those cells visually.
        private static string Display(string text) => text.Replace('\t', ' ');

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

        internal bool Handle(InputEvent input) {
            string? insert = input.Kind == InputEventKind.Paste ? (input.Text ?? "").Replace("\r\n", "\n").Replace('\r', '\n')
                : input.Is(ConsoleKey.Tab) ? "\t"
                : input.Kind == InputEventKind.Key && input.Key == ConsoleKey.Enter && !input.Modifiers.HasFlag(KeyModifiers.Control) ? "\n"
                : input.IsText ? input.Char.ToString() : null;
            var before = new Snapshot(Text, Editor.Caret);
            if (insert != null) {
                if (insert.Length == 0) { return true; }
                int start = Editor.SelectionStart, end = Editor.SelectionEnd;
                if (insert.Length > EditFile.Limit - Text.Length + end - start) {
                    throw new ArgumentException("Insertion would exceed the editor limit.");
                }
                Validate(insert);
                if (Editor.HasSelection) { Editor.Handle(InputEvent.Press(ConsoleKey.Delete)); }
                Editor.ClearSelection();
                Editor.Insert(Display(insert));
                Text = Text.Remove(start, end - start).Insert(start, insert);
            } else {
                if (!Editor.Handle(input)) { return false; }
                int removed = Text.Length - Editor.Length;
                if (removed == 0) { return true; }
                Text = Text.Remove(Editor.Caret, removed);
            }
            Record(before);
            return true;
        }

        // Consume the same literal, non-overlapping matches shown by FindBar. Build
        // the complete result before changing either the buffer or the undo stack.
        internal void Replace(FindBar find, string replacement, bool all) {
            if (find.Current < 0) { return; }
            Validate(replacement);
            Validate(find.Query);
            int first = all ? 0 : find.Current;
            int count = all ? find.Matches.Count : 1;
            long length = Text.Length + (long)count * (replacement.Length - find.Query.Length);
            if (length > EditFile.Limit) { throw new ArgumentException("Replacement would exceed the editor limit."); }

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
            Text = result.ToString();
            Editor.Text = Display(Text);
            Editor.MoveTo(caret);
            Record(before);
        }

        private static void Validate(string insert) {
            for (int i = 0; i < insert.Length; i++) {
                char ch = insert[i];
                if (char.IsSurrogate(ch)) {
                    if (!char.IsSurrogatePair(insert, i)) { throw new ArgumentException("Cannot insert incomplete Unicode text."); }
                    i++;
                    continue;
                }
                if (char.IsControl(ch) && ch != '\n' && ch != '\t') {
                    throw new ArgumentException("Cannot insert control characters.");
                }
            }
        }

        private void Record(Snapshot before) {
            if (Text != before.Text) {
                _redo.Clear();
                _undo.Add(before);
                _historySize += before.Text.Length;
                while (_undo.Count > 128 || _historySize > 4 * 1024 * 1024) {
                    _historySize -= _undo[0].Text.Length;
                    _undo.RemoveAt(0);
                }
            }
        }

        internal void Restore(bool redo) {
            List<Snapshot> from = redo ? _redo : _undo;
            if (from.Count == 0) { return; }
            Snapshot next = from[^1];
            from.RemoveAt(from.Count - 1);
            (redo ? _undo : _redo).Add(new Snapshot(Text, Editor.Caret));
            _historySize += redo ? Text.Length : -next.Text.Length;
            Text = next.Text;
            Editor.Text = Display(Text);
            Editor.MoveTo(next.Caret);
        }
    }
}
