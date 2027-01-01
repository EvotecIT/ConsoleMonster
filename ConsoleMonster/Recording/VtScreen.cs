using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Export;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Sessions {
    /// <summary>
    /// A small VT/ANSI terminal model: it reads the byte stream a program wrote to a pseudo console and keeps the screen as
    /// ConsoleMonster cells, so captured output goes through the same HTML converter as frames rendered in-process.
    /// It covers what console programs and ConPTY emit: SGR colours (16, 256, 24-bit) and decorations, cursor movement,
    /// erase, insert and delete, repeat, scroll regions, the alternate screen, autowrap, the line-drawing character set and
    /// OSC 8 hyperlinks. Widths come from
    /// ConsoleMonster's own display-width tables, so wide glyphs take two cells exactly as the library laid them out.
    /// </summary>
    internal sealed partial class VtScreen {
        private readonly Decoder _decoder = new UTF8Encoding(false).GetDecoder();
        private readonly char[] _chars = new char[8192];
        private CellBuffer _main;
        private CellBuffer _alternate;
        private bool _onAlternate;
        private readonly List<Cell[]> _scrollback = new List<Cell[]>();
        private readonly bool _keepScrollback;
        // Per row of the main screen: whether the text goes on in the next row because it reached the edge.
        private RowEnd[] _rowEnds;
        private int _x;
        private int _y;
        private int _savedX;
        private int _savedY;
        private bool _savedWrap;
        private bool _savedOrigin;
        private Style _savedStyle;
        private int _mainX;
        private int _mainY;
        private bool _mainWrap;
        private bool _mainOrigin;
        private Style _mainStyle;
        private bool _origin;
        private bool _pendingWrap;
        private bool _autowrap = true;
        private int _top;
        private int _bottom;
        private Style _style = Style.Plain;
        private string? _link;
        private bool _linkIsPart;
        private char _pendingHigh;

        // Parser state.
        private int _state;
        private readonly StringBuilder _params = new StringBuilder();
        private readonly StringBuilder _osc = new StringBuilder();
        private char _intermediate;
        private char _designated;
        private CharacterSets _sets;
        private CharacterSets _savedSets;
        private CharacterSets _mainSets;
        private string? _lastPrinted;

        public VtScreen(int width, int height, bool keepScrollback = true) {
            _keepScrollback = keepScrollback;
            Width = width;
            Height = height;
            _main = new CellBuffer(width, height);
            _alternate = new CellBuffer(width, height);
            _rowEnds = new RowEnd[height];
            _top = 0;
            _bottom = height - 1;
        }

        public int Width { get; private set; }

        public int Height { get; private set; }

        /// <summary>Resizes both screens while preserving their overlapping cells and the parser state.</summary>
        public void Resize(int width, int height) {
            CellBuffer main = new CellBuffer(width, height), alternate = new CellBuffer(width, height);
            for (int y = 0; y < Math.Min(height, Height); y++) {
                for (int x = 0; x < Math.Min(width, Width); x++) {
                    if (x + _main[x, y].Width <= width) { Put(main, x, y, _main[x, y]); }
                    if (x + _alternate[x, y].Width <= width) { Put(alternate, x, y, _alternate[x, y]); }
                }
            }
            RowEnd[] ends = new RowEnd[height];
            if (width == Width) { Array.Copy(_rowEnds, ends, Math.Min(height, Height)); }
            _main = main; _alternate = alternate; _rowEnds = ends; Width = width; Height = height;
            _x = Math.Min(_x, width - 1); _y = Math.Min(_y, height - 1);
            _savedX = Math.Min(_savedX, width - 1); _savedY = Math.Min(_savedY, height - 1);
            _mainX = Math.Min(_mainX, width - 1); _mainY = Math.Min(_mainY, height - 1);
            _savedWrap = _mainWrap = false;
            _top = 0; _bottom = height - 1; _pendingWrap = false;
        }

        /// <summary>Whether the program is drawing on the alternate screen (a live dashboard).</summary>
        public bool OnAlternate => _onAlternate;

        /// <summary>Whether the application has left the cursor visible.</summary>
        internal bool CursorVisible { get; private set; } = true;
        internal bool ButtonMotionMouse { get; private set; }
        internal bool SgrMouse { get; private set; }

        /// <summary>Whether a synchronized update is still being painted.</summary>
        public bool SynchronizedOutput { get; private set; }

        /// <summary>Whether a recording ended before an escape sequence or Unicode scalar was complete.</summary>
        internal bool HasIncompleteSequence => _state != 0 || _pendingHigh != '\0';

        // Shared with the opt-in stream normalizer; SGR parsing has one owner.
        internal Style ActiveStyle => Linked(_style);

        private Style Linked(Style style) => _link == null ? style : _linkIsPart ? style.WithDetectedLink(_link) : style.WithLink(_link);

        /// <summary>Notifies replay when a complete synchronized repaint becomes visible.</summary>
        internal Action? SynchronizedFrameCompleted { get; set; }
        /// <summary>Notifies replay before a synchronized repaint changes the screen.</summary>
        internal Action? SynchronizedFrameStarted { get; set; }
        /// <summary>Optional headless terminal reply sink. Parsing recordings without a sink never sends input.</summary>
        internal Action<string>? TerminalResponse { get; set; }

        private CellBuffer Current => _onAlternate ? _alternate : _main;

        public void Feed(byte[] data, int count) {
            int offset = 0;
            while (offset < count) {
                int take = Math.Min(count - offset, 4096);
                int chars = _decoder.GetChars(data, offset, take, _chars, 0, false);
                for (int i = 0; i < chars; i++) {
                    Process(_chars[i]);
                }
                offset += take;
            }
        }

        public void Feed(string text) {
            foreach (char c in text) {
                Process(c);
            }
        }

        /// <summary>Consumes one captured code unit without allocating a string for the recording writer.</summary>
        internal void Feed(char value) => Process(value);

        /// <summary>A copy of the visible screen.</summary>
        public CellBuffer Snapshot() {
            CellBuffer copy = new CellBuffer(Width, Height);
            copy.CopyFrom(Current);
            return copy;
        }

        /// <summary>The main screen with everything that scrolled off its top above it (print-once output).</summary>
        public CellBuffer Transcript() {
            int rows = _scrollback.Count + Height;
            int width = Width;
            foreach (Cell[] row in _scrollback) { width = Math.Max(width, row.Length); }
            CellBuffer all = new CellBuffer(width, rows);
            for (int y = 0; y < _scrollback.Count; y++) {
                Cell[] row = _scrollback[y];
                for (int x = 0; x < row.Length; x++) {
                    Put(all, x, y, row[x]);
                }
            }
            for (int y = 0; y < Height; y++) {
                for (int x = 0; x < Width; x++) {
                    Put(all, x, _scrollback.Count + y, _main[x, y]);
                }
            }
            return all;
        }

        /// <summary>The transcript, followed by the alternate screen while a program still draws on it.</summary>
        internal CellBuffer TranscriptWithOpenScreen() {
            CellBuffer printed = Transcript();
            if (!_onAlternate) { return printed; }
            int above = ConsoleExporter.MeasureContentRows(printed);
            if (above == 1 && HtmlFrameWriter.ContentEnd(printed, 0) == 0) { above = 0; }
            CellBuffer all = new CellBuffer(printed.Width, above + Height);
            if (above > 0) { all.Blit(printed, 0, 0, printed.Width, above, 0, 0); }
            all.Blit(_alternate, 0, 0, Width, Height, 0, above);
            return all;
        }

        private static void Put(CellBuffer buffer, int x, int y, Cell cell) {
            if (cell.IsContinuation) {
                return;
            }
            buffer.Set(x, y, string.IsNullOrEmpty(cell.Glyph) ? " " : cell.Glyph, cell.Style, Math.Max(1, (int)cell.Width));
        }

        private void Process(char c) {
            switch (_state) {
                case 0:
                    Ground(c);
                    return;
                case 1: // ESC
                    Escape(c);
                    return;
                case 2: // CSI
                    if (c >= 0x30 && c <= 0x3F) {
                        if (_params.Length < 1024) { _params.Append(c); }
                    } else if (c >= 0x20 && c <= 0x2F) {
                        _intermediate = c;
                    } else if (c >= 0x40 && c <= 0x7E) {
                        _state = 0;
                        Csi(c);
                    } else if (c == '\u001b') {
                        _state = 1;
                    }
                    return;
                case 3: // OSC
                    if (c == '\u0007') {
                        _state = 0;
                        Osc(_osc.ToString());
                    } else if (c == '\u001b') {
                        _state = 4;
                    } else {
                        if (_osc.Length < 8192) { _osc.Append(c); }
                    }
                    return;
                case 4: // ESC inside OSC: expect '\' (ST)
                    _state = 0;
                    Osc(_osc.ToString());
                    if (c != '\\') {
                        // The escape ended the unfinished OSC and starts the next sequence.
                        _state = 1;
                        Process(c);
                    }
                    return;
                case 5: // charset designation: one more character
                    _state = 0;
                    _sets.Designate(_designated, c);
                    return;
                case 6: // DCS / SOS / PM / APC: skip to ST
                    if (c == '\u001b') {
                        _state = 7;
                    }
                    return;
                case 7:
                    _state = c == '\\' ? 0 : 6;
                    return;
            }
        }

        private static readonly string[] Plain = CreatePlain();
        private static string[] CreatePlain() {
            string[] glyphs = new string[0x7F];
            for (int i = 0; i < glyphs.Length; i++) { glyphs[i] = ((char)i).ToString(); }
            return glyphs;
        }

        private void Ground(char c) {
            if (_pendingHigh != '\0') {
                char high = _pendingHigh;
                _pendingHigh = '\0';
                if (char.IsLowSurrogate(c)) {
                    Print(new string(new[] { high, c }));
                    return;
                }
            }
            switch (c) {
                case '\u001b':
                    _state = 1;
                    return;
                case '\r':
                    _x = 0;
                    _pendingWrap = false;
                    return;
                case '\n':
                case '\u000b':
                case '\u000c':
                    LineFeed();
                    return;
                case '\b':
                    if (_x > 0) {
                        _x--;
                    }
                    _pendingWrap = false;
                    return;
                case '\t':
                    _x = Math.Min(Width - 1, ((_x / 8) + 1) * 8);
                    return;
                case '\u000e':
                case '\u000f':
                    _sets.Shifted = c == '\u000e';
                    return;
                case '\u0007':
                case '\0':
                    return;
            }
            if (c < 0x20 || c == 0x7F) {
                return;
            }
            if (char.IsHighSurrogate(c)) {
                _pendingHigh = c;
                return;
            }
            if (_sets.DrawsLines && c >= LineDrawingStart && c < 0x7F) {
                PrintLine(c - LineDrawingStart);
                return;
            }
            Print(c < 0x7F ? Plain[c] : c.ToString());
        }

        private void Escape(char c) {
            _state = 0;
            switch (c) {
                case '[':
                    _params.Clear();
                    _intermediate = '\0';
                    _state = 2;
                    return;
                case ']':
                    _osc.Clear();
                    _state = 3;
                    return;
                case 'P':
                case 'X':
                case '^':
                case '_':
                    _state = 6;
                    return;
                case '(':
                case ')':
                case '*':
                case '+':
                    _designated = c;
                    _state = 5;
                    return;
                case '7':
                    SaveCursor();
                    return;
                case '8':
                    RestoreCursor();
                    return;
                case 'M':
                    if (_y == _top) {
                        ScrollDown(1);
                    } else if (_y > 0) {
                        _y--;
                    }
                    return;
                case 'D':
                    LineFeed();
                    return;
                case 'E':
                    _x = 0;
                    LineFeed();
                    return;
                case 'c':
                    Reset();
                    return;
            }
        }

        private void Reset() {
            _main = new CellBuffer(Width, Height);
            _alternate = new CellBuffer(Width, Height);
            _rowEnds = new RowEnd[Height];
            _onAlternate = false;
            ScreenCleared?.Invoke();
            SynchronizedOutput = false;
            CursorVisible = true;
            ButtonMotionMouse = SgrMouse = false;
            _link = null;
            _linkIsPart = false;
            _x = _y = _savedX = _savedY = _mainX = _mainY = 0;
            _origin = false;
            _pendingWrap = false;
            _savedWrap = _mainWrap = false;
            _savedOrigin = _mainOrigin = false;
            _autowrap = true;
            _style = Style.Plain;
            _savedStyle = _mainStyle = Style.Plain;
            _sets = _savedSets = _mainSets = default;
            _lastPrinted = null;
            _top = 0;
            _bottom = Height - 1;
        }

        private int[] Params(out bool privateMode) {
            string text = _params.ToString();
            privateMode = text.StartsWith("?", StringComparison.Ordinal);
            if (privateMode || text.StartsWith(">", StringComparison.Ordinal) || text.StartsWith("=", StringComparison.Ordinal)) {
                text = text.Substring(1);
            }
            if (text.Length == 0) {
                return Array.Empty<int>();
            }
            string[] parts = text.Split(';');
            int[] values = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++) {
                string part = parts[i];
                int colon = part.IndexOf(':');
                if (colon >= 0) {
                    part = part.Substring(0, colon);
                }
                values[i] = int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
            }
            return values;
        }

        private static int Arg(int[] p, int index, int fallback) => index < p.Length && p[index] > 0 ? p[index] : fallback;

        private void Csi(char final) {
            int[] p = Params(out bool priv);
            if (_intermediate != '\0') {
                return; // cursor style (SP q) and similar
            }
            CellBuffer screen = Current;
            switch (final) {
                case 'n':
                    if (_params.ToString() == "6") {
                        TerminalResponse?.Invoke("\u001b[" + (_y - (_origin ? _top : 0) + 1).ToString(CultureInfo.InvariantCulture) + ";" + (_x + 1).ToString(CultureInfo.InvariantCulture) + "R");
                    }
                    return;
                case 'm':
                    if (!priv) {
                        Sgr(p);
                    }
                    return;
                case 'H':
                case 'f':
                    PositionRow(Arg(p, 0, 1));
                    _x = Clamp(Arg(p, 1, 1) - 1, 0, Width - 1);
                    _pendingWrap = false;
                    return;
                case 'A':
                    _y = Math.Max(_y < _top ? 0 : _top, _y - Arg(p, 0, 1));
                    _pendingWrap = false;
                    return;
                case 'B':
                    _y = Math.Min(_y > _bottom ? Height - 1 : _bottom, _y + Math.Min(Height, Arg(p, 0, 1)));
                    _pendingWrap = false;
                    return;
                case 'C':
                    _x = Math.Min(Width - 1, _x + Math.Min(Width, Arg(p, 0, 1)));
                    _pendingWrap = false;
                    return;
                case 'D':
                    _x = Math.Max(0, _x - Arg(p, 0, 1));
                    _pendingWrap = false;
                    return;
                case 'E':
                    _y = Math.Min(_origin ? _bottom : Height - 1, _y + Math.Min(Height, Arg(p, 0, 1)));
                    _x = 0;
                    _pendingWrap = false;
                    return;
                case 'F':
                    _y = Math.Max(_origin ? _top : 0, _y - Arg(p, 0, 1));
                    _x = 0;
                    _pendingWrap = false;
                    return;
                case 'G':
                case '`':
                    _x = Clamp(Arg(p, 0, 1) - 1, 0, Width - 1);
                    _pendingWrap = false;
                    return;
                case 'd':
                    PositionRow(Arg(p, 0, 1));
                    _pendingWrap = false;
                    return;
                case 'K': {
                    int mode = p.Length > 0 ? p[0] : 0;
                    if (mode == 0) {
                        ClearRow(screen, _y, _x, Width);
                    } else if (mode == 1) {
                        ClearRow(screen, _y, 0, _x + 1);
                    } else {
                        ClearRow(screen, _y, 0, Width);
                    }
                    return;
                }
                case 'J': {
                    int mode = p.Length > 0 ? p[0] : 0;
                    bool whole = mode >= 2 || (mode == 0 && _x == 0 && _y == 0);
                    if (mode == 0) {
                        ClearRow(screen, _y, _x, Width);
                        for (int y = _y + 1; y < Height; y++) {
                            ClearRow(screen, y, 0, Width);
                        }
                    } else if (mode == 1) {
                        for (int y = 0; y < _y; y++) {
                            ClearRow(screen, y, 0, Width);
                        }
                        ClearRow(screen, _y, 0, _x + 1);
                    } else {
                        for (int y = 0; y < Height; y++) {
                            ClearRow(screen, y, 0, Width);
                        }
                        if (mode == 3) {
                            _scrollback.Clear();
                        }
                    }
                    if (whole && !_onAlternate) { ScreenCleared?.Invoke(); }
                    return;
                }
                case 'X': {
                    int n = Math.Min(Width, Arg(p, 0, 1));
                    ClearRow(screen, _y, _x, _x + n);
                    return;
                }
                case '@': {
                    ShiftCells(Math.Min(Width - _x, Arg(p, 0, 1)));
                    return;
                }
                case 'P': {
                    ShiftCells(-Math.Min(Width - _x, Arg(p, 0, 1)));
                    return;
                }
                case 'L': {
                    if (_y < _top || _y > _bottom) {
                        return;
                    }
                    int saveTop = _top;
                    _top = _y;
                    ScrollDown(Arg(p, 0, 1));
                    _top = saveTop;
                    return;
                }
                case 'M': {
                    if (_y < _top || _y > _bottom) {
                        return;
                    }
                    int saveTop = _top;
                    _top = _y;
                    ScrollUp(Arg(p, 0, 1), false);
                    _top = saveTop;
                    return;
                }
                case 'b':
                    Repeat(Arg(p, 0, 1));
                    return;
                case 'S':
                    ScrollUp(Arg(p, 0, 1));
                    return;
                case 'T':
                    ScrollDown(Arg(p, 0, 1));
                    return;
                case 'r':
                    _top = Clamp(Arg(p, 0, 1) - 1, 0, Height - 1);
                    _bottom = Clamp(Arg(p, 1, Height) - 1, 0, Height - 1);
                    if (_bottom <= _top) {
                        _top = 0;
                        _bottom = Height - 1;
                    }
                    _x = 0;
                    _y = _origin ? _top : 0;
                    _pendingWrap = false;
                    return;
                case 's':
                    SaveCursor();
                    return;
                case 'u':
                    // With a prefix it switches the keyboard protocol (CSI > 5 u, CSI < u).
                    if (_params.Length == 0) { RestoreCursor(); }
                    return;
                case 'h':
                case 'l':
                    if (priv) {
                        Mode(p, final == 'h');
                    }
                    return;
            }
        }

        private void SaveCursor() {
            _savedX = _x; _savedY = _y; _savedWrap = _pendingWrap;
            _savedOrigin = _origin; _savedStyle = _style; _savedSets = _sets;
        }

        private void RestoreCursor() {
            _x = _savedX; _y = _savedY; _pendingWrap = _savedWrap;
            _origin = _savedOrigin; _style = _savedStyle; _sets = _savedSets;
        }

        private void PositionRow(int row) {
            _y = (_origin ? _top : 0) + Clamp(row - 1, 0, _origin ? _bottom - _top : Height - 1);
        }

        private void Mode(int[] p, bool set) {
            foreach (int mode in p) {
                switch (mode) {
                    case 25: CursorVisible = set; break;
                    case 1002: ButtonMotionMouse = set; break;
                    case 1006: SgrMouse = set; break;
                    case 6:
                        _origin = set;
                        _x = 0;
                        _y = set ? _top : 0;
                        _pendingWrap = false;
                        break;
                    case 2026:
                        bool completed = SynchronizedOutput && !set;
                        if (set && !SynchronizedOutput) { SynchronizedFrameStarted?.Invoke(); }
                        SynchronizedOutput = set;
                        if (completed) { SynchronizedFrameCompleted?.Invoke(); }
                        break;
                    case 7:
                        _autowrap = set;
                        break;
                    case 1048:
                        if (set) { SaveCursor(); } else { RestoreCursor(); }
                        break;
                    case 47:
                    case 1047:
                    case 1049:
                        if (set && !_onAlternate) {
                            if (mode == 1049) {
                                _mainX = _x;
                                _mainY = _y;
                                _mainWrap = _pendingWrap;
                                _mainOrigin = _origin;
                                _mainStyle = _style;
                                _mainSets = _sets;
                                _pendingWrap = false;
                            }
                            _onAlternate = true;
                            _alternate = new CellBuffer(Width, Height);
                        } else if (!set && _onAlternate) {
                            _onAlternate = false;
                            if (mode == 1049) {
                                _x = _mainX;
                                _y = _mainY;
                                _pendingWrap = _mainWrap;
                                _origin = _mainOrigin;
                                _style = _mainStyle;
                                _sets = _mainSets;
                            }
                        }
                        break;
                }
            }
        }

        private void Osc(string text) {
            // OSC 8 ; params ; URI
            if (text.StartsWith("8;", StringComparison.Ordinal)) {
                int second = text.IndexOf(';', 2);
                string uri = second >= 0 ? text.Substring(second + 1) : string.Empty;
                _link = uri.Length == 0 ? null : uri;
                _linkIsPart = second > 2 && Array.IndexOf(text.Substring(2, second - 2).Split(':'), HyperlinkTarget.PartParameter) >= 0;
            }
        }

        private void Sgr(int[] p) => _style = SgrDecoder.Apply(_style, p);

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
