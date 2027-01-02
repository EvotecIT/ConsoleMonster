using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Live;
using ConsoleMonster.Text;
using ConsoleMonster.Values;

namespace ConsoleMonster.Widgets {
    public sealed partial class LiveTable {
        /// <summary>The input field used as the row key; null uses the first column's key or header.</summary>
        public string? KeyProperty { get; set; }

        /// <summary>Adds or replaces one ordinary object row, preserving typed cell values.</summary>
        /// <param name="inputObject">The record or dictionary.</param>
        /// <param name="keyProperty">An explicit key field, otherwise KeyProperty or the first column.</param>
        /// <param name="shape">Host member adapters; null uses ordinary C# data adapters.</param>
        /// <returns>This table.</returns>
        public LiveTable Add(object inputObject, string? keyProperty = null, ShapeOptions? shape = null) {
            ConsoleTableRow row = Project(inputObject, keyProperty, shape);
            Set(row.Key, row.Values);
            return this;
        }

        // A key reads the same in every culture, as PowerShell converts a number given to -Key: 1.5, never 1,5.
        // Shared with Update-Console -Row, so an ordinary record fills the same columns before and after the session starts.
        internal ConsoleTableRow Project(object inputObject, string? keyProperty, ShapeOptions? shape) {
            if (inputObject == null) { throw new ArgumentNullException(nameof(inputObject)); }
            string keyName = keyProperty ?? KeyProperty ?? (Table.Columns.Count == 0 ? string.Empty : ColumnKey(Table.Columns[0]));
            if (!ValueShaper.TryGetField(inputObject, keyName, out object? key, shape) || key == null || key is FieldError) {
                throw new ArgumentException("The row has no '" + keyName + "' value to use as its key. Give KeyProperty or a value for the first column.", nameof(inputObject));
            }
            var values = new List<object?>();
            foreach (TableColumn column in Table.Columns) {
                ValueShaper.TryGetField(inputObject, ColumnKey(column), out object? value, shape);
                values.Add(value);
            }
            return new ConsoleTableRow { Key = ExactKey(key) ?? Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty, Values = values.ToArray() };
        }

        // The full text of a key whose ordinary text leaves out a part that tells two rows apart, such as the milliseconds
        // of a date or that it is in UTC; null when the ordinary text is complete.
        internal static string? ExactKey(object? key) {
            switch (key) {
                case DateTime date when date.Kind == DateTimeKind.Utc || date.Ticks % TimeSpan.TicksPerSecond != 0:
                    return date.ToString("o", CultureInfo.InvariantCulture);
                case DateTimeOffset date when date.Ticks % TimeSpan.TicksPerSecond != 0:
                    return date.ToString("o", CultureInfo.InvariantCulture);
#if NET6_0_OR_GREATER
                case TimeOnly time when time.Ticks % TimeSpan.TicksPerMinute != 0:
                    return time.ToString("o", CultureInfo.InvariantCulture);
#endif
                case double number when !double.TryParse(number.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double read) || !read.Equals(number):
                    return number.ToString("G17", CultureInfo.InvariantCulture);
                case float number when !float.TryParse(number.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out float read) || !read.Equals(number):
                    return number.ToString("G9", CultureInfo.InvariantCulture);
                default:
                    return null;
            }
        }

        private static string ColumnKey(TableColumn column) => string.IsNullOrEmpty(column.Key) ? Markup.Strip(column.Header) : column.Key!;
    }
}
