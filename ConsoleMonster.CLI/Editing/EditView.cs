using System;
using System.Collections.Generic;
using System.IO;
using ConsoleMonster.Highlighting;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Editing {
    internal sealed class EditView : InteractiveView {
        private readonly EditFile _file;
        private readonly EditBuffer _buffer;
        private readonly EditArea _area;
        private readonly FindBar _find = new FindBar();
        private bool _quitting;
        private string? _saveWarning;

        internal EditView(EditFile file, PromptLabels labels) : base(labels) {
            _file = file;
            _buffer = new EditBuffer(file.Text);
            _area = new EditArea(_buffer, Caret, _find, Highlighters.ForPath(file.Name));
        }

        private bool Dirty => _file.Text != _buffer.Text;

        protected override IWidget Build(ViewFrame frame) {
            var rows = new Rows();
            int caret = _buffer.Editor.Caret;
            int line = _buffer.Text.AsSpan(0, caret).Count('\n') + 1;
            int column = caret - _buffer.Text.AsSpan(0, caret).LastIndexOf('\n');
            string title = _quitting ? "Discard unsaved edits?" : (Dirty ? "* " : "") + Markup.Escape(_file.Name);
            rows.Add(new HeaderBar(title) { HeaderRight = (_file.IsNew ? "New  " : "") + $"Ln {line}  Col {column}" }, LayoutSize.Fixed(1));
            if (_saveWarning != null) {
                rows.Add(TextBlock.Plain(_saveWarning, ThemeToken.Warn));
                rows.Add(TextBlock.Plain("Esc to keep editing"));
                return rows;
            }
            _area.Input.Height = Math.Max(1, frame.Height - 2);
            rows.Add(_area, LayoutSize.Fraction());
            if (_find.Open) {
                rows.Add(_find.Widget(Labels, screenBottom: true), LayoutSize.Fixed(1));
            } else {
                var bindings = new List<KeyBinding>();
                AddBindings(bindings, frame);
                rows.Add(new KeyFooter(bindings) { Toast = _quitting ? null : CurrentToast }, LayoutSize.Fixed(1));
            }
            return rows;
        }

        private static KeyChord Ctrl(ConsoleKey key) => new KeyChord(key, KeyModifiers.Control);

        public override void AddBindings(List<KeyBinding> bindings, ViewFrame frame) {
            if (_saveWarning != null) {
                bindings.Add(new KeyBinding("Keep editing", Cancel, new KeyChord(ConsoleKey.Escape)));
                return;
            }
            if (_find.Open) { FindBar.AddKeys(bindings, Labels); return; }
            if (_quitting) {
                bindings.Add(new KeyBinding("Keep editing", () => _quitting = false, new KeyChord(ConsoleKey.Escape)));
                bindings.Add(new KeyBinding("Discard", () => IsDone = true, Ctrl(ConsoleKey.D)));
                bindings.Add(new KeyBinding("Save and close", Save, Ctrl(ConsoleKey.S)));
                return;
            }
            bindings.Add(new KeyBinding(Labels.KeySave, Save, Ctrl(ConsoleKey.S), new KeyChord(ConsoleKey.F2)) { KeyText = "ctrl+s" });
            bindings.Add(new KeyBinding(Labels.KeySearch, () => { _find.Start(); Search(); }, Ctrl(ConsoleKey.F)));
            bindings.Add(new KeyBinding("Undo", () => _buffer.Restore(false), Ctrl(ConsoleKey.Z)));
            bindings.Add(new KeyBinding("Redo", () => _buffer.Restore(true), Ctrl(ConsoleKey.Y)));
            bindings.Add(new KeyBinding(Labels.KeyClose, Cancel, new KeyChord(ConsoleKey.Escape), Ctrl(ConsoleKey.Q), new KeyChord(ConsoleKey.F10)) { KeyText = "esc" });
            bindings.Add(new KeyBinding(Labels.KeyHelp, () => KeyMapOpen = true, new KeyChord(ConsoleKey.F1)) { Order = KeyFooter.HelpOrder });
        }

        public override void Cancel() {
            if (_saveWarning != null) { _saveWarning = null; return; }
            if (_find.Open) { _find.Clear(); return; }
            if (!Dirty) { IsDone = true; }
            else { _quitting = !_quitting; }
        }

        private void Save() {
            try {
                _saveWarning = _file.Save(_buffer.Text);
                if (_saveWarning != null) { _quitting = false; return; }
                if (_quitting) { IsDone = true; }
                else { ShowToast(new Toast("Saved " + _file.Name)); }
            } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException) {
                _quitting = false;
                ShowToast(new Toast(ex.Message, StatusKind.Fail, TimeSpan.FromSeconds(6)));
            }
        }

        protected override bool HandlePriorityInput(InputEvent input) {
            if (!_find.Open) { return false; }
            if (input.Is(ConsoleKey.S, KeyModifiers.Control) || input.Is(ConsoleKey.F2)) {
                _find.Clear();
                Save();
                return true;
            }
            switch (_find.Handle(input)) {
                case FindKey.Edited: Search(); break;
                case FindKey.Next: if (_find.Step(1)) { Reveal(); } break;
                case FindKey.Previous: if (_find.Step(-1)) { Reveal(); } break;
                case FindKey.Closed: _find.Clear(); break;
            }
            return true;
        }

        private void Search() {
            // Search the original buffer as one string. The find bar is single-line
            // and its match offsets then map directly to soft-wrapped editor rows.
            _find.Search(new[] { _buffer.Text }, 0, _buffer.Editor.Caret);
            if (_find.Current >= 0) { Reveal(); }
        }

        private void Reveal() {
            _buffer.Editor.ClearSelection();
            _buffer.Editor.MoveTo(_find.Matches[_find.Current].Start);
        }

        protected override bool HandleUnbound(InputEvent input) {
            if (_quitting || _saveWarning != null) { return true; }
            if (input.Kind == InputEventKind.Mouse) {
                if (input.MouseAction == MouseAction.Wheel) {
                    return _buffer.Handle(InputEvent.Press(input.WheelDelta > 0 ? ConsoleKey.UpArrow : ConsoleKey.DownArrow));
                }
                return _area.Input.HandleInput(input, LastFrame!.Context);
            }
            try { return _buffer.Handle(input); }
            catch (ArgumentException ex) { ShowToast(new Toast(ex.Message, StatusKind.Fail)); return true; }
        }
    }
}
