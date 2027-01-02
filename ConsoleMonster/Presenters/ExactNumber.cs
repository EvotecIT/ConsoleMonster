using System;
using System.Globalization;
using System.Numerics;

namespace ConsoleMonster.Presenters {
    /// <summary>
    /// A number as all of its decimal digits, so totals of integers, decimals, fractions and durations add up without
    /// rounding, whatever their size, type and order. A double or a float counts as the number it prints as: 0.1 is one tenth.
    /// </summary>
    internal readonly struct ExactNumber : IComparable<ExactNumber> {
        private const int PlacesOfTicks = 7;
        // Enough digits for an average: a decimal holds at most 29.
        private const int QuotientDigits = 34;

        private readonly BigInteger _digits;
        private readonly int _places;

        private ExactNumber(BigInteger digits, int places) {
            _digits = digits;
            _places = places;
        }

        /// <summary>Reads any value that <see cref="PresenterValues.TryGetNumber"/> accepts; a duration counts in seconds.</summary>
        internal static bool TryRead(object? value, out ExactNumber number) {
            number = default;
            if (!PresenterValues.TryGetNumber(value, out double rounded)) { return false; }
            switch (value) {
                case decimal exact:
                    number = Parse(exact.ToString(CultureInfo.InvariantCulture));
                    return true;
                case TimeSpan span:
                    number = new ExactNumber(span.Ticks, PlacesOfTicks);
                    return true;
                case ulong large:
                    number = new ExactNumber(large, 0);
                    return true;
                case double fraction:
                    number = Parse(Shortest(fraction));
                    return true;
                case float fraction:
                    number = Parse(Shortest(fraction));
                    return true;
                case string text:
                    // Text can hold an exponent far outside the range of a double, which reads as zero.
                    number = rounded == 0 ? default : Parse(text.Trim());
                    return true;
                default:
                    number = new ExactNumber(Convert.ToInt64(value, CultureInfo.InvariantCulture), 0);
                    return true;
            }
        }

        public static ExactNumber operator +(ExactNumber a, ExactNumber b) {
            int places = Math.Max(a._places, b._places);
            return new ExactNumber(a.At(places) + b.At(places), places);
        }

        public int CompareTo(ExactNumber other) {
            int places = Math.Max(_places, other._places);
            return At(places).CompareTo(other.At(places));
        }

        internal ExactNumber DividedBy(int count) {
            BigInteger digits = _digits;
            int places = _places;
            int missing = QuotientDigits + 10 - BigInteger.Abs(digits).ToString(CultureInfo.InvariantCulture).Length;
            if (missing > 0) {
                digits *= Power(missing);
                places += missing;
            }
            return new ExactNumber(Quotient(digits, count), places);
        }

        /// <summary>
        /// The number as a <see cref="long"/> when it is whole, otherwise as a <see cref="decimal"/>, or as a
        /// <see cref="double"/> when a decimal cannot hold it or the numbers were doubles anyway.
        /// </summary>
        internal object ToValue(bool asDouble) {
            BigInteger whole = BigInteger.DivRem(_digits, Power(_places), out BigInteger rest);
            if (rest.IsZero && whole >= long.MinValue && whole <= long.MaxValue) { return (long)whole; }
            string text = _digits.ToString(CultureInfo.InvariantCulture) + "E" + (-_places).ToString(CultureInfo.InvariantCulture);
            // A decimal has 28 places at most, so a very small number keeps more digits as a double.
            bool small = BigInteger.Abs(_digits) * 1000000000 < Power(_places);
            if (!asDouble && !small && decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal exact)) { return exact; }
            // Past the largest double there is no number to show; older frameworks refuse to read one instead of giving infinity.
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number
                : _digits.Sign < 0 ? double.NegativeInfinity : double.PositiveInfinity;
        }

        /// <summary>The number of seconds as a duration; one beyond the range is the longest there is.</summary>
        internal TimeSpan ToTimeSpan() {
            BigInteger ticks = _places <= PlacesOfTicks ? At(PlacesOfTicks) : Quotient(_digits, Power(_places - PlacesOfTicks));
            return ticks > long.MaxValue ? TimeSpan.MaxValue : ticks < long.MinValue ? TimeSpan.MinValue : new TimeSpan((long)ticks);
        }

        private BigInteger At(int places) => places == _places ? _digits : _digits * Power(places - _places);

        private static BigInteger Quotient(BigInteger digits, BigInteger by) {
            BigInteger quotient = BigInteger.DivRem(digits, by, out BigInteger rest);
            return BigInteger.Abs(rest) * 2 >= by ? quotient + digits.Sign : quotient;
        }

        private static BigInteger Power(int places) => BigInteger.Pow(10, places);

        // .NET Framework sometimes prints a double with a digit too few; 17 digits always read back as the same number.
        private static string Shortest(double number) {
            string text = number.ToString("R", CultureInfo.InvariantCulture);
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double read) && read.Equals(number) ? text : number.ToString("G17", CultureInfo.InvariantCulture);
        }

        private static string Shortest(float number) {
            string text = number.ToString("R", CultureInfo.InvariantCulture);
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float read) && read.Equals(number) ? text : number.ToString("G9", CultureInfo.InvariantCulture);
        }

        // Invariant number text that was read as a number already: a sign, digits with an optional point, an exponent.
        private static ExactNumber Parse(string text) {
            int mark = text.IndexOfAny(new[] { 'e', 'E' });
            int exponent = mark < 0 ? 0 : int.Parse(text.Substring(mark + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            string digits = mark < 0 ? text : text.Substring(0, mark);
            int point = digits.IndexOf('.');
            if (point >= 0) {
                exponent -= digits.Length - point - 1;
                digits = digits.Remove(point, 1);
            }
            BigInteger number = BigInteger.Parse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            return exponent > 0 ? new ExactNumber(number * Power(exponent), 0) : new ExactNumber(number, -exponent);
        }
    }
}
