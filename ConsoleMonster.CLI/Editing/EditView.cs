using System;
using System.Collections.Generic;
using System.IO;
using ConsoleMonster.Canvas;
using ConsoleMonster.Highlighting;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Interactive.Editing;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Editing {
    internal sealed class EditView : InteractiveView {
        private readonly EditFile _file;
        private readonly EditBuffer _buffer;
        private readonly EditTools _tools;
        private readonly EditSurface _surface;
        private bool _quitting;
        private string? _saveWarning;

        internal EditView(EditFile file, PromptLabels labels, int line = 1) : base(labels) {
            _file = file;
            _buffer = new EditBuffer(file.Text, EditFile.Limit);
            if (!_buffer.GoToLine(line)) { throw new ArgumentException($"Line {line} is outside the file."); }
            _tools = new EditTools(_buffer) { Refused = error => ShowToast(new Toast(error.Describe(Labels), StatusKind.Fail)) };
            _surface = new EditSurface(_buffer, Caret, _tools.Find) { Syntax = Highlighters.ForPath(file.Name) };
        }

        private bool Dirty => _file.Text != _buffer.Text;

        protected override IWidget Build(ViewFrame frame) {
            var rows = new Rows();
            _buffer.Position(out int line, out int column);
            string title = _quitting ? "Discard unsaved edits?" : (Dirty ? "* " : "") + Markup.Escape(_file.Name);
            rows.Add(new HeaderBar(title) { HeaderRight = (_file.IsNew ? "New  " : "") + PromptLabels.Format(Labels.EditorPosition, line, column) }, LayoutSize.Fixed(1));
            if (_saveWarning != null) {
                rows.Add(TextBlock.Plain(_saveWarning, ThemeToken.Warn));
                rows.Add(TextBlock.Plain("Esc to keep editing"));
                return rows;
            }
            rows.Add(new Surface(_surface), LayoutSize.Fraction());
            if (_tools.Open) {
                rows.Add(_tools.Widget(Labels), LayoutSize.Fixed(_tools.Rows));
            } else {
                var bindings = new List<KeyBinding>();
                AddBindings(bindings, frame);
                rows.Add(new KeyFooter(bindings) { Toast = _quitting ? null : CurrentToast }, LayoutSize.Fixed(1));
            }
            return rows;
        }

        private static readonly KeyChord[] SaveKeys = {
            Ctrl(ConsoleKey.S), new KeyChord(ConsoleKey.F2), new KeyChord(ConsoleKey.S, KeyModifiers.Alt)
        };

        private static KeyChord Ctrl(ConsoleKey key) => new KeyChord(key, KeyModifiers.Control);

        public override void AddBindings(List<KeyBinding> bindings, ViewFrame frame) {
            if (_saveWarning != null) {
                bindings.Add(new KeyBinding("Keep editing", Cancel, new KeyChord(ConsoleKey.Escape)));
                return;
            }
            if (_tools.Open) { _tools.AddBindings(bindings, Labels); return; }
            if (_quitting) {
                bindings.Add(new KeyBinding("Keep editing", () => _quitting = false, new KeyChord(ConsoleKey.Escape)));
                bindings.Add(new KeyBinding("Discard", () => IsDone = true, Ctrl(ConsoleKey.D)));
                bindings.Add(new KeyBinding("Save and close", Save, SaveKeys));
                return;
            }
            bindings.Add(new KeyBinding(Labels.KeySave, Save, SaveKeys) { KeyText = "ctrl+s/f2" });
            _tools.AddBindings(bindings, Labels);
            bindings.Add(new KeyBinding(Labels.KeyClose, Cancel, new KeyChord(ConsoleKey.Escape), Ctrl(ConsoleKey.Q), new KeyChord(ConsoleKey.F10)) { KeyText = "esc" });
            bindings.Add(new KeyBinding(Labels.KeyHelp, () => KeyMapOpen = true, new KeyChord(ConsoleKey.F1)) { Order = KeyFooter.HelpOrder });
        }

        public override void Cancel() {
            if (_saveWarning != null) { _saveWarning = null; return; }
            if (_tools.Open) { _tools.Close(); return; }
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
            if (!_tools.Open) { return false; }
            if (EditTools.Matches(SaveKeys, input)) {
                _tools.Close();
                Save();
                return true;
            }
            _tools.Handle(input, Labels);
            if (_tools.Replaced > 0) {
                ShowToast(new Toast(PromptLabels.Format(Labels.ReplacedCount, _tools.Replaced)));
                _tools.Replaced = 0;
            }
            return true;
        }

        protected override bool HandleUnbound(InputEvent input) {
            if (_quitting || _saveWarning != null) { return true; }
            if (input.Kind == InputEventKind.Mouse) {
                if (input.MouseAction == MouseAction.Wheel) {
                    _surface.Scroll(input.WheelDelta > 0 ? -3 : 3);
                    return true;
                }
                return _surface.Input.HandleInput(input, LastFrame!.Context);
            }
            try { return _buffer.Handle(input); }
            catch (EditException ex) { ShowToast(new Toast(ex.Describe(Labels), StatusKind.Fail)); return true; }
        }

        private sealed class Surface : IWidget {
            private readonly EditSurface _surface;
            internal Surface(EditSurface surface) { _surface = surface; }
            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, constraints.MaxHeight);
            public void Render(Region region, RenderContext context) => _surface.Draw(region, context);
        }
    }
}
