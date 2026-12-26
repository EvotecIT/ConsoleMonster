using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Interop;
using ConsoleMonster.Output;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Rendering {
    /// <summary>
    /// The interactive VT output. Print-once blocks are appended to scrollback; live frames are drawn on the alternate
    /// screen, diffed against the previous frame and written in one synchronized update (DEC mode 2026), so the screen never
    /// shows a half-drawn frame. The bottom-right cell is inserted rather than printed there, so no terminal scrolls the screen.
    /// </summary>
    internal sealed class VtOutput : ITerminalOutput {
        private const string Esc = "\u001b[";
        private readonly ITerminalWriter _writer;
        private readonly bool _ownsWriter;
        private readonly StringBuilder _sb = new StringBuilder(16384);
        private CellBuffer? _previous;
        private bool _invalidated = true;
        private bool _live;
        private WindowsOutputModeScope? _outputMode;

        /// <summary>Creates a VT output.</summary>
        /// <param name="writer">The sink.</param>
        /// <param name="profile">The profile (colour depth, size).</param>
        /// <param name="ownsWriter">Whether disposing this output disposes the writer.</param>
        public VtOutput(ITerminalWriter writer, TerminalProfile profile, bool ownsWriter = true) {
            _writer = writer ?? throw new ArgumentNullException(nameof(writer));
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            _ownsWriter = ownsWriter;
        }

        /// <inheritdoc />
        public TerminalProfile Profile { get; }

        /// <inheritdoc />
        public bool SupportsLiveFrames => true;

        // OSC 8 is emitted only where it is known to work; other terminals would print the sequence or ignore it unevenly.
        private bool Hyperlinks => Profile.SupportsHyperlinks;

        private ColorDepth Depth => SgrEncoder.DepthFor(Profile);

        /// <summary>Number of bytes (UTF-16 code units) written by the last frame; useful for benchmarks.</summary>
        public int LastFrameLength { get; private set; }

        /// <inheritdoc />
        public void WriteBlock(CellBuffer buffer) {
            if (buffer == null) {
                throw new ArgumentNullException(nameof(buffer));
            }
            _sb.Clear();
            for (int y = 0; y < buffer.Height; y++) {
                AppendLine(buffer, y);
            }
            Emit();
        }

        /// <inheritdoc />
        public void WriteLine(StyledLine line) => WriteStyled(line, true);

        /// <inheritdoc />
        public void WriteInline(StyledLine line) => WriteStyled(line, false);

        /// <summary>
        /// Redraws one line in place (an updating status line): carriage return, the line, clear to the end of the line.
        /// With <paramref name="final"/> the line ends and later output starts below it.
        /// </summary>
        /// <param name="line">The line; keep it narrower than the window so it never wraps.</param>
        /// <param name="final">Whether this is the last version of the line.</param>
        public void WriteInPlace(StyledLine line, bool final) {
            if (line == null) {
                throw new ArgumentNullException(nameof(line));
            }
            _sb.Clear();
            _sb.Append('\r');
            ColorDepth depth = Depth;
            CellEncoder.AppendStyled(_sb, line, depth, Hyperlinks, Profile);
            if (depth != ColorDepth.None) {
                SgrEncoder.AppendReset(_sb, Profile);
            }
            _sb.Append((char)27).Append("[K");
            if (final) {
                _sb.Append("\r\n");
            }
            Emit();
        }

        private void WriteStyled(StyledLine line, bool newLine) {
            if (line == null) {
                throw new ArgumentNullException(nameof(line));
            }
            _sb.Clear();
            ColorDepth depth = Depth;
            CellEncoder.AppendStyled(_sb, line, depth, Hyperlinks, Profile);
            if (depth != ColorDepth.None) {
                SgrEncoder.AppendReset(_sb, Profile);
            }
            if (newLine) {
                _sb.Append("\r\n");
            }
            Emit();
        }

        /// <inheritdoc />
        public void BeginLive() {
            if (_live) {
                return;
            }
            _live = true;
            _invalidated = true;
            _outputMode = WindowsOutputModeScope.Activate(_writer);
            try {
                _writer.Write(Esc + "?1049h" + Esc + "?25l" + SgrEncoder.ResetFor(Profile) + Esc + "2J" + Esc + "H");
                _writer.Flush();
                Input.EnhancedKeyboard.ScreenChanged(_writer, true);
            } catch {
                // A writer can fail after a partial screen switch. Attempt screen cleanup without hiding its failure.
                try { EndLive(); } catch (Exception) { }
                throw;
            }
        }

        /// <inheritdoc />
        public void RenderFrame(CellBuffer frame) {
            if (frame == null) {
                throw new ArgumentNullException(nameof(frame));
            }
            _sb.Clear();
            _sb.Append(SynchronizedUpdate.Begin);
            bool full = _invalidated || _previous == null || _previous.Width != frame.Width || _previous.Height != frame.Height;
            Style? current = null;
            ColorDepth depth = Depth;
            if (full) {
                SgrEncoder.AppendReset(_sb, Profile);
                _sb.Append(Esc).Append("2J");
                for (int y = 0; y < frame.Height; y++) {
                    MoveTo(0, y);
                    current = null;
                    AppendFrameRun(frame, y, 0, frame.Width, depth, ref current);
                }
            } else {
                List<DiffRun> runs = FrameDiff.Compute(_previous!, frame);
                foreach (DiffRun run in runs) {
                    MoveTo(run.Start, run.Row);
                    AppendFrameRun(frame, run.Row, run.Start, Math.Min(run.Start + run.Length, frame.Width), depth, ref current);
                }
            }
            if (depth != ColorDepth.None) {
                SgrEncoder.AppendReset(_sb, Profile);
            }
            _sb.Append(SynchronizedUpdate.End);
            if (_previous == null) {
                _previous = new CellBuffer(frame.Width, frame.Height);
            }
            _previous.CopyFrom(frame);
            _invalidated = false;
            LastFrameLength = _sb.Length;
            Emit();
        }

        /// <summary>Runs the process-wide terminal width probe through this output's console writer.</summary>
        /// <param name="timeout">The time budget.</param>
        /// <param name="profile">The measured profile.</param>
        /// <param name="decision">The probe result or skip reason.</param>
        /// <returns>True when the terminal was measured.</returns>
        internal bool TryProbeWidths(TimeSpan timeout, out TerminalWidthProfile profile, out string decision) {
            return TerminalWidthProbe.TryProbe(_writer, timeout, out profile, out decision);
        }

        /// <inheritdoc />
        public void Invalidate() {
            _invalidated = true;
        }

        /// <inheritdoc />
        public void EndLive() {
            if (!_live) {
                return;
            }
            // A previous failed cleanup already restored native mode; reacquire it for this attempt.
            _outputMode ??= WindowsOutputModeScope.Activate(_writer);
            _previous = null;
            try {
                string reset = SgrEncoder.TerminalResetFor(Profile);
                Input.EnhancedKeyboard.LeavingAlternateScreen(_writer);
                // DEC 1049 restores the main screen's cursor and attributes. Reset after that switch,
                // then finish any caller's partial line before the shell redraws its prompt.
                _writer.Write(SynchronizedUpdate.End + Esc + "?1049l" + reset + Esc + "?25h\r\n");
                _writer.Flush();
                Input.EnhancedKeyboard.ScreenChanged(_writer, false);
                _live = false;
            } finally {
                _outputMode?.Dispose();
                _outputMode = null;
            }
        }

        /// <inheritdoc />
        public void Dispose() {
            try { EndLive(); }
            catch {
                // A transient writer failure must not disable the disposal recovery attempt.
                try { EndLive(); } catch { }
                throw;
            }
            finally {
                if (_ownsWriter) { _writer.Dispose(); }
            }
        }

        private void AppendFrameRun(CellBuffer frame, int y, int start, int end, ColorDepth depth, ref Style? current) {
            int edge = frame.Width - 1;
            // The cell before the corner decides how the corner is drawn, so a change to either one draws both.
            if (y != frame.Height - 1 || end < edge) {
                CellEncoder.AppendRun(_sb, frame, y, start, end, depth, ref current, true, Hyperlinks, Profile);
                return;
            }
            CellEncoder.AppendRun(_sb, frame, y, start, edge, depth, ref current, true, Hyperlinks, Profile);
            if (edge == 0) {
                return;
            }
            if (!GlyphTrust.IsTrusted(frame[edge, y].Glyph) || !GlyphTrust.IsTrusted(frame[edge - 1, y].Glyph)) {
                // A glyph drawn wider than measured would reach the corner on its way there. Erasing the cell never scrolls.
                MoveTo(edge, y);
                if (depth != ColorDepth.None) {
                    current = frame[edge, y].Style;
                    SgrEncoder.Append(_sb, current.Value, depth, Profile);
                }
                _sb.Append(Esc).Append('K');
                return;
            }
            // A glyph printed in the bottom-right cell can scroll the screen by a line, depending on the terminal and its
            // modes. Print it one column earlier, push it to the edge by inserting a cell, then draw the cell before it again.
            MoveTo(edge - 1, y);
            CellEncoder.AppendRun(_sb, frame, y, edge, frame.Width, depth, ref current, true, Hyperlinks, Profile);
            MoveTo(edge - 1, y);
            _sb.Append(Esc).Append('@');
            MoveTo(edge - 1, y);
            CellEncoder.AppendRun(_sb, frame, y, edge - 1, edge, depth, ref current, true, Hyperlinks, Profile);
        }

        private void AppendLine(CellBuffer buffer, int y) {
            ColorDepth depth = Depth;
            int end = CellEncoder.ContentEnd(buffer, y, depth);
            Style? current = null;
            CellEncoder.AppendRun(_sb, buffer, y, 0, end, depth, ref current, true, Hyperlinks, Profile);
            if (depth != ColorDepth.None && end > 0) {
                SgrEncoder.AppendReset(_sb, Profile);
            }
            _sb.Append("\r\n");
        }

        private void MoveTo(int x, int y) {
            _sb.Append(Esc).Append((y + 1).ToString(CultureInfo.InvariantCulture)).Append(';').Append((x + 1).ToString(CultureInfo.InvariantCulture)).Append('H');
        }

        /// <summary>How many blocks and lines the writer took, also when flushing one failed afterwards.</summary>
        internal long Accepted { get; private set; }

        private void Emit() {
            // Final scrollback is emitted after EndLive; cached capability support is not an active native mode.
            using (WindowsOutputModeScope? mode = WindowsOutputModeScope.Activate(_writer)) {
                _writer.Write(_sb.ToString());
                Accepted++;
                _writer.Flush();
                _sb.Clear();
            }
        }
    }
}
