#if NET10_0_OR_GREATER
using System;
using System.Globalization;
using System.Text.Json;

namespace ConsoleMonster.Data {
    /// <summary>Reads JSON numbers without dropping digits: Int64, then Double, or Decimal when a double cannot hold the number as written.</summary>
    internal static class JsonNumber {
        internal static object ValueOf(JsonElement element) {
            if (element.TryGetInt64(out long integer)) { return integer; }
            double number = element.GetDouble();
            // A decimal has 28 decimal places in total, so a very small number keeps more digits as a double.
            if (Math.Abs(number) < 1e-9 || !element.TryGetDecimal(out decimal exact)) { return number; }
            return decimal.TryParse(number.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal shown) && shown == exact
                ? number
                : (object)exact;
        }
    }
}
#endif
