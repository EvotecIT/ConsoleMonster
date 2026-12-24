using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Interactive {
    /// <summary>
    /// Draws a prompt in the scrollback, below the cursor, without taking over the screen. The region is redrawn in place
    /// line by line (only changed lines are written), grows by scrolling when needed, and on completion is replaced by a
    /// one-line summary that stays in the scrollback like any other output. Lines are kept one cell narrower than the
    /// window so the terminal never wraps them; after a narrowing resize the reflowed height is accounted for.
    /// </summary>
    internal sealed class InlineSurface : IPromptSurface {
        private const string Csi = "\u001b[";
        private readonly ITerminalWriter _writer;
        private readonly bool _ownsWriter;
        private readonly TerminalProfile _profile;
        private readonly Func<int[]?>? _sizeSource;
        private readonly int? _maxHeight;
        private readonly List<string> _rows = new List<string>();
        private readonly List<int> _rowWidths = new List<int>();
        private readonly StringBuilder _sb = new StringBuilder(4096);
        private int _windowWidth;
        private int _windowHeight;
        private int _cursorRow;
        private int _cursorColumn;
        private int _moveUpOnFullDraw;
        private bool _full = true;
        private bool _drawn;
        private bool _completed;
        private bool _startOnNewLine;

        public InlineSurface(TerminalProfile profile, ITerminalWriter? writer = null, int? maxHeight = null, Func<int[]?>? sizeSource = null) {
            _profile = profile ?? throw new ArgumentNullException(nameof(profile));
            _ownsWriter = writer == null;
            _writer = writer ?? TerminalWriterFactory.Create(profile);
            _maxHeight = maxHeight;
            _sizeSource = sizeSource;
            ReadSize(out _windowWidth, out _windowHeight);
            if (writer == null) {
                // On Unix the column is unknown (querying it would read the reply from the keyboard input): the area starts on
                // a new line, so text before it (Write-Host -NoNewline) is never overwritten.
                _startOnNewLine = StartOnNewLine(Output.ConsoleCursor.CanQuery, () => Console.CursorLeft, () => Console.CursorTop);
            }
        }

        /// <summary>
        /// Whether the area starts on a new line: when the cursor is past the start of a line, or when its column is unknown
        /// (never queried when <paramref name="canQuery"/> is false).
        /// </summary>
        internal static bool StartOnNewLine(bool canQuery, Func<int> readLeft, Func<int> readTop) =>
            !Output.ConsoleCursor.TryGetPosition(canQuery, readLeft, readTop, out int left, out _) || left > 0;

        public int Width => Math.Max(10, _windowWidth - 1);

        public int Height {
            get {
                int available = Math.Max(3, _windowHeight - 2);
                return Math.Max(3, Math.Min(available, _maxHeight ?? 24));
            }
        }

        public bool IsInline => true;

        // Pointer reports count rows from the top of the window; the area's first row is found from the console cursor,
        // which only Windows can read without a terminal query (see ConsoleCursor). Elsewhere the mouse stays off inline.
        internal bool CanLocate => _ownsWriter && Output.ConsoleCursor.CanQuery;

        // Pointer rows count from the top of the window: VT reports do, and the event loop moves native console records
        // (screen-buffer rows) into the window the same way. The cursor is a screen-buffer row, so the window top comes off.
        internal int? PointerOrigin {
            get {
                if (!CanLocate || !_drawn || !Output.ConsoleCursor.TryGetPosition(out _, out int top)) { return null; }
                try { return top - Console.WindowTop - _cursorRow; }
                catch (Exception ex) when (ex is System.IO.IOException || ex is InvalidOperationException || ex is PlatformNotSupportedException) { return null; }
            }
        }

        private bool Hyperlinks => _profile.SupportsHyperlinks;

        public bool Refresh() {
            ReadSize(out int width, out int height);
            if (width == _windowWidth && height == _windowHeight) {
                return false;
            }
            int newUsable = Math.Max(1, width);
            int up = _cursorRow;
            if (width < _windowWidth && _drawn) {
                // The terminal reflows our lines at the new width: count the rows they occupy now above the cursor.
                up = 0;
                for (int i = 0; i < _cursorRow && i < _rowWidths.Count; i++) {
                    up += Math.Max(1, (_rowWidths[i] + newUsable - 1) / newUsable);
                }
                up += _cursorColumn / newUsable;
            }
            _moveUpOnFullDraw = up;
            _windowWidth = width;
            _windowHeight = height;
            _full = true;
            return true;
        }

        public void Invalidate() {
            // A resize that is still waiting for its frame already counted the rows the terminal reflowed.
            if (!_full) { _moveUpOnFullDraw = _cursorRow; }
            _full = true;
        }

        public void Present(CellBuffer frame, Caret? caret) {
            if (frame == null) {
                throw new ArgumentNullException(nameof(frame));
            }
            int count = Math.Min(frame.Height, Height);
            List<string> rows = new List<string>(count);
            List<int> widths = new List<int>(count);
            for (int y = 0; y < count; y++) {
                rows.Add(EncodeRow(frame, y, out int width));
                widths.Add(width);
            }
            _sb.Clear();
            // One synchronized update per frame, so a prompt redrawn on each key never flickers.
            _sb.Append(Rendering.SynchronizedUpdate.Begin);
            _sb.Append(Csi).Append("?25l");
            if (_full || !_drawn) {
                if (_drawn) {
                    MoveUp(_full ? _moveUpOnFullDraw : _cursorRow);
                } else if (_startOnNewLine) {
                    _sb.Append("\r\n");
                    _startOnNewLine = false;
                }
                _sb.Append('\r').Append(Csi).Append('J');
                for (int i = 0; i < rows.Count; i++) {
                    _sb.Append(rows[i]);
                    if (i < rows.Count - 1) {
                        _sb.Append("\r\n");
                    }
                }
                _cursorRow = Math.Max(0, rows.Count - 1);
                _full = false;
                _drawn = true;
            } else {
                int previous = _rows.Count;
                if (rows.Count > previous) {
                    MoveTo(Math.Max(0, previous - 1));
                    for (int k = previous; k < rows.Count; k++) {
                        _sb.Append("\r\n");
                    }
                    _cursorRow = rows.Count - 1;
                }
                for (int i = 0; i < rows.Count; i++) {
                    if (i >= previous || !string.Equals(rows[i], _rows[i], StringComparison.Ordinal)) {
                        MoveTo(i);
                        _sb.Append('\r').Append(rows[i]);
                    }
                }
                if (rows.Count < previous) {
                    MoveTo(rows.Count);
                    _sb.Append('\r').Append(Csi).Append('J');
                    MoveTo(Math.Max(0, rows.Count - 1));
                }
            }
            _rows.Clear();
            _rows.AddRange(rows);
            _rowWidths.Clear();
            _rowWidths.AddRange(widths);
            if (caret.HasValue && caret.Value.Y < rows.Count) {
                MoveTo(caret.Value.Y);
                _sb.Append('\r');
                if (caret.Value.X > 0) {
                    _sb.Append(Csi).Append(caret.Value.X.ToString(CultureInfo.InvariantCulture)).Append('C');
                }
                _cursorColumn = caret.Value.X;
                _sb.Append(Csi).Append("?25h");
            } else {
                _sb.Append('\r');
                _cursorColumn = 0;
            }
            _sb.Append(Rendering.SynchronizedUpdate.End);
            Emit();
        }

        public void Complete(IReadOnlyList<StyledLine>? summary) {
            if (_completed) {
                return;
            }
            _sb.Clear();
            int previousCursorRow = _cursorRow;
            if (_drawn) {
                MoveTo(0);
                _sb.Append('\r').Append(Csi).Append('J');
            }
            if (!_drawn) { _sb.Append("\r\n"); }
            if (summary != null) {
                foreach (StyledLine line in summary) {
                    AppendLine(line);
                    _sb.Append("\r\n");
                }
            }
            _sb.Append(Rendering.SynchronizedUpdate.End);
            _sb.Append(SgrEncoder.TerminalResetFor(_profile));
            _sb.Append(Csi).Append("?25h\r");
            try { _writer.Write(_sb.ToString()); }
            catch { _cursorRow = previousCursorRow; throw; }
            // Keep bookkeeping aligned with accepted bytes even if the subsequent flush fails.
            _rows.Clear();
            _drawn = false;
            _cursorRow = _cursorColumn = 0;
            _sb.Clear();
            _writer.Flush();
            _completed = true;
        }

        public void Dispose() {
            try { if (!_completed) { Complete(null); } }
            catch { try { Complete(null); } catch { } throw; }
            finally { if (_ownsWriter) { _writer.Dispose(); } }
        }

        private string EncodeRow(CellBuffer frame, int y, out int width) {
            StringBuilder row = new StringBuilder();
            ColorDepth depth = SgrEncoder.DepthFor(_profile);
            int end = Math.Min(CellEncoder.ContentEnd(frame, y, depth), Width);
            Style? current = null;
            CellEncoder.AppendRun(row, frame, y, 0, end, depth, ref current, true, Hyperlinks, _profile);
            if (depth != ColorDepth.None && end > 0) {
                SgrEncoder.AppendReset(row, _profile);
            }
            row.Append(Csi).Append('K');
            width = end;
            return row.ToString();
        }

        private void AppendLine(StyledLine line) {
            ColorDepth depth = SgrEncoder.DepthFor(_profile);
            foreach (TextSpan span in line) {
                SgrEncoder.Append(_sb, span.Style, depth, _profile);
                TextSanitizer.Append(_sb, span.Text);
            }
            if (depth != ColorDepth.None) {
                SgrEncoder.AppendReset(_sb, _profile);
            }
        }

        private void MoveTo(int row) {
            int delta = row - _cursorRow;
            if (delta < 0) {
                MoveUp(-delta);
            } else if (delta > 0) {
                _sb.Append(Csi).Append(delta.ToString(CultureInfo.InvariantCulture)).Append('B');
            }
            _cursorRow = row;
        }

        private void MoveUp(int rows) {
            if (rows > 0) {
                _sb.Append(Csi).Append(rows.ToString(CultureInfo.InvariantCulture)).Append('A');
            }
        }

        private void ReadSize(out int width, out int height) {
            if (_sizeSource != null) {
                int[]? size = _sizeSource();
                if (size != null && size.Length == 2 && size[0] > 0 && size[1] > 0) {
                    width = size[0];
                    height = size[1];
                    return;
                }
            } else if (TerminalSize.TryGet(out width, out height) && width > 0 && height > 0) {
                return;
            }
            width = _profile.Width;
            height = _profile.Height;
        }

        private void Emit() {
            _writer.Write(_sb.ToString());
            _writer.Flush();
            _sb.Clear();
        }
    }
}
