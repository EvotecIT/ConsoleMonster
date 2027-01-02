using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ConsoleMonster.Live {
    /// <summary>
    /// The typed cells of a recorded table row. The event's text keeps every cell as text; this second, optional field holds
    /// a type letter and the exact value for each cell that is not text (<c>i10</c>, <c>d2.5</c>, <c>cPass</c> for a status), tab-separated and empty for
    /// cells the text already describes. Readers that don't know the field still get the text.
    /// </summary>
    internal static class RecordedValues {
        /// <summary>Reads row values given as any other collection once, so that the table and the recording get the same ones.</summary>
        internal static LiveEvent AsArray(LiveEvent liveEvent) {
            if (liveEvent.Payload is object?[] || liveEvent.Payload is string || !(liveEvent.Payload is IEnumerable values)) { return liveEvent; }
            LiveEvent row = liveEvent.WithTime(liveEvent.Time);
            row.Payload = values.Cast<object?>().ToArray();
            return row;
        }

        /// <summary>Encodes the typed cells, or returns null when text describes them all.</summary>
        internal static string? Write(object?[] values) {
            StringBuilder result = new StringBuilder();
            bool typed = false;
            for (int i = 0; i < values.Length; i++) {
                if (i > 0) { result.Append('\t'); }
                string? cell = Encode(values[i]);
                typed |= cell != null;
                result.Append(cell);
            }
            return typed ? result.ToString() : null;
        }

        /// <summary>Combines the text cells with their typed values.</summary>
        internal static object?[] Read(string text, string encoded) {
            string[] cells = text.Split('\t');
            string[] typed = encoded.Split('\t');
            if (cells.Length != typed.Length) { throw new FormatException("The typed values do not match the text cells."); }
            object?[] result = new object?[cells.Length];
            for (int i = 0; i < cells.Length; i++) { result[i] = typed[i].Length == 0 ? cells[i] : Decode(typed[i][0], typed[i].Substring(1), cells[i]); }
            return result;
        }

        private static string? Encode(object? value) {
            CultureInfo culture = CultureInfo.InvariantCulture;
            switch (value) {
                case null: case System.Reflection.Missing _: return "n";
                case bool flag: return flag ? "b1" : "b0";
                case int number: return "i" + number.ToString(culture);
                case byte _: case sbyte _: case short _: case ushort _: case uint _: case long _:
                    return value is Enum ? null : "l" + Convert.ToInt64(value, culture).ToString(culture);
                case ulong number: return "m" + number.ToString(culture);
                case decimal number: return "m" + number.ToString(culture);
                case double number: return "d" + Exact(number);
                case float number: return "f" + Exact(number);
                case DateTime date: return "t" + date.ToString("o", culture);
                case DateTimeOffset date: return "o" + date.ToString("o", culture);
                case TimeSpan span: return "s" + span.Ticks.ToString(culture);
                case Widgets.TableCell cell when cell.HasValue: return Encode(cell.Value);
                case Widgets.TableCell cell when cell.Status.HasValue: return "c" + cell.Status.Value;
                case Widgets.TableCell cell when cell.AssessmentSeverity.HasValue: return "a" + cell.AssessmentSeverity.Value;
                default: return null;
            }
        }

        /// <summary>The shortest text that reads back as the same number. "R" alone loses the last digit of some on .NET Framework.</summary>
        internal static string Exact(double number) {
            string text = number.ToString("R", CultureInfo.InvariantCulture);
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double read) && read.Equals(number) ? text : number.ToString("G17", CultureInfo.InvariantCulture);
        }

        private static string Exact(float number) {
            string text = number.ToString("R", CultureInfo.InvariantCulture);
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float read) && read.Equals(number) ? text : number.ToString("G9", CultureInfo.InvariantCulture);
        }

        private static object? Decode(char type, string text, string shown) {
            CultureInfo culture = CultureInfo.InvariantCulture;
            try {
                switch (type) {
                    case 'n' when text.Length == 0: return null;
                    case 'b' when text == "0" || text == "1": return text == "1";
                    case 'i': return int.Parse(text, NumberStyles.AllowLeadingSign, culture);
                    case 'l': return long.Parse(text, NumberStyles.AllowLeadingSign, culture);
                    case 'm': return decimal.Parse(text, NumberStyles.Number, culture);
                    case 'd': return double.Parse(text, NumberStyles.Float, culture);
                    case 'f': return float.Parse(text, NumberStyles.Float, culture);
                    case 't': return DateTime.ParseExact(text, "o", culture, DateTimeStyles.RoundtripKind);
                    case 'o': return DateTimeOffset.ParseExact(text, "o", culture, DateTimeStyles.RoundtripKind);
                    case 's': return TimeSpan.FromTicks(long.Parse(text, NumberStyles.AllowLeadingSign, culture));
                    // A status cell keeps its words in the text.
                    case 'c' when Enum.TryParse(text, out Styling.StatusKind status): return Widgets.TableCell.ForStatus(status, shown);
                    case 'a' when Enum.TryParse(text, out Styling.Severity severity): return Widgets.TableCell.ForSeverity(severity, shown);
                    default: throw new FormatException("Unknown typed value '" + type + text + "'.");
                }
            } catch (OverflowException ex) { throw new FormatException("A typed value is out of range.", ex); }
        }
    }
}
