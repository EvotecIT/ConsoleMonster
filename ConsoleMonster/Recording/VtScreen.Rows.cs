using System;

namespace ConsoleMonster.Sessions {
    internal sealed partial class VtScreen {
        /// <summary>How the text of a row ends.</summary>
        internal enum RowEnd : byte {
            /// <summary>The line ends here.</summary>
            Line,
            /// <summary>The line goes on in the next row.</summary>
            Continues,
            /// <summary>The line goes on in the next row, and the last cell is blank because a wide character did not fit.</summary>
            ContinuesAfterBlank
        }

        /// <summary>Receives each row that scrolls off the top of the main screen.</summary>
        internal Action<string, RowEnd>? RowScrolledOff { get; set; }

        /// <summary>Called after the whole main screen was erased.</summary>
        internal Action? ScreenCleared { get; set; }

        /// <summary>The text of a row of the main screen, also while a program draws on the alternate one.</summary>
        internal string MainRow(int y, out RowEnd end) {
            end = _rowEnds[y];
            return _main.GetRowText(y);
        }

        /// <summary>The cursor's row and column on the main screen.</summary>
        internal void MainCursor(out int x, out int y, out bool pastEdge) {
            x = _onAlternate ? _mainX : _x;
            y = _onAlternate ? _mainY : _y;
            pastEdge = _onAlternate ? _mainWrap : _pendingWrap;
        }

        /// <summary>Resizes as a terminal does: in a lower window the rows above the cursor scroll off, so the cursor's row stays.</summary>
        internal void ResizeAroundCursor(int width, int height) {
            int row = _onAlternate ? _mainY : _y;
            if (row >= height) {
                int lines = row - height + 1;
                bool alternate = _onAlternate;
                _onAlternate = false;
                _top = 0;
                _bottom = Height - 1;
                ScrollUp(lines);
                _onAlternate = alternate;
                if (alternate) { _mainY -= lines; } else { _y -= lines; }
            }
            Resize(width, height);
        }

        /// <summary>The lowest row of the main screen that text was written to since <see cref="ForgetLowestRow"/>, or -1.</summary>
        internal int LowestRow { get; private set; } = -1;

        internal void ForgetLowestRow() => LowestRow = -1;

        private void EndRow(RowEnd end) {
            if (!_onAlternate) { _rowEnds[_y] = end; }
        }
    }
}
