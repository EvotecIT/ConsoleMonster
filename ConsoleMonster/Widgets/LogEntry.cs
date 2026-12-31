using System;
using System.Globalization;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    /// <summary>One line in a <see cref="LogRegion"/>.</summary>
    public sealed class LogEntry {
        /// <summary>Creates an entry.</summary>
        /// <param name="time">Session time of the entry.</param>
        /// <param name="level">Level: out, err, info, warn, verbose, debug, host, pass, fail.</param>
        /// <param name="text">The text (single line).</param>
        public LogEntry(TimeSpan time, string level, string text) {
            Time = time;
            Level = level;
            Text = text;
        }

        /// <summary>Creates a literal entry with session time and an optional source timestamp.</summary>
        /// <param name="time">Session time of the entry.</param>
        /// <param name="timestamp">The source timestamp, or null when unknown.</param>
        /// <param name="level">The canonical log level.</param>
        /// <param name="text">The original literal text.</param>
        public LogEntry(TimeSpan time, string level, string text, DateTimeOffset? timestamp) : this(time, level, text) {
            Timestamp = timestamp;
        }

        /// <summary>Creates a literal entry from a named source, shown in the tag column and matched by <see cref="LogFilter.Tag"/>.</summary>
        /// <param name="time">Session time of the entry.</param>
        /// <param name="level">The canonical log level.</param>
        /// <param name="text">The original literal text.</param>
        /// <param name="timestamp">The source timestamp, or null when unknown.</param>
        /// <param name="tag">The source (a job, component or item name), or null.</param>
        public LogEntry(TimeSpan time, string level, string text, DateTimeOffset? timestamp, string? tag) : this(time, level, text, timestamp) {
            Tag = string.IsNullOrWhiteSpace(tag) ? null : tag!.Trim();
        }

        /// <summary>The source timestamp, or null when none was supplied.</summary>
        public DateTimeOffset? Timestamp { get; }

        // The timestamp text of the last format asked for, so redrawing a long history formats each entry once.
        private string? _timestampFormat;
        private string _timestampText = string.Empty;
        private int _timestampWidth;
        private TerminalWidthProfile? _timestampProfile;

        internal string TimestampText(string format, out int width) {
            if (!string.Equals(_timestampFormat, format, StringComparison.Ordinal)) {
                _timestampText = Timestamp?.ToString(format, CultureInfo.InvariantCulture) ?? string.Empty;
                _timestampFormat = format;
                _timestampProfile = null;
            }
            // A running session can learn how wide its terminal draws a character.
            TerminalWidthProfile profile = DisplayWidth.Profile;
            if (!Equals(_timestampProfile, profile)) {
                _timestampWidth = DisplayWidth.Measure(_timestampText, profile);
                _timestampProfile = profile;
            }
            width = _timestampWidth;
            return _timestampText;
        }

        /// <summary>The source the entry came from (a job, component or item name), or null.</summary>
        public string? Tag { get; }

        /// <summary>Session time of the entry.</summary>
        public TimeSpan Time { get; }

        /// <summary>The level.</summary>
        public string Level { get; }

        /// <summary>The logical line's plain text, without markup.</summary>
        public string Text { get; }

        /// <summary>The rich source, or null for literal <see cref="Text"/>. Select <see cref="LineIndex"/> after rendering the source.</summary>
        public RichText? RichText { get; private set; }

        /// <summary>Zero-based line in <see cref="RichText"/> represented by this entry; zero for single-line or literal entries.</summary>
        public int LineIndex { get; private set; }

        internal bool IsLineSlice { get; }

        // Snapshot mutable slice metadata while the viewport holds its read lock.
        internal LogEntry(LogEntry source) {
            Time = source.Time;
            Timestamp = source.Timestamp;
            Level = source.Level;
            Text = source.Text;
            Tag = source.Tag;
            RichText = source.RichText;
            LineIndex = source.LineIndex;
            IsLineSlice = source.IsLineSlice;
        }

        // A region drops the lines it no longer keeps from a shared rich source; its surviving slices move to the new source.
        internal void Rebase(RichText source, int lineIndex) {
            RichText = source;
            LineIndex = lineIndex;
        }

        internal LogEntry(TimeSpan time, string level, RichText source, string text, int lineIndex, string? tag) {
            Time = time;
            Level = level;
            RichText = source;
            Text = text;
            LineIndex = lineIndex;
            IsLineSlice = true;
            Tag = tag;
        }

        /// <summary>Creates a multicolour entry.</summary>
        /// <param name="time">Session time of the entry.</param>
        /// <param name="level">The level.</param>
        /// <param name="text">The rich line.</param>
        public LogEntry(TimeSpan time, string level, RichText text) {
            Time = time;
            Level = level;
            RichText = text ?? throw new ArgumentNullException(nameof(text));
            Text = text.PlainText;
        }
    }
}
