using System;
using System.Globalization;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Presenters {
    /// <summary>
    /// A point in time, absolute, relative to now, or both. Accepts <see cref="DateTime"/>, <see cref="DateTimeOffset"/> and
    /// ISO 8601 strings. A date keeps its own time: a UTC value is followed by <c>UTC</c>, a value with another offset than
    /// the local one by that offset (<c>+05:30</c>), and a local value by nothing. Only a time zone given here or in
    /// <see cref="PresentationOptions.TimeZone"/> converts it. Relative dates are for the screen; redirected and exported
    /// output shows the date instead. <see cref="PresentedValue.Number"/> is the
    /// number of days from now (negative in the past), so tone rules can flag, for example, certificates that expire soon.
    /// <see cref="DateTime.MinValue"/> and <see cref="DateTime.MaxValue"/> (and values within 14 hours of them) show as
    /// "never" with no number.
    /// </summary>
    public sealed class DatePresenter : ICellPresenter {
        /// <summary>Creates a date presenter.</summary>
        /// <param name="display">Absolute, relative or both (default absolute).</param>
        /// <param name="timestampFormat">The absolute format (default <c>yyyy-MM-dd HH:mm</c>).</param>
        /// <param name="timeZone">The time zone for absolute dates, or null for the context's.</param>
        public DatePresenter(DateDisplay display = DateDisplay.Absolute, string? timestampFormat = null, TimeZoneInfo? timeZone = null) {
            Display = display;
            TimestampFormat = timestampFormat ?? DefaultFormat;
            TimeZone = timeZone;
        }

        /// <summary>Absolute, relative or both.</summary>
        public DateDisplay Display { get; }

        /// <summary>The absolute format.</summary>
        public string TimestampFormat { get; }

        /// <summary>The time zone override, or null.</summary>
        public TimeZoneInfo? TimeZone { get; }

        /// <inheritdoc />
        public PresentedValue Present(object? value, PresenterContext context) {
            if (IsSentinel(value)) {
                // DateTime.MinValue/MaxValue are the usual "never" values (directory attributes, default structs).
                return new PresentedValue(StyledLine.From(context.Render.Labels.Never, context.Render.Style(ThemeToken.Muted)));
            }
            if (!TryGetTime(value, out DateTimeOffset time)) {
                return new TextPresenter().Present(value, context);
            }
            string absolute = Absolute(time, IsUtc(value), TimestampFormat, TimeZone ?? context.RequestedTimeZone, context.Culture);
            string relative = Relative(time - context.Now);
            Style text = context.Render.Style(ThemeToken.Text);
            Style muted = context.Render.Style(ThemeToken.Muted);
            StyledLine line;
            switch (context.Render.Profile.Destination == OutputDestination.Saved ? DateDisplay.Absolute
                : Display == DateDisplay.Relative && context.Render.Profile.Destination == OutputDestination.Unknown ? DateDisplay.Both : Display) {
                case DateDisplay.Relative:
                    line = StyledLine.From(relative, text);
                    break;
                case DateDisplay.Both:
                    line = new StyledLine(new[] { new TextSpan(absolute, text), new TextSpan(" (" + relative + ")", muted) });
                    break;
                default:
                    line = StyledLine.From(absolute, text);
                    break;
            }
            return new PresentedValue(line) { Number = (time - context.Now).TotalDays };
        }

        // Some calendars (Um al-Qura of ar-SA) cover only a part of the dates; the others show in the Gregorian calendar.
        private static string Absolute(DateTimeOffset time, bool utc, string format, TimeZoneInfo? requested, CultureInfo culture) {
            DateTimeOffset shown = requested == null ? time : InZone(time, requested);
            string mark = requested == null && !WritesZone(format) ? ZoneMark(time, utc) : string.Empty;
            try {
                return shown.ToString(format, culture) + mark;
            } catch (ArgumentOutOfRangeException) {
                return shown.ToString(format, CultureInfo.InvariantCulture) + mark;
            }
        }

        /// <summary>What to write after a date formatted with <paramref name="format"/>: its zone when it is not local time and the format leaves it out.</summary>
        internal static string Mark(object? value, string format) =>
            (value is DateTime || value is DateTimeOffset) && !IsSentinel(value) && !WritesZone(format) && TryGetTime(value, out DateTimeOffset time) ? ZoneMark(time, IsUtc(value)) : string.Empty;

        private static DateTimeOffset InZone(DateTimeOffset time, TimeZoneInfo zone) {
            try {
                return TimeZoneInfo.ConvertTime(time, zone);
            } catch (ArgumentOutOfRangeException) {
                // Within a day of the representable range the zone shift cannot be applied; show the value unshifted.
                return time;
            }
        }

        // What follows a date that is not in local time, so two dates with the same digits are never mistaken for each other.
        private static string ZoneMark(DateTimeOffset time, bool utc) {
            if (utc) { return " UTC"; }
            if (time.Offset == InZone(time, TimeZoneInfo.Local).Offset) { return string.Empty; }
            return time.Offset == TimeSpan.Zero ? " UTC" : " " + time.ToString("zzz", CultureInfo.InvariantCulture);
        }

        // Standard formats that write the offset (or convert to UTC), and custom ones with z or K outside quotes.
        private static bool WritesZone(string format) {
            if (format.Length == 1) { return "oOrRuU".IndexOf(format[0]) >= 0; }
            char quote = '\0';
            for (int i = 0; i < format.Length; i++) {
                char c = format[i];
                if (c == '\\') { i++; }
                else if (quote != '\0') { if (c == quote) { quote = '\0'; } }
                else if (c == '\'' || c == '"') { quote = c; }
                else if (c == 'z' || c == 'K') { return true; }
            }
            return false;
        }

        private static bool IsUtc(object? value) => value is DateTime date && date.Kind == DateTimeKind.Utc;

        /// <summary>
        /// A point in time as text the same way everywhere (tables, records, titles, trees, Show-Console and the change
        /// view): ISO-style <c>yyyy-MM-dd HH:mm</c>, whatever the culture, so dates sort and read the same on every machine.
        /// The value keeps its own time: a UTC value is followed by <c>UTC</c> and a value with another offset than the local
        /// one by that offset, unless <paramref name="timeZone"/> asks for a conversion. "never" stands for
        /// <see cref="DateTime.MinValue"/> and <see cref="DateTime.MaxValue"/>. With <paramref name="precise"/> the seconds
        /// (and milliseconds when present) are added, for two values that differ below a minute.
        /// </summary>
        /// <param name="value">A <see cref="DateTime"/> or <see cref="DateTimeOffset"/>.</param>
        /// <param name="timeZone">The time zone to convert to, or null for the value's own time.</param>
        /// <param name="precise">Whether to show seconds.</param>
        /// <returns>The text, or null when the value is not a point in time.</returns>
        public static string? Text(object? value, TimeZoneInfo? timeZone = null, bool precise = false) =>
            Write(value, timeZone, time => !precise ? DefaultFormat : time.Millisecond != 0 ? "yyyy-MM-dd HH:mm:ss.fff" : "yyyy-MM-dd HH:mm:ss");

        /// <summary>A point in time to the tick, with the same time zone mark as <see cref="Text"/> (for values that differ below a millisecond).</summary>
        /// <param name="value">A <see cref="DateTime"/> or <see cref="DateTimeOffset"/>.</param>
        /// <returns>The text, or null when the value is not a point in time.</returns>
        public static string? ExactText(object? value) => Write(value, null, time => "yyyy-MM-dd HH:mm:ss.fffffff");

        /// <summary>
        /// What identifies a point in time in a group: the moment in UTC, to the tick. The same moment has the same key
        /// whatever its kind or offset, and two moments never share one.
        /// </summary>
        /// <param name="value">A <see cref="DateTime"/> or <see cref="DateTimeOffset"/>.</param>
        /// <returns>The key, or null when the value is not a point in time.</returns>
        internal static string? KeyText(object? value) => !(value is DateTime) && !(value is DateTimeOffset) ? null
            : new DateTime(Math.Max(DateTime.MinValue.Ticks, Math.Min(DateTime.MaxValue.Ticks, UtcTicks(value)!.Value))).ToString(KeyFormat, CultureInfo.InvariantCulture) + " UTC";

        private const string KeyFormat = "yyyy-MM-dd HH:mm:ss.FFFFFFF";

        /// <summary>The time behind a <see cref="KeyText"/> key with all its digits, in the zone its <see cref="Text"/> was written in.</summary>
        /// <param name="key">The key.</param>
        /// <param name="written">The <see cref="Text"/> of the same value.</param>
        /// <returns>The text, or null when the key is not a point in time.</returns>
        internal static string? FullText(string key, string written) {
            if (written.Length < DefaultFormat.Length || !TryReadKey(key, out DateTimeOffset time)) { return null; }
            string mark = written.Substring(DefaultFormat.Length);
            if (mark.Length == 0) { time = InZone(time, TimeZoneInfo.Local); }
            else if (mark != " UTC") {
                if (!DateTimeOffset.TryParseExact(written, DefaultFormat + " zzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset own)) { return null; }
                time = time.ToOffset(own.Offset);
            }
            return time.ToString(KeyFormat, CultureInfo.InvariantCulture) + mark;
        }

        private static string? Write(object? value, TimeZoneInfo? timeZone, Func<DateTimeOffset, string> format) {
            if (!(value is DateTime) && !(value is DateTimeOffset)) {
                return null;
            }
            if (IsSentinel(value)) {
                return "never";
            }
            TryGetTime(value, out DateTimeOffset time);
            string mark = timeZone == null ? ZoneMark(time, IsUtc(value)) : string.Empty;
            if (timeZone != null) { time = InZone(time, timeZone); }
            return time.ToString(format(time), CultureInfo.InvariantCulture) + mark;
        }

        /// <summary>Reads what <see cref="KeyText"/> wrote, and the same text in local time or with an offset.</summary>
        internal static bool TryReadKey(string text, out DateTimeOffset time) {
            string read = text.EndsWith(" UTC", StringComparison.Ordinal) ? text.Substring(0, text.Length - 4) + " +00:00" : text;
            return DateTimeOffset.TryParseExact(read, new[] { KeyFormat, KeyFormat + " zzz" }, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out time);
        }

        /// <summary>Compares two points in time as instants, whatever their kind or offset; null when one is not a point in time.</summary>
        internal static int? CompareInstants(object? left, object? right) =>
            UtcTicks(left) is long first && UtcTicks(right) is long second ? first.CompareTo(second) : (int?)null;

        // The moment in ticks of UTC, or null for anything else. The first and last dates have no UTC date in most time zones,
        // so this is a number and not a date: below zero for DateTime.MinValue east of Greenwich.
        private static long? UtcTicks(object? value) {
            switch (value) {
                case DateTimeOffset offset: return offset.UtcTicks;
                case DateTime date when date.Kind == DateTimeKind.Utc: return date.Ticks;
                case DateTime date: return date.Ticks - TimeZoneInfo.Local.GetUtcOffset(date).Ticks;
                default: return null;
            }
        }

        /// <summary>The absolute format every command uses by default.</summary>
        public const string DefaultFormat = "yyyy-MM-dd HH:mm";

        /// <summary>Formats an offset from now: <c>just now</c>, <c>45 s ago</c>, <c>3 h ago</c>, <c>in 12 d</c>, <c>2 y ago</c>.</summary>
        /// <param name="offset">The value minus now.</param>
        /// <returns>The text.</returns>
        public static string Relative(TimeSpan offset) {
            TimeSpan d = offset.Duration();
            string amount;
            if (d.TotalSeconds < 5) {
                return "just now";
            } else if (d.TotalSeconds < 60) {
                amount = ((int)d.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " s";
            } else if (d.TotalMinutes < 60) {
                amount = ((int)d.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " m";
            } else if (d.TotalHours < 24) {
                amount = ((int)d.TotalHours).ToString(CultureInfo.InvariantCulture) + " h";
            } else if (d.TotalDays < 60) {
                amount = ((int)d.TotalDays).ToString(CultureInfo.InvariantCulture) + " d";
            } else if (d.TotalDays < 730) {
                amount = ((int)(d.TotalDays / 30.44)).ToString(CultureInfo.InvariantCulture) + " mo";
            } else {
                amount = ((int)(d.TotalDays / 365.25)).ToString(CultureInfo.InvariantCulture) + " y";
            }
            return offset < TimeSpan.Zero ? amount + " ago" : "in " + amount;
        }

        // The representable limits, or so close to them that a time-zone shift (at most 14 h) would overflow.
        private static readonly TimeSpan SentinelMargin = TimeSpan.FromHours(14);

        private static bool IsSentinel(object? value) {
            switch (value) {
                case DateTime date:
                    return date.Ticks - DateTime.MinValue.Ticks <= SentinelMargin.Ticks || DateTime.MaxValue.Ticks - date.Ticks <= SentinelMargin.Ticks;
                case DateTimeOffset offset:
                    return offset.UtcTicks - DateTime.MinValue.Ticks <= SentinelMargin.Ticks || DateTime.MaxValue.Ticks - offset.UtcTicks <= SentinelMargin.Ticks;
                default:
                    return false;
            }
        }

        private static bool TryGetTime(object? value, out DateTimeOffset time) {
            switch (value) {
                case DateTimeOffset offset:
                    time = offset;
                    return true;
                case DateTime date:
                    long utc = UtcTicks(date)!.Value;
                    // Next to the first and last dates the local offset cannot be applied.
                    time = date.Kind == DateTimeKind.Utc || utc < DateTime.MinValue.Ticks || utc > DateTime.MaxValue.Ticks
                        ? new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc)) : new DateTimeOffset(date);
                    return true;
                case string text:
                    return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out time);
                default:
                    time = default;
                    return false;
            }
        }
    }
}
