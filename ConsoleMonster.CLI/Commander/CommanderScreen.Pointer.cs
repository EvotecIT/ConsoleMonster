using System;
using ConsoleMonster.Canvas;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;

namespace ConsoleMonster.Apps.Commander {
    internal sealed partial class CommanderScreen {
        private readonly ClickCounter _clicks = new ClickCounter();
        private volatile (Rect Bounds, CommanderSide Side)[] _areas = Array.Empty<(Rect, CommanderSide)>();
        private PanelEntry? _pressed;

        private static int FirstRow(CommanderPanel panel) => Math.Min(
            panel.CursorIndex / panel.PageSize * panel.PageSize, Math.Max(0, panel.Entries.Count - panel.PageSize));

        private void Pointer(InputEvent input) {
            if (input.MouseAction != MouseAction.Wheel &&
                (input.MouseAction != MouseAction.Down || input.MouseButton != 1)) { return; }
            int clicks = _clicks.Count(input);
            foreach (var (area, side) in _areas) {
                if (input.Column < area.X || input.Column >= area.Right || input.Row < area.Y || input.Row >= area.Bottom) { continue; }
                _model.ActiveSide = side;
                CommanderPanel panel = _model.Active;
                panel.ClearSearch();
                if (input.MouseAction == MouseAction.Wheel) {
                    _clicks.Reset();
                    panel.MoveCursor(-3 * Math.Sign(input.WheelDelta));
                    return;
                }
                int row = input.Row - area.Y - 2;
                if (row < 0 || row >= panel.PageSize || input.Column == area.X || input.Column == area.Right - 1) { return; }
                int index = FirstRow(panel) + row;
                if (index >= panel.Entries.Count) { return; }
                panel.CursorIndex = index;
                PanelEntry entry = panel.Entries[index];
                if (input.Column == area.X + 2 || input.Modifiers.HasFlag(KeyModifiers.Control)) {
                    panel.SetMark(entry, !panel.IsMarked(entry));
                    _clicks.Reset();
                } else if (clicks == 2 && ReferenceEquals(_pressed, entry)) {
                    _commands.Dispatch(InputEvent.Press(ConsoleKey.Enter), _context);
                    _clicks.Reset();
                }
                _pressed = entry;
                return;
            }
        }
    }
}
