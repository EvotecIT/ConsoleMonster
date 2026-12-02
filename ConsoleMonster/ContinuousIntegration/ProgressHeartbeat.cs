using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using ConsoleMonster.Capabilities;
using PowerForge.Fluent;

namespace ConsoleMonster {
    /// <summary>
    /// A progress line for append-only output (CI logs, redirected output, <c>CONSOLEMONSTER_MODE=stream</c>), written every
    /// <see cref="Every"/> items or every <see cref="Interval"/>, whichever comes first, so a long quiet run still shows it is
    /// alive: <c>Tests: 120/450 (27%) · 3 failed · 01:12</c>. In Azure Pipelines it also moves the task's progress
    /// (<see cref="ContinuousIntegration.ReportProgress"/>); other providers have no progress command. Interactive output
    /// draws a live view instead and does not need one.
    /// </summary>
    [Fluent]
    public sealed class ProgressHeartbeat {
        private readonly Func<TimeSpan> _clock;
        private readonly Action<string>? _write;
        private TimeSpan _lastBeat;
        private int _lastDone;

        /// <summary>Creates a heartbeat.</summary>
        /// <param name="label">What is counted, at the start of the line (for example <c>Tests</c>).</param>
        /// <param name="write">Optional sink for complete lines; null writes to standard output through the CI provider's escaping.</param>
        /// <param name="clock">The elapsed-time clock; null uses a stopwatch started now.</param>
        public ProgressHeartbeat(string label, Action<string>? write = null, Func<TimeSpan>? clock = null) {
            Label = label ?? string.Empty;
            _write = write;
            if (clock == null) {
                Stopwatch watch = Stopwatch.StartNew();
                clock = () => watch.Elapsed;
            }
            _clock = clock;
        }

        /// <summary>What is counted, at the start of the line.</summary>
        public string Label { get; }

        /// <summary>Writes a line after this many more items (default 0: by time only).</summary>
        public int Every { get; set; }

        /// <summary>Writes a line when this much time passed since the last one (default 30 seconds; zero: by count only).</summary>
        public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>The glyph tier of the separators, or null (default) for the current terminal profile's tier.</summary>
        public GlyphTier? Glyphs { get; set; }

        /// <summary>Lines written so far.</summary>
        public int Beats { get; private set; }

        /// <summary>Reports progress and writes a line when one is due.</summary>
        /// <param name="done">Items finished.</param>
        /// <param name="total">The planned item count, or null while unknown.</param>
        /// <param name="detail">Facts to add after the count (for example <c>3 failed</c>), or null.</param>
        /// <returns>Whether a line was written.</returns>
        public bool Update(int done, int? total = null, string? detail = null) {
            TimeSpan now = _clock();
            if (!Due(done, now)) {
                return false;
            }
            Write(done, total, detail, now);
            return true;
        }

        /// <summary>Whether <see cref="Update"/> would write a line now, so a caller can skip building costly detail.</summary>
        /// <param name="done">Items finished.</param>
        /// <returns>Whether a line is due.</returns>
        public bool IsDue(int done) => Due(done, _clock());

        private bool Due(int done, TimeSpan now) =>
            (Every > 0 && done - _lastDone >= Every) || (Interval > TimeSpan.Zero && now - _lastBeat >= Interval);

        /// <summary>Writes a line now, whether one is due or not (for example when a phase ends).</summary>
        /// <param name="done">Items finished.</param>
        /// <param name="total">The planned item count, or null while unknown.</param>
        /// <param name="detail">Facts to add after the count, or null.</param>
        public void Beat(int done, int? total = null, string? detail = null) => Write(done, total, detail, _clock());

        /// <summary>The line for a count: <c>Label: done/total (percent) · detail · clock</c>.</summary>
        /// <param name="done">Items finished.</param>
        /// <param name="total">The planned item count, or null.</param>
        /// <param name="detail">Facts after the count, or null.</param>
        /// <param name="elapsed">The run time.</param>
        /// <returns>The plain-text line.</returns>
        public string Line(int done, int? total, string? detail, TimeSpan elapsed) {
            string separator = " " + Interactive.InteractiveGlyphs.For(Glyphs ?? Terminal.GetCurrentProfile().Glyphs).Separator + " ";
            StringBuilder sb = new StringBuilder();
            if (Label.Length > 0) {
                sb.Append(Label).Append(": ");
            }
            sb.Append(done.ToString(CultureInfo.InvariantCulture));
            if (total.HasValue && total.Value > 0) {
                sb.Append('/').Append(total.Value.ToString(CultureInfo.InvariantCulture))
                    .Append(" (").Append(Percent(done, total.Value).ToString(CultureInfo.InvariantCulture)).Append("%)");
            }
            if (!string.IsNullOrEmpty(detail)) {
                sb.Append(separator).Append(detail);
            }
            return sb.Append(separator).Append(Widgets.NumberFormat.Clock(elapsed)).ToString();
        }

        private void Write(int done, int? total, string? detail, TimeSpan now) {
            _lastBeat = now;
            _lastDone = done;
            Beats++;
            ContinuousIntegration.WriteLog(Line(done, total, detail, now), _write);
            if (total.HasValue && total.Value > 0) {
                ContinuousIntegration.ReportProgress(Percent(done, total.Value), Label, _write);
            }
        }

        private static int Percent(int done, int total) => (int)Math.Max(0, Math.Min(100, Math.Floor(done * 100.0 / total)));
    }
}
