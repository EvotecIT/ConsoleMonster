using System.Globalization;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Export;
using ConsoleMonster.Rendering;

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
                Move(output, _mainX, _mainY);
                output.Append(SgrEncoder.Encode(_mainStyle, ColorDepth.TrueColor)).Append("\u001b[?1049h");
                Draw(output, _alternate);
            }
            if (_top > 0 || _bottom < Height - 1) { output.Append("\u001b[").Append(Number(_top + 1)).Append(';').Append(Number(_bottom + 1)).Append('r'); }
            Move(output, _x, _y);
            output.Append(SgrEncoder.Encode(_style, ColorDepth.TrueColor));
            if (!_autowrap) { output.Append("\u001b[?7l"); }
            if (!CursorVisible) { output.Append("\u001b[?25l"); }
            if (SynchronizedOutput) { output.Append("\u001b[?2026h"); }
            return output.ToString();
        }

        private static void Draw(StringBuilder output, CellBuffer screen) {
            for (int y = 0; y < screen.Height; y++) { AsciicastWriter.AppendRow(output, screen, y); }
        }

        private static void Move(StringBuilder output, int x, int y) =>
            output.Append("\u001b[").Append(Number(y + 1)).Append(';').Append(Number(x + 1)).Append('H');

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
