using System;
using System.Globalization;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Export;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Sessions {
    internal sealed partial class VtScreen {
        /// <summary>
        /// Terminal output that draws the current screen on an empty terminal of the same size and leaves the cursor, style and
        /// modes where later output expects them. Rows that already scrolled away are not part of it.
        /// </summary>
        internal string RestoreSequence() {
            StringBuilder output = new StringBuilder();
            Draw(output, _main);
            if (_onAlternate) {
                AppendCursor(output, _main, _mainX, _mainY, _mainWrap, _mainOrigin, 0, _mainStyle, _mainSets);
                output.Append("\u001b[?1049h");
                AppendDefaults(output);
                Draw(output, _alternate);
            }
            AppendLastPrinted(output);
            // The scroll region is set after the saved cursors, so their rows count from the top of the screen.
            AppendCursor(output, Current, _savedX, _savedY, _savedWrap, _savedOrigin, 0, _savedStyle, _savedSets);
            output.Append("\u001b7");
            AppendDefaults(output);
            if (_top > 0 || _bottom < Height - 1) { output.Append("\u001b[").Append(Number(_top + 1)).Append(';').Append(Number(_bottom + 1)).Append('r'); }
            AppendCursor(output, Current, _x, _y, _pendingWrap, _origin, _origin ? _top : 0, _style, _sets);
            if (_link != null) { output.Append("\u001b]8;").Append(_linkIsPart ? HyperlinkTarget.PartParameter : string.Empty).Append(';').Append(_link).Append("\u001b\\"); }
            if (!_autowrap) { output.Append("\u001b[?7l"); }
            if (!CursorVisible) { output.Append("\u001b[?25l"); }
            if (SynchronizedOutput) { output.Append("\u001b[?2026h"); }
            // Later output finishes a sequence or character that is still incomplete, so nothing may follow it.
            return output.Append(IncompleteSequence()).ToString();
        }

        // A program can ask for the last printed character again, so a cell that shows it is drawn last.
        private void AppendLastPrinted(StringBuilder output) {
            if (_lastPrinted == null) { return; }
            CellBuffer screen = Current;
            for (int y = 0; y < Height; y++) {
                for (int x = 0; x < Width; x++) {
                    if (screen[x, y].Glyph != _lastPrinted) { continue; }
                    Move(output, x, y);
                    Style? current = null;
                    CellEncoder.AppendRun(output, screen, y, x, x + Math.Max(1, (int)screen[x, y].Width), ColorDepth.TrueColor, ref current, false, true, document: true);
                    AppendDefaults(output);
                    return;
                }
            }
            // No cell shows it any more: it is printed on empty cells and erased again. The last column stays out of it,
            // because printing there changes how the next character wraps.
            // An x goes before it, because an accent would otherwise join the text of the screen.
            int width = 1 + DisplayWidth.Measure(_lastPrinted);
            for (int y = 0; y < Height; y++) {
                for (int x = 0, blank = 0; x < Width - 1; x++) {
                    Cell cell = screen[x, y];
                    blank = !cell.IsContinuation && string.IsNullOrWhiteSpace(cell.Glyph) && cell.Style.Equals(Style.Plain) ? blank + 1 : 0;
                    if (blank < width) { continue; }
                    Move(output, x - width + 1, y);
                    output.Append('x').Append(_lastPrinted);
                    Move(output, x - width + 1, y);
                    output.Append("\u001b[").Append(Number(width)).Append('X');
                    return;
                }
            }
        }

        private static void AppendCursor(StringBuilder output, CellBuffer screen, int x, int y, bool wrap, bool origin, int firstRow, Style style, CharacterSets sets) {
            if (origin) { output.Append("\u001b[?6h"); }
            if (wrap) {
                // Only printing in the last column makes a terminal wrap before the next character, so that cell is printed again.
                x = screen.Width - 1;
                if (x > 0 && screen[x, y].IsContinuation) { x--; }
            }
            Move(output, x, y - firstRow);
            if (wrap) {
                Style? current = null;
                CellEncoder.AppendRun(output, screen, y, x, screen.Width, ColorDepth.TrueColor, ref current, false, true, document: true);
            }
            output.Append(SgrEncoder.Encode(style, ColorDepth.TrueColor));
            sets.Append(output);
        }

        private static void AppendDefaults(StringBuilder output) => output.Append("\u001b[?6l\u001b[0m\u001b(B\u001b)B\u000f");

        private string IncompleteSequence() {
            switch (_state) {
                case 1: return "\u001b";
                case 2: return "\u001b[" + _params + (_intermediate == '\0' ? string.Empty : _intermediate.ToString());
                case 3: return "\u001b]" + _osc;
                case 4: return "\u001b]" + _osc + "\u001b";
                case 5: return "\u001b" + _designated;
                case 6: return "\u001bP";
                case 7: return "\u001bP\u001b";
                default: return _pendingHigh == '\0' ? string.Empty : _pendingHigh.ToString();
            }
        }

        private static void Draw(StringBuilder output, CellBuffer screen) {
            for (int y = 0; y < screen.Height; y++) { AsciicastWriter.AppendRow(output, screen, y); }
        }

        private static void Move(StringBuilder output, int x, int y) =>
            output.Append("\u001b[").Append(Number(y + 1)).Append(';').Append(Number(x + 1)).Append('H');

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
