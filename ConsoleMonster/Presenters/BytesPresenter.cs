using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Presenters {
    /// <summary>A byte count in binary units with the culture's decimal separator: <c>512 B</c>, <c>1.4 MB</c>, <c>2.07 GB</c>.</summary>
    public sealed class BytesPresenter : ICellPresenter {
        private static readonly string[] Units = { "B", "KB", "MB", "GB", "TB", "PB" };

        // For sources that count kilobytes. Only the text is scaled; tone rules keep reading the source's own number.
        internal bool InKilobytes { get; set; }

        /// <summary>Fixed decimal places for scaled values, or null for the ordinary compact formatting.</summary>
        public int? DecimalPlaces { get; set; }

        /// <summary>Optional fixed precision by binary unit name, such as TB. Other units retain <see cref="DecimalPlaces"/>.</summary>
        public IDictionary<string, int> UnitDecimalPlaces { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <inheritdoc />
        public PresentedValue Present(object? value, PresenterContext context) {
            if (!PresenterValues.TryGetNumber(value, out double bytes) || value is TimeSpan) {
                return new TextPresenter().Present(value, context);
            }
            string number = Scale(InKilobytes ? bytes * 1024 : bytes, context.Culture, out double scaled, out int unit);
            int? decimals = UnitDecimalPlaces.TryGetValue(Units[unit], out int unitDecimals) ? unitDecimals : DecimalPlaces;
            if (unit > 0 && decimals.HasValue) { number = scaled.ToString("N" + Math.Max(0, Math.Min(8, decimals.Value)), context.Culture); }
            StyledLine line = new StyledLine(new[] {
                new TextSpan(number, context.Render.Style(ThemeToken.Text)),
                new TextSpan(" " + Units[unit], context.Render.Style(ThemeToken.Muted))
            });
            return new PresentedValue(line, HorizontalAlignment.Right) { Number = bytes };
        }

        /// <summary>The same text for places that draw a size themselves: charts and the overview.</summary>
        internal static string Text(double bytes, CultureInfo culture) => Scale(bytes, culture, out _, out int unit) + " " + Units[unit];

        private static string Scale(double bytes, CultureInfo culture, out double scaled, out int unit) {
            scaled = Math.Abs(bytes);
            unit = 0;
            while (scaled >= 1024 && unit < Units.Length - 1) {
                scaled /= 1024;
                unit++;
            }
            if (bytes < 0) {
                scaled = -scaled;
            }
            return scaled.ToString(unit == 0 ? "#,0" : Math.Abs(scaled) < 10 ? "0.##" : Math.Abs(scaled) < 100 ? "0.#" : "#,0", culture);
        }
    }
}
