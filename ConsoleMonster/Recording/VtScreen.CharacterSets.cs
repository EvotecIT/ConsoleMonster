using System;
using System.Text;

namespace ConsoleMonster.Sessions {
    internal sealed partial class VtScreen {
        private const char LineDrawingStart = '\u0060';

        // DEC special graphics for 0x60 to 0x7E, as VT100 terminals and the programs that still draw boxes with them define it.
        private static readonly string[] LineDrawing = {
            "\u25C6", "\u2592", "\u2409", "\u240C", "\u240D", "\u240A", "\u00B0", "\u00B1", "\u2424", "\u240B", "\u2518", "\u2510", "\u250C",
            "\u2514", "\u253C", "\u23BA", "\u23BB", "\u2500", "\u23BC", "\u23BD", "\u251C", "\u2524", "\u2534", "\u252C", "\u2502", "\u2264",
            "\u2265", "\u03C0", "\u2260", "\u00A3", "\u00B7"
        };

        private void PrintLine(int index) => Print(LineDrawing[index], narrow: true);

        // REP: the last printed character again. More than a screen of it only repeats the same rows.
        private void Repeat(int count) {
            string? glyph = _lastPrinted;
            if (glyph == null) { return; }
            bool narrow = Array.IndexOf(LineDrawing, glyph) >= 0;
            for (int i = Math.Min(count, Width * Height); i > 0; i--) { Print(glyph, narrow); }
        }

        // The two character sets a program designates (ESC ( and ESC )) and which of them it shifted in (SO, SI).
        private struct CharacterSets {
            private bool _first;
            private bool _second;

            internal bool Shifted;

            internal readonly bool DrawsLines => Shifted ? _second : _first;

            internal void Designate(char target, char set) {
                if (target == '(') { _first = set == '0'; }
                else if (target == ')') { _second = set == '0'; }
            }

            internal readonly void Append(StringBuilder output) {
                if (_first) { output.Append("\u001b(0"); }
                if (_second) { output.Append("\u001b)0"); }
                if (Shifted) { output.Append('\u000e'); }
            }
        }
    }
}
