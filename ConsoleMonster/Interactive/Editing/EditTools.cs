using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Input;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Interactive.Editing {
    /// <summary>
    /// Everything an editor does around typing: find, replace, go to a line, undo and redo, with the rows drawn under the
    /// text while one of them is open. Shared by the <see cref="TextEditor"/> control and the full-screen file editor.
    /// </summary>
    internal sealed class EditTools {
        // Many terminals send the same byte for Ctrl+H and Backspace.
        internal static readonly KeyChord[] ReplaceKeys = {
            Ctrl(ConsoleKey.H), new KeyChord(ConsoleKey.F6), new KeyChord(ConsoleKey.R, KeyModifiers.Alt)
        };
        private static readonly KeyChord[] AllKeys = {
            new KeyChord(ConsoleKey.F4), new KeyChord(ConsoleKey.A, KeyModifiers.Alt), new KeyChord(ConsoleKey.Enter, KeyModifiers.Control)
        };
        private readonly EditBuffer _buffer;
        private LineEditor? _replacement;
        private LineEditor? _line;
        private string? _problem;
        // A refused paste: Enter must not replace with the text that was there before it.
        private bool _refused;

        private string _copied = string.Empty;

        internal EditTools(EditBuffer buffer) { _buffer = buffer; }

        /// <summary>Replaces the system clipboard. Without either, copied text can still be pasted in this editor.</summary>
        internal Func<string, bool>? Clipboard { get; set; }

        /// <summary>The clipboard of the terminal the running app is shown on; null is the process's own.</summary>
        internal Func<string, bool>? AppClipboard { get; set; }

        internal FindBar Find { get; } = new FindBar();

        /// <summary>Whether find, replace or go to line has the keys.</summary>
        internal bool Open => _line != null || _replacement != null || Find.Open;

        /// <summary>Whether the open replace bar uses this key to replace every match.</summary>
        internal bool Replaces(KeyChord chord) => _replacement != null && Array.IndexOf(AllKeys, chord) >= 0;

        /// <summary>Rows the open tool needs under the text.</summary>
        internal int Rows => _replacement != null ? 2 : Open ? 1 : 0;

        /// <summary>How many matches the last key replaced; the owner reads it once to report it.</summary>
        internal int Replaced { get; set; }

        private static KeyChord Ctrl(ConsoleKey key) => new KeyChord(key, KeyModifiers.Control);

        internal static bool Matches(KeyChord[] keys, InputEvent input) => Array.Exists(keys, key => key.Matches(input));

        internal void Close() {
            Find.Clear();
            _replacement = null;
            _line = null;
            _problem = null;
            _refused = false;
        }

        /// <summary>The keys that open the tools and the ones that undo, for a footer or a key map.</summary>
        internal void AddBindings(List<KeyBinding> keys, PromptLabels labels) {
            if (Open) { AddOpenKeys(keys, labels); return; }
            keys.Add(new KeyBinding(labels.KeySearch, StartFind, Ctrl(ConsoleKey.F)) { Order = 70 });
            if (!_buffer.ReadOnly) { keys.Add(new KeyBinding(labels.KeyReplace, StartReplace, ReplaceKeys) { KeyText = "ctrl+h/f6", Order = 71 }); }
            keys.Add(new KeyBinding(labels.KeyGoToLine, StartLine, Ctrl(ConsoleKey.G)) { Order = 72 });
            keys.Add(new KeyBinding(labels.KeyAll, _buffer.SelectAll, Ctrl(ConsoleKey.A)) { Order = 75, InFooter = false });
            // Ctrl+C ends an app, so copying has a key of its own.
            keys.Add(new KeyBinding(labels.KeyCopy, () => Copy(false), new KeyChord(ConsoleKey.C, KeyModifiers.Alt), new KeyChord(ConsoleKey.Insert, KeyModifiers.Control)) { Order = 76, InFooter = false });
            if (_buffer.ReadOnly) { return; }
            keys.Add(new KeyBinding(labels.KeyCut, () => Copy(true), Ctrl(ConsoleKey.X)) { Order = 77, InFooter = false });
            // Most terminals paste themselves; a key that still arrives inserts what was copied here.
            keys.Add(new KeyBinding(labels.KeyPaste, Paste, Ctrl(ConsoleKey.V)) { Order = 78, InFooter = false });
            keys.Add(new KeyBinding(labels.KeyUndo, () => _buffer.Restore(false), Ctrl(ConsoleKey.Z)) { Order = 73 });
            keys.Add(new KeyBinding(labels.KeyRedo, () => _buffer.Restore(true), Ctrl(ConsoleKey.Y)) { Order = 74 });
        }

        /// <summary>Told when pasting the copied text was refused.</summary>
        internal Action<EditException>? Refused { get; set; }

        private void Paste() {
            try { _buffer.Insert(_copied); }
            catch (EditException error) { Refused?.Invoke(error); }
        }

        private void Copy(bool cut) {
            string text = _buffer.SelectedText;
            if (text.Length == 0) { return; }
            _copied = text;
            (Clipboard ?? AppClipboard ?? InteractiveClipboard.ForTarget(Terminal.Target))(text);
            if (cut) { _buffer.DeleteSelection(); }
        }

        private void AddOpenKeys(List<KeyBinding> keys, PromptLabels labels) {
            if (_replacement == null && _line == null) { FindBar.AddKeys(keys, labels); return; }
            Action none = () => { };
            keys.Add(new KeyBinding(_line != null ? labels.KeyGoToLine : Find.Open ? labels.KeyNext : labels.KeyReplace, none, new KeyChord(ConsoleKey.Enter)) { Order = 1 });
            if (_replacement != null) {
                if (!Find.Open) { keys.Add(new KeyBinding(labels.KeyReplaceAll, none, AllKeys) { KeyText = "f4", Order = 2 }); }
                keys.Add(new KeyBinding(labels.KeyNext, none, new KeyChord(ConsoleKey.F3)) { Order = 3 });
            }
            keys.Add(new KeyBinding(labels.KeyClose, none, new KeyChord(ConsoleKey.Escape)) { Order = 4 });
        }

        internal void StartFind() { Find.Start(); Search(); }

        internal void StartLine() { _line = new LineEditor(); _problem = null; }

        internal void StartReplace() {
            _replacement = new LineEditor();
            if (Find.Current >= 0) { Find.Close(keep: true); }
            else { Find.Start(); }
        }

        /// <summary>Handles a key or paste while a tool is open.</summary>
        internal void Handle(InputEvent input, PromptLabels labels) {
            if (_line != null) { HandleLine(input, _line, labels); return; }
            if (_replacement != null) { HandleReplace(input, _replacement, labels); return; }
            if (!_buffer.ReadOnly && Matches(ReplaceKeys, input)) { StartReplace(); return; }
            switch (Find.Handle(input)) {
                case FindKey.Edited: Search(); break;
                case FindKey.Next: Step(1); break;
                case FindKey.Previous: Step(-1); break;
                case FindKey.Closed: Find.Clear(); break;
            }
        }

        private void HandleLine(InputEvent input, LineEditor line, PromptLabels labels) {
            if (input.Is(ConsoleKey.Escape)) { Close(); return; }
            if (input.Is(ConsoleKey.Enter)) {
                if (int.TryParse(line.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && _buffer.GoToLine(number)) { _line = null; return; }
                line.Text = string.Empty;
                _problem = labels.EditorNoLine;
                return;
            }
            string? text = input.Kind == InputEventKind.Paste ? input.Text : input.IsText ? input.Char.ToString() : null;
            if (text != null && !text.All(digit => digit >= '0' && digit <= '9')) {
                line.Text = string.Empty;
                _problem = labels.EditorNoLine;
                return;
            }
            if (line.Handle(input)) { _problem = null; }
        }

        private void HandleReplace(InputEvent input, LineEditor replacement, PromptLabels labels) {
            if (!_refused) { _problem = null; }
            if (input.Is(ConsoleKey.Escape)) { Close(); return; }
            if (input.Is(ConsoleKey.F3)) { Step(1); return; }
            if (input.Is(ConsoleKey.F3, KeyModifiers.Shift)) { Step(-1); return; }
            if (input.Is(ConsoleKey.Tab) || (Find.Open && input.Is(ConsoleKey.Enter))) {
                if (!Find.Open) { Find.Start(); }
                else if (Find.Current >= 0) { Find.Close(keep: true); }
                return;
            }
            if (!Find.Open) {
                bool all = Matches(AllKeys, input);
                if (all || input.Is(ConsoleKey.Enter)) {
                    if (_refused) { return; }
                    try {
                        int count = all ? Find.Matches.Count : 1;
                        _buffer.Replace(Find, replacement.Text, all);
                        Close();
                        Replaced = count;
                    } catch (EditException error) { _problem = error.Describe(labels); }
                    return;
                }
            }
            // A line editor normally flattens pasted lines and trims whitespace.
            // Never silently change what a user is about to replace throughout a text.
            if (input.Kind == InputEventKind.Paste) {
                string text = input.Text ?? string.Empty;
                if (text.Length == 0) { return; }
                LineEditor target = Find.Open ? Find.Editor : replacement;
                EditProblem? problem = text.Any(char.IsControl) ? EditProblem.Characters
                    : text.Length > (long)_buffer.Limit - target.Length + target.SelectionEnd - target.SelectionStart ? EditProblem.TooLong : (EditProblem?)null;
                if (problem.HasValue) {
                    _problem = new EditException(problem.Value).Describe(labels);
                    _refused = true;
                    return;
                }
                if (target.HasSelection) { target.Handle(InputEvent.Press(ConsoleKey.Delete)); }
                target.Insert(text);
                Accepted();
                if (Find.Open) { Search(); }
                return;
            }
            if (Find.Open) {
                if (Find.Handle(input) == FindKey.Edited) { Accepted(); Search(); }
            } else if (replacement.Handle(input)) { Accepted(); }
        }

        private void Accepted() { _refused = false; _problem = null; }

        private void Step(int delta) { if (Find.Step(delta)) { Reveal(); } }

        // The whole text is searched as one string: the bar is single-line, and its match offsets then map
        // directly to soft-wrapped rows.
        private void Search() {
            Find.Search(new[] { _buffer.Text }, 0, _buffer.Editor.SelectionStart);
            if (Find.Current >= 0) { Reveal(); }
        }

        private void Reveal() {
            _buffer.Editor.ClearSelection();
            _buffer.Editor.MoveTo(Find.Matches[Find.Current].Start);
        }

        /// <summary>Draws the open tool on its rows.</summary>
        internal void Draw(Region region, RenderContext context, PromptLabels labels) {
            if (region.Height <= 0) { return; }
            Region last = region.Sub(0, region.Height - 1, region.Width, 1);
            if (_line != null) { FindBar.DrawLine(last, context, labels.EditorLine, _line, true, _problem ?? string.Empty, ThemeToken.Warn); return; }
            if (_replacement != null) {
                if (region.Height > 1) { Find.Draw(region.Sub(0, 0, region.Width, 1), context, labels); }
                else if (Find.Open) { Find.Draw(last, context, labels); return; }
                FindBar.DrawLine(last, context, labels.ReplaceWith, _replacement, !Find.Open, _problem ?? string.Empty, ThemeToken.Warn);
                return;
            }
            if (Find.Open) { Find.Draw(last, context, labels); }
        }

        /// <summary>The open tool as a widget, for a view that stacks rows.</summary>
        internal IWidget Widget(PromptLabels labels) => new ToolRows(this, labels);

        private sealed class ToolRows : IWidget {
            private readonly EditTools _tools;
            private readonly PromptLabels _labels;
            internal ToolRows(EditTools tools, PromptLabels labels) { _tools = tools; _labels = labels; }
            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(constraints.MaxHeight, _tools.Rows));
            public void Render(Region region, RenderContext context) => _tools.Draw(region, context, _labels);
        }
    }
}
