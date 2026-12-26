using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Testing;
using Xunit;

namespace ConsoleMonster.Tests.Interactive.App {
    public sealed class TextEditorTests {
        private static readonly RenderContext Context = Terminal.CreateContext(TestTerminal.Profile());

        private static TextEditor Editor(string text, string keys = "") {
            var editor = new TextEditor("Text", text) { Clipboard = _ => false, Focused = true };
            Press(editor, keys);
            return editor;
        }

        private static void Press(TextEditor editor, string keys) {
            foreach (InputEvent input in ScriptedInput.ParseEvents(keys)) { editor.HandleInput(input, Context); }
        }

        [Fact]
        public void UndoTakesBackAWordAtATimeAndRedoRepeatsIt() {
            TextEditor editor = Editor("");
            Press(editor, "\"one two\" Enter \"x\"");
            Assert.Equal("one two\nx", editor.Value);
            var seen = new List<string>();
            while (editor.Undo()) { seen.Add(editor.Value); }
            Assert.Equal(new[] { "one two\n", "one two", "one ", "" }, seen);
            Assert.False(editor.IsModified);
            Press(editor, "Ctrl+Y Ctrl+Y");
            Assert.Equal("one two", editor.Value);
            // A new edit drops what was undone after it.
            Press(editor, "\"!\"");
            Assert.False(editor.Redo());
        }

        [Fact]
        public void TabsStayAndTheTabKeyFillsToTheNextStop() {
            TextEditor editor = Editor("\tkeep\nab", "Down End Tab \"c\"");
            Assert.Equal("\tkeep\nab  c", editor.Value);
            editor.IndentSize = 0;
            Press(editor, "Tab");
            Assert.Equal("\tkeep\nab  c\t", editor.Value);
        }

        [Fact]
        public void ReplaceAllIsOneUndoStepAndGoToLineRefusesAMissingLine() {
            TextEditor editor = Editor("web-01\nweb-02\nweb-03", "F6 \"web\" Enter \"sql\" F4");
            Assert.Equal("sql-01\nsql-02\nsql-03", editor.Value);
            Press(editor, "Ctrl+Z Ctrl+G \"9\" Enter \"3\" Enter");
            Assert.Equal("web-01\nweb-02\nweb-03", editor.Value);
            Assert.Equal(3, editor.Line);
            Press(editor, "\"x\"");
            Assert.Equal("web-01\nweb-02\nxweb-03", editor.Value);
        }

        [Fact]
        public void AReadOnlyEditorMovesFindsAndSelectsButNeverChanges() {
            TextEditor editor = Editor("alpha beta");
            editor.ReadOnly = true;
            Press(editor, "\"x\" Enter Tab Delete Ctrl+X Ctrl+Z F6 Ctrl+F \"beta\" Enter Escape Shift+End");
            Assert.Equal("alpha beta", editor.Value);
            Assert.Equal("beta", editor.SelectedText);
        }

        [Fact]
        public void ARefusedInsertLeavesTheTextTheSelectionAndTheHistory() {
            TextEditor editor = Editor("abc", "Shift+Right");
            editor.MaxLength = 4;
            editor.HandleInput(InputEvent.Paste("12345"), Context);
            editor.HandleInput(InputEvent.Paste("a\u0001b"), Context);
            Assert.Equal("abc", editor.Value);
            Assert.Equal("a", editor.SelectedText);
            Assert.False(editor.Undo());
            Assert.Throws<ArgumentException>(() => editor.Insert("12345"));
            Assert.Throws<ArgumentException>(() => editor.Syntax = "no-such-language");
        }

        [Fact]
        public void CutTextComesBackWithPasteAndTheClipboardGetsItWithTabs() {
            string? clipboard = null;
            TextEditor editor = Editor("\tone\ntwo");
            editor.Clipboard = text => { clipboard = text; return true; };
            Press(editor, "Shift+Down Ctrl+X End Ctrl+V");
            Assert.Equal("\tone\n", clipboard);
            Assert.Equal("two\tone\n", editor.Value);
        }

        [Fact]
        public void WrappedLinesKeepOneNumberAndTheWheelMovesTheView() {
            string text = new string('a', 60) + "\n" + string.Join("\n", Enumerable.Range(2, 30).Select(i => "line " + i));
            var editor = new TextEditor("Text", text) { LineNumbers = true, Focused = true };
            string[] Rows() => TestTerminal.RenderText(editor, 50, 10).Replace("\r", "").Split('\n');
            string[] rows = Rows();
            Assert.Contains("  1 ", rows[1]);
            Assert.DoesNotContain("2", rows[2]);
            Assert.Contains("  2 ", rows[3]);
            editor.HandleInput(InputEvent.Pointer(5, 5, MouseAction.Wheel, wheelDelta: -120), Context);
            Assert.Contains("  3 ", Rows()[1]);
            Assert.Equal(3, editor.Line);
        }

        // The burst arrives before the next frame, so the rows on screen are those of the deleted text.
        [Fact]
        public void TheWheelRightAfterTheTextIsDeletedStaysInTheEmptyText() {
            TextEditor editor = Editor(string.Join("\n", Enumerable.Range(1, 40).Select(i => "line " + i)));
            TestTerminal.RenderText(editor, 50, 10);
            Press(editor, "PageDown PageDown Ctrl+A Delete");
            editor.HandleInput(InputEvent.Pointer(5, 5, MouseAction.Wheel, wheelDelta: -120), Context);
            Assert.Equal(1, editor.Line);
            Assert.Equal("", editor.Value);
        }

        [Fact]
        public void TextTheEditorCannotShowIsRefusedInsteadOfChanged() {
            // Half a surrogate pair does not survive as theory data.
            foreach (string text in new[] { "\0ab", "a\u001b[31mb", "a\ud800b" }) {
                Assert.Throws<ArgumentException>(() => new TextEditor("Text", text));
                TextEditor editor = Editor("kept", "End \"!\"");
                Assert.Throws<ArgumentException>(() => editor.Value = text);
                Assert.Equal("kept!", editor.Value);
                Assert.True(editor.Undo());
            }
        }

        [Fact]
        public void AnEditFromTheAppClosesAReplaceThatWasFoundInTheEarlierText() {
            TextEditor editor = Editor("abc", "F6 \"abc\" Enter \"X\"");
            editor.Insert("Q");
            Press(editor, "F4");
            Assert.Equal("Qabc", editor.Value);
            Press(editor, "F6 \"abc\" Enter \"X\"");
            Assert.True(editor.Undo());
            Press(editor, "F4");
            Assert.Equal("abc", editor.Value);
        }

        [Fact]
        public void TabTypesInTheEditorAndShiftTabLeavesIt() {
            var editor = new TextEditor("Text", "");
            var name = new TextInput("Name");
            AppState state = ConsoleApp.Run(new Rows(name, editor), options: AppTestHarness.Options("\"n\" Tab \"a\" Tab \"b\" Shift+Tab \"m\" Escape", out _));
            Assert.Equal("a   b", state["Text"]);
            Assert.Equal("nm", state["Name"]);
        }
    }
}
