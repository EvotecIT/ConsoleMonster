using System;
using System.Globalization;

namespace ConsoleMonster.Presenters {
    /// <summary>Value conversions shared by presenters, tone rules and aggregates.</summary>
    public static class PresenterValues {
        /// <summary>
        /// Converts a value to a double when it is a finite number (numbers, numeric strings in invariant format, TimeSpan
        /// seconds). NaN and infinities are not numbers here, so totals, tone rules and scales skip them.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <param name="number">The number.</param>
        /// <returns>True when the value is numeric.</returns>
        public static bool TryGetNumber(object? value, out double number) {
            number = 0;
            switch (value) {
                case null:
                    return false;
                case double d:
                    number = d;
                    return !double.IsNaN(d) && !double.IsInfinity(d);
                case float f:
                    number = f;
                    return !float.IsNaN(f) && !float.IsInfinity(f);
                case decimal m:
                    number = (double)m;
                    return true;
                case int i:
                    number = i;
                    return true;
                case long l:
                    number = l;
                    return true;
                case short s:
                    number = s;
                    return true;
                case byte b:
                    number = b;
                    return true;
                case uint ui:
                    number = ui;
                    return true;
                case ulong ul:
                    number = ul;
                    return true;
                case ushort us:
                    number = us;
                    return true;
                case sbyte sb:
                    number = sb;
                    return true;
                case TimeSpan span:
                    number = span.TotalSeconds;
                    return true;
                case bool _:
                    return false;
                case string text:
                    return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number) && !double.IsNaN(number) && !double.IsInfinity(number);
                default:
                    return false;
            }
        }

        // Below this a decimal's fixed 28 decimal places hold fewer digits than a double does.
        internal const double SmallestExact = 1e-9;

        /// <summary>
        /// Converts a value to a decimal when that keeps digits a double would lose: integers, decimals, numeric strings, and
        /// whole doubles in the <see cref="long"/> range. Other values (fractions held as double or float) stay doubles.
        /// </summary>
        internal static bool TryGetExact(object? value, out decimal number) {
            number = 0;
            switch (value) {
                case decimal m:
                    number = m;
                    return true;
                case ulong ul:
                    number = ul;
                    return true;
                case long _:
                case int _:
                case uint _:
                case short _:
                case ushort _:
                case byte _:
                case sbyte _:
                    number = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                    return true;
                case double _:
                case float _:
                    double whole = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                    if (Math.Abs(whole) >= long.MaxValue || Math.Floor(whole) != whole) { return false; }
                    number = (long)whole;
                    return true;
                case string text:
                    return TryGetNumber(text, out double parsed) && (parsed == 0 || Math.Abs(parsed) >= SmallestExact)
                        && decimal.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number);
                default:
                    return false;
            }
        }

        /// <summary>
        /// Orders two numbers by value. Integers and decimals that round to the same double still differ. Every number in such
        /// a tie is compared by one decimal of its own, so the order stays consistent when a column mixes types.
        /// </summary>
        /// <returns>False when either value is not a number.</returns>
        internal static bool TryCompareNumbers(object? x, object? y, out int order) {
            order = 0;
            if (!TryGetNumber(x, out double dx) || !TryGetNumber(y, out double dy)) { return false; }
            order = dx.CompareTo(dy);
            if (order == 0 && !double.IsNaN(dx) && !double.IsInfinity(dx)) { order = TieKey(x, dx).CompareTo(TieKey(y, dy)); }
            return true;
        }

        private static decimal TieKey(object? value, double number) {
            if (TryGetExact(value, out decimal exact)) { return exact; }
            try {
                // A cast keeps only 15 digits. Fractions use the digits the number prints with, so 0.1 still equals 0.1m.
                if (Math.Floor(number) != number) { return decimal.Parse(number.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture); }
                // Whole numbers convert exactly in two halves that each fit a long.
                const double half = 1L << 40;
                double high = Math.Floor(number / half);
                return high < long.MinValue || high >= long.MaxValue ? (decimal)number : (decimal)(long)high * (1L << 40) + (long)(number - high * half);
            } catch (OverflowException) {
                return number > 0 ? decimal.MaxValue : decimal.MinValue;
            }
        }

        /// <summary>Formats a number with a numeric format string, keeping every digit an integer or a decimal holds.</summary>
        internal static string FormatNumber(object? value, double number, string format, CultureInfo culture) =>
            TryGetExact(value, out decimal exact) ? exact.ToString(format, culture) : number.ToString(format, culture);

        /// <summary>
        /// Formats a number with an automatic format. A value that is not zero but would read as zero (0.004 as <c>0</c>) gets
        /// two significant digits instead: <c>0.004</c>, and scientific notation once it needs more than ten decimals.
        /// </summary>
        internal static string FormatAutomatic(object? value, double number, string format, CultureInfo culture) {
            string text = FormatNumber(value, number, format, culture);
            if (number == 0 || text.IndexOfAny(NonZeroDigits) >= 0) { return text; }
            int decimals = 1 - (int)Math.Floor(Math.Log10(Math.Abs(number)));
            return number.ToString(decimals <= 10 ? "0." + new string('#', decimals) : "0.#E+0", culture);
        }

        private static readonly char[] NonZeroDigits = "123456789".ToCharArray();

        /// <summary>The placeholder for a value that has no meaningful display (an unbounded duration, a non-finite number): an em dash, or "-" in the ASCII tier.</summary>
        /// <param name="context">The presenter context.</param>
        /// <returns>The dash.</returns>
        public static string Dash(PresenterContext context) {
            return context.Render.Glyphs.Tier == Capabilities.GlyphTier.Ascii ? "-" : "—";
        }

        internal static string NonFinite(object value, PresenterContext context) {
            double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            string infinity = context.Render.Glyphs.Tier == Capabilities.GlyphTier.Ascii ? "infinity" : "∞";
            return double.IsNaN(number) ? "NaN" : number < 0 ? "-" + infinity : infinity;
        }

        /// <summary>Whether a value is a NaN or infinite <see cref="double"/> or <see cref="float"/> (shown as NaN or ∞).</summary>
        /// <param name="value">The value.</param>
        /// <returns>True for NaN and infinities.</returns>
        public static bool IsNonFinite(object? value) {
            switch (value) {
                case double d:
                    return double.IsNaN(d) || double.IsInfinity(d);
                case float f:
                    return float.IsNaN(f) || float.IsInfinity(f);
                default:
                    return false;
            }
        }

        /// <summary>Whether a value counts as empty (null, DBNull or an empty string).</summary>
        /// <param name="value">The value.</param>
        /// <returns>True when empty.</returns>
        public static bool IsEmpty(object? value) {
            return value == null || value is DBNull || (value is string text && text.Length == 0);
        }

        /// <summary>Formats any value as plain text with the culture (dates and numbers included).</summary>
        /// <param name="value">The value.</param>
        /// <param name="culture">The culture.</param>
        /// <returns>The text.</returns>
        public static string ToText(object? value, CultureInfo culture) {
            if (value == null || value is DBNull) {
                return string.Empty;
            }
            if (value is IFormattable formattable) {
                return formattable.ToString(DateOrTimeFormat(value), DateOrTimeFormat(value) == null ? culture : CultureInfo.InvariantCulture);
            }
            return value.ToString() ?? string.Empty;
        }

        // A date or a time of day without the other half reads like the dates in tables; the types are missing on older targets.
        private static string? DateOrTimeFormat(object value) {
            switch (value.GetType().FullName) {
                case "System.DateOnly": return "yyyy-MM-dd";
                case "System.TimeOnly": return "HH:mm:ss.FFFFFFF";
                default: return null;
            }
        }
    }
}
