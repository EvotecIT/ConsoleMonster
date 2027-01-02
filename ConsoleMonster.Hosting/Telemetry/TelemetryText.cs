using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ConsoleMonster.Sessions;
using ConsoleMonster.Values;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Hosting {
    /// <summary>
    /// Text the application put into its telemetry, made safe to show: secrets masked by the rules every other view uses
    /// (<see cref="SecretValues"/> for a named value, the recording redactor for free text), control characters replaced
    /// and the length limited. It runs when a value is about to be shown, never on the thread that reported it.
    /// </summary>
    internal static class TelemetryText {
        internal const string Redacted = "[REDACTED]";

        /// <summary>The most text looked at. A secret that this cuts in two is masked as well.</summary>
        internal const int MaxSourceLength = 2048;

        private const int MaxShownLength = 160;
        private static readonly Lazy<RecordingRedactor> Redactor = new Lazy<RecordingRedactor>(() => new RecordingRedactor(Array.Empty<string>(), Redacted));

        internal static string Tags(IEnumerable<KeyValuePair<string, object?>> tags) {
            StringBuilder text = new StringBuilder();
            foreach (KeyValuePair<string, object?> tag in tags) {
                if (text.Length > 0) {
                    text.Append(' ');
                }
                text.Append(Text(tag.Key)).Append('=').Append(Value(tag.Key, tag.Value));
            }
            return text.ToString();
        }

        internal static string Value(string name, object? value) {
            string text = Format(value);
            if (!SecretValues.Enabled) {
                return Clean(text);
            }
            // The text and not the value: a number under a secret's name is a secret as well.
            if (SecretValues.ShouldMask(name, text)) {
                return Redacted;
            }
            // Some rules need the name (an Authorization header), so the value is also checked behind its last part.
            string prefix = name.Substring(name.LastIndexOf('.') + 1) + ": ";
            string withName = Redact(prefix, text);
            return withName.StartsWith(prefix, StringComparison.Ordinal) ? Clean(withName.Substring(prefix.Length)) : Redacted;
        }

        /// <summary>Free text: a name, a status description, an exception message.</summary>
        internal static string Text(string? text) {
            if (string.IsNullOrEmpty(text)) {
                return string.Empty;
            }
            return Clean(SecretValues.Enabled ? Redact(string.Empty, text!) : text!);
        }

        /// <summary>What is worth keeping of a text to show later: one character more than is looked at, so it still shows that it was cut.</summary>
        internal static string? Kept(string? text) => text == null || text.Length <= MaxSourceLength ? text : text.Substring(0, MaxSourceLength + 1);

        private static string Redact(string prefix, string text) => text.Length <= MaxSourceLength
            ? Redactor.Value.Apply(prefix + text)
            : Redactor.Value.ApplyCut(prefix + text.Substring(0, MaxSourceLength));

        private static string Format(object? value) {
            try {
                switch (value) {
                    case null:
                        return "null";
                    case string text:
                        return text;
                    case bool flag:
                        return flag ? "true" : "false";
                    case Type type:
                        return "(" + type.Name + ")";
                    case IFormattable formattable:
                        return formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty;
                    default:
                        return value.ToString() ?? string.Empty;
                }
            } catch (Exception) {
                // The value's own ToString failed.
                return "(" + value!.GetType().Name + ")";
            }
        }

        private static string Clean(string text) {
            int length = Math.Min(text.Length, MaxShownLength);
            if (length < text.Length && char.IsHighSurrogate(text[length - 1])) {
                length--;
            }
            StringBuilder result = new StringBuilder(length + 3);
            for (int i = 0; i < length; i++) {
                result.Append(char.IsControl(text[i]) ? ' ' : text[i]);
            }
            return length < text.Length ? result.Append("...").ToString() : result.ToString();
        }

        /// <summary>A measured value with its unit: <c>12,402</c>, <c>37.5 %</c>, <c>128 MB</c>, <c>85ms</c>.</summary>
        internal static string Number(double value, string? unit) {
            if (!NumberFormat.IsFinite(value)) {
                return "-";
            }
            switch (unit) {
                case "s":
                    return Seconds(value);
                case "ms":
                    return Seconds(value / 1000);
                case "us":
                    return Seconds(value / 1000000);
                case "ns":
                    return Seconds(value / 1000000000);
                case "By":
                    return Bytes(value);
                default:
                    string number = Math.Abs(value) >= 10000000 ? NumberFormat.Compact(value)
                        : value == Math.Round(value) ? NumberFormat.Grouped(value)
                        : NumberFormat.Compact(value);
                    // {order} and 1 only describe what is counted.
                    return string.IsNullOrEmpty(unit) || unit == "1" || unit![0] == '{' ? number : number + " " + Text(unit);
            }
        }

        internal static string Rate(double value) => NumberFormat.Compact(Math.Round(value, 1)) + "/s";

        internal static string Duration(TimeSpan duration) => Seconds(Math.Max(0, duration.TotalSeconds));

        private static string Seconds(double seconds) {
            double milliseconds = seconds * 1000;
            if (Math.Abs(milliseconds) < 10 && milliseconds != 0) {
                return milliseconds.ToString(Math.Abs(milliseconds) < 1 ? "0.0##" : "0.#", CultureInfo.InvariantCulture) + "ms";
            }
            if (seconds < 0 || seconds > TimeSpan.MaxValue.TotalSeconds / 2) {
                return seconds.ToString("0.#", CultureInfo.InvariantCulture) + "s";
            }
            return NumberFormat.Duration(TimeSpan.FromSeconds(seconds));
        }

        private static string Bytes(double value) {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            int unit = 0;
            while (Math.Abs(value) >= 1024 && unit < units.Length - 1) {
                value /= 1024;
                unit++;
            }
            return value.ToString(unit == 0 || Math.Abs(value) >= 100 ? "0" : "0.#", CultureInfo.InvariantCulture) + " " + units[unit];
        }
    }
}
