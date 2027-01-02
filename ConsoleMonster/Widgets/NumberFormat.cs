using System;
using System.Globalization;
using System.Linq;

namespace ConsoleMonster.Widgets {
    /// <summary>Compact, invariant formatting for numbers, percentages and durations used across widgets.</summary>
    public static class NumberFormat {
        /// <summary>Formats an invariant count with the caller's singular or plural noun. No language rules or suffixes are inferred.</summary>
        /// <param name="count">The count to display.</param>
        /// <param name="singular">The noun used for exactly one.</param>
        /// <param name="plural">The noun used for other counts.</param>
        /// <returns>The count, a space and the selected noun.</returns>
        public static string CountPhrase(long count, string singular, string plural) {
            if (singular == null) throw new ArgumentNullException(nameof(singular));
            if (plural == null) throw new ArgumentNullException(nameof(plural));
            return count.ToString(CultureInfo.InvariantCulture) + " " + (count == 1 ? singular : plural);
        }

        /// <summary>Whether a value is a real number (not NaN or an infinity).</summary>
        /// <param name="value">The value.</param>
        /// <returns>True when finite.</returns>
        public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        /// <summary>The value when it is finite and positive, otherwise 0 (for scales, totals and segment widths).</summary>
        /// <param name="value">The value.</param>
        /// <returns>The usable magnitude.</returns>
        public static double PositiveOrZero(double value) => IsFinite(value) && value > 0 ? value : 0;

        // Where a value lies between two bounds, from 0 to 1. A range wider than a double can hold is halved first.
        internal static double Position(double value, double min, double max) {
            double range = max - min;
            if (!(range > 0)) { return 0; }
            double position = double.IsInfinity(range) ? (value / 2 - min / 2) / (max / 2 - min / 2) : (value - min) / range;
            return Math.Max(0, Math.Min(1, position));
        }

        /// <summary>The text for a number that has no meaningful display (NaN, infinity): an em dash, or "-" in the ASCII tier.</summary>
        /// <param name="tier">The glyph tier.</param>
        /// <returns>The dash.</returns>
        public static string Missing(Capabilities.GlyphTier tier) => tier == Capabilities.GlyphTier.Ascii ? "-" : "—";

        /// <summary>Formats a number compactly: 0.004, 950, 1.2k, 12k, 1.4M, 3G. NaN and infinities give "-".</summary>
        /// <param name="value">The value.</param>
        /// <returns>The text.</returns>
        public static string Compact(double value) {
            if (!IsFinite(value)) {
                return "-";
            }
            double abs = Math.Abs(value);
            // Smaller than this is what is left of a subtraction, not a measurement.
            if (abs < 1e-12) {
                return "0";
            }
            if (abs < 0.0001 || abs >= 1e15) {
                return value.ToString("0.#e+0", CultureInfo.InvariantCulture);
            }
            if (abs < 0.1) {
                // Two significant digits: 0.004 is not 0.
                return Rounded(value, 1 - (int)Math.Floor(Math.Log10(abs)));
            }
            if (abs < 10) {
                return Rounded(value, 2);
            }
            // The unit follows the rounded number, so 999999 is 1M and not 1000k.
            if (Math.Round(abs, 1, MidpointRounding.AwayFromZero) < 1000) {
                return Rounded(value, Math.Abs(value - Math.Round(value)) < 0.05 ? 0 : 1);
            }
            int unit = -1;
            double scaled = value;
            do {
                scaled /= 1000;
                unit++;
            } while (unit < Units.Length - 1 && Math.Round(Math.Abs(scaled), MidpointRounding.AwayFromZero) >= 1000);
            return Rounded(scaled, Math.Abs(scaled) < 10 ? 1 : 0) + Units[unit];
        }

        // A compact number with its unit. A number of bytes reads as it does in tables.
        internal static string WithUnit(double value, string? unit, CultureInfo culture) =>
            IsBytes(unit) ? Presenters.BytesPresenter.Text(value, culture) : Compact(value) + unit;

        // The same for a value that is written out instead of fitted into a plot, with all its digits.
        internal static string FullWithUnit(double value, string? unit, CultureInfo culture) =>
            IsBytes(unit) ? Presenters.BytesPresenter.Text(value, culture) : value.ToString("G", culture) + unit;

        // Labels for the values of one axis with their unit: sizes as in tables unless two different ones would read the same.
        internal static string[] TicksWithUnit(double[] values, string? unit, CultureInfo culture) {
            if (IsBytes(unit)) {
                string[] sizes = Array.ConvertAll(values, value => Presenters.BytesPresenter.Text(value, culture));
                if (sizes.Distinct().Count() == values.Distinct().Count()) { return sizes; }
            }
            return Array.ConvertAll(Ticks(values), text => text + unit);
        }

        internal static bool IsBytes(string? unit) => unit != null && unit.Trim() == "B";

        // Compact labels for the values of one axis, or longer ones when two different values would read the same: 10000,
        // 10001 and 10002 instead of 10k three times.
        internal static string[] Ticks(params double[] values) {
            string[] labels = Array.ConvertAll(values, Compact);
            double[] sorted = (double[])values.Clone();
            Array.Sort(sorted);
            double gap = double.MaxValue;
            bool same = false;
            for (int i = 1; i < sorted.Length; i++) {
                if (sorted[i] == sorted[i - 1]) { continue; }
                gap = Math.Min(gap, sorted[i] - sorted[i - 1]);
                same |= Compact(sorted[i]) == Compact(sorted[i - 1]);
            }
            if (!same) { return labels; }
            // The fewest decimals that place every value within a twentieth of the smallest step.
            for (int decimals = 0; decimals <= 12 && Math.Max(Math.Abs(sorted[0]), Math.Abs(sorted[sorted.Length - 1])) < 1e15; decimals++) {
                if (Array.TrueForAll(values, value => Math.Abs(Math.Round(value, decimals) - value) <= gap / 20)) {
                    labels = Array.ConvertAll(values, value => Math.Round(value, decimals).ToString("0.############", CultureInfo.InvariantCulture));
                    break;
                }
            }
            // A format string shows at most 15 digits, which can still be the same for two values.
            return labels.Distinct().Count() == sorted.Distinct().Count() ? labels : Array.ConvertAll(values, value => value.ToString("R", CultureInfo.InvariantCulture));
        }

        private const string Units = "kMGT";

        private static string Rounded(double value, int decimals) =>
            Math.Round(value, decimals, MidpointRounding.AwayFromZero).ToString("0.########", CultureInfo.InvariantCulture);

        /// <summary>Formats a number with thousands separators: 12,345. NaN and infinities give "-".</summary>
        /// <param name="value">The value.</param>
        /// <returns>The text.</returns>
        public static string Grouped(double value) => IsFinite(value) ? value.ToString("#,0", CultureInfo.InvariantCulture) : "-";

        /// <summary>Formats a fraction (0-1) as a whole percentage: 64%. A share above zero but under 1% reads <c>&lt;1%</c>.</summary>
        /// <param name="fraction">The fraction.</param>
        /// <returns>The text.</returns>
        public static string Percent(double fraction) {
            if (double.IsNaN(fraction)) {
                return "-";
            }
            double clamped = Math.Max(0, Math.Min(1, fraction));
            // Whole percents round down (99.9% done is not 100%), past binary noise: 29 of 100 is 29%, not 28%.
            double whole = Math.Floor(clamped * 100 + 1e-9);
            return Share((int)whole, clamped > 0, clamped < 1);
        }

        // A whole percent that never hides a share: something that is there is not 0% ("<1%"), and something short of the
        // whole is not 100% (">99%").
        internal static string Share(int whole, bool any, bool partial) =>
            whole <= 0 && any ? "<1%" : whole >= 100 && partial ? ">99%" : whole.ToString("0", CultureInfo.InvariantCulture) + "%";

        /// <summary>Formats a duration compactly: 850ms, 12.4s, 1m 12s, 1h 02m.</summary>
        /// <param name="duration">The duration.</param>
        /// <returns>The text.</returns>
        public static string Duration(TimeSpan duration) {
            if (duration < TimeSpan.Zero) {
                duration = TimeSpan.Zero;
            }
            if (duration.TotalSeconds < 1) {
                return Math.Round(duration.TotalMilliseconds).ToString("0", CultureInfo.InvariantCulture) + "ms";
            }
            if (duration.TotalSeconds < 60) {
                return duration.TotalSeconds.ToString(duration.TotalSeconds < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + "s";
            }
            if (duration.TotalHours < 1) {
                return duration.Minutes.ToString(CultureInfo.InvariantCulture) + "m " + duration.Seconds.ToString("00", CultureInfo.InvariantCulture) + "s";
            }
            return ((int)duration.TotalHours).ToString(CultureInfo.InvariantCulture) + "h " + duration.Minutes.ToString("00", CultureInfo.InvariantCulture) + "m";
        }

        /// <summary>Seconds as a duration, or null when there is no such duration (negative, not a number, without end).</summary>
        internal static TimeSpan? Seconds(double seconds) =>
            seconds >= 0 && seconds < TimeSpan.MaxValue.TotalSeconds / 2 ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;

        /// <summary>A time left, rounded up: <c>12s</c> under a minute, otherwise as <see cref="Duration"/> (<c>3m 05s</c>).</summary>
        /// <param name="remaining">The time left.</param>
        /// <returns>The text.</returns>
        public static string Remaining(TimeSpan remaining) {
            double seconds = Math.Max(0, Math.Ceiling(remaining.TotalSeconds));
            return seconds < 60 ? seconds.ToString("0", CultureInfo.InvariantCulture) + "s" : Duration(TimeSpan.FromSeconds(seconds));
        }

        /// <summary>Formats a clock: 00:01:23 (or 01:23 under an hour when <paramref name="shortForm"/> is true).</summary>
        /// <param name="elapsed">The elapsed time.</param>
        /// <param name="shortForm">Whether to drop the hours when zero.</param>
        /// <returns>The text.</returns>
        public static string Clock(TimeSpan elapsed, bool shortForm = false) {
            if (elapsed < TimeSpan.Zero) {
                elapsed = TimeSpan.Zero;
            }
            if (shortForm && elapsed.TotalHours < 1) {
                return elapsed.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":" + elapsed.Seconds.ToString("00", CultureInfo.InvariantCulture);
            }
            return ((int)elapsed.TotalHours).ToString("00", CultureInfo.InvariantCulture) + ":" + elapsed.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":" + elapsed.Seconds.ToString("00", CultureInfo.InvariantCulture);
        }
    }
}
