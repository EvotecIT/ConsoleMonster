using System;
using ConsoleMonster.Canvas;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;

namespace ConsoleMonster.Apps.Commander {
    internal sealed partial class CommanderScreen {
        private readonly ClickCounter _clicks = new ClickCounter();
        private readonly record struct PanelArea(Rect Bounds, CommanderSide Side, int First, int Rows,
            System.Collections.Generic.IReadOnlyList<PanelEntry> Entries);
        private volatile PanelArea[] _areas = Array.Empty<PanelArea>();

        private PanelArea Snapshot(Rect bounds, CommanderSide side) {
            var panel = side == CommanderSide.Left ? _model.Left : _model.Right;
            return new PanelArea(bounds, side, panel.FirstVisibleRow, panel.PageSize, panel.Entries);
        }
        private PanelEntry? _pressed;

        private static int FirstRow(CommanderPanel panel) {
            int first = Math.Min(panel.FirstVisibleRow, Math.Max(0, panel.Entries.Count - panel.PageSize));
            if (panel.CursorIndex < first || panel.CursorIndex >= first + panel.PageSize) {
                first = Math.Min(panel.CursorIndex / panel.PageSize * panel.PageSize, Math.Max(0, panel.Entries.Count - panel.PageSize));
            }
            return panel.FirstVisibleRow = first;
        }

        private void Pointer(InputEvent input) {
            if (input.MouseAction != MouseAction.Wheel &&
                (input.MouseAction != MouseAction.Down || input.MouseButton != 1)) { return; }
            int clicks = _clicks.Count(input);
            foreach (var (area, side, first, rows, entries) in _areas) {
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
                if (row < 0 || row >= rows || input.Column == area.X || input.Column == area.Right - 1) { return; }
                int index = first + row;
                if (!ReferenceEquals(entries, panel.Entries) || index >= entries.Count) { return; }
                panel.FirstVisibleRow = first;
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
