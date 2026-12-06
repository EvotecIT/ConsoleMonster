using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ConsoleMonster.Localization;

namespace ConsoleMonster.Commands {
    /// <summary>
    /// Converts command-line text to typed values without reflection over members, so trimming and native AOT keep
    /// working. Types outside the built-in list need an explicit parser on the option or argument.
    /// </summary>
    internal static class ValueConverter {
        /// <summary>Whether a type has a built-in conversion.</summary>
        internal static bool IsSupported(Type type) {
            if (type.IsArray) { return type.GetArrayRank() == 1 && !type.GetElementType()!.IsArray && IsSupported(type.GetElementType()!); }
            Type value = Nullable.GetUnderlyingType(type) ?? type;
            return value.IsEnum || value == typeof(string) || value == typeof(bool) || value == typeof(int) || value == typeof(long)
                || value == typeof(short) || value == typeof(byte) || value == typeof(uint) || value == typeof(ulong)
                || value == typeof(double) || value == typeof(float) || value == typeof(decimal) || value == typeof(char)
                || value == typeof(Guid) || value == typeof(TimeSpan) || value == typeof(DateTime) || value == typeof(DateTimeOffset)
                || value == typeof(Uri) || value == typeof(FileInfo) || value == typeof(DirectoryInfo) || value == typeof(Version);
        }

        /// <summary>Converts text to a value of the type, or throws <see cref="FormatException"/> with a readable message.</summary>
        internal static T Convert<T>(string text) {
            Type type = typeof(T);
            Type? underlying = Nullable.GetUnderlyingType(type);
            object value = ConvertObject(underlying ?? type, text);
            return (T)value;
        }

        /// <summary>Converts text to a boxed value of a (non-array) type.</summary>
        internal static object ConvertElement(Type type, string text) => ConvertObject(Nullable.GetUnderlyingType(type) ?? type, text);

        /// <summary>
        /// A new array of the array type <typeparamref name="T"/>. The type is named by the caller's generic
        /// instantiation, so its code exists after native compilation.
        /// </summary>
#if NET8_0_OR_GREATER
        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AOT", "IL3050",
            Justification = "T is an array type instantiated statically by the caller, so the compiler generated it; .NET 9 states this with CreateInstanceFromArrayType.")]
#endif
        internal static Array NewArray<T>(int length) {
#if NET9_0_OR_GREATER
            return Array.CreateInstanceFromArrayType(typeof(T), length);
#else
            return Array.CreateInstance(typeof(T).GetElementType()!, length);
#endif
        }

        private static object ConvertObject(Type type, string text) {
            CultureInfo culture = CultureInfo.InvariantCulture;
            if (type == typeof(string)) { return text; }
            if (type.IsEnum) { return ParseEnum(type, text); }
            try {
                if (type == typeof(bool)) { return ParseBool(text) ?? throw Invalid(text, ParseText.Labels.CommandTrueOrFalse); }
                if (type == typeof(int)) { return int.Parse(text, NumberStyles.Integer, culture); }
                if (type == typeof(long)) { return long.Parse(text, NumberStyles.Integer, culture); }
                if (type == typeof(short)) { return short.Parse(text, NumberStyles.Integer, culture); }
                if (type == typeof(byte)) { return byte.Parse(text, NumberStyles.Integer, culture); }
                if (type == typeof(uint)) { return uint.Parse(text, NumberStyles.Integer, culture); }
                if (type == typeof(ulong)) { return ulong.Parse(text, NumberStyles.Integer, culture); }
                if (type == typeof(double)) { return double.Parse(text, NumberStyles.Float, culture); }
                if (type == typeof(float)) { return float.Parse(text, NumberStyles.Float, culture); }
                if (type == typeof(decimal)) { return decimal.Parse(text, NumberStyles.Number, culture); }
                if (type == typeof(char)) { return text.Length == 1 ? text[0] : throw Invalid(text, ParseText.Labels.CommandCharacter); }
                if (type == typeof(Guid)) { return Guid.Parse(text); }
                if (type == typeof(TimeSpan)) { return ParseTimeSpan(text); }
                if (type == typeof(DateTime)) { return DateTime.Parse(text, culture, DateTimeStyles.RoundtripKind); }
                if (type == typeof(DateTimeOffset)) { return DateTimeOffset.Parse(text, culture, DateTimeStyles.AssumeLocal); }
                if (type == typeof(Version)) { return Version.Parse(text); }
                if (type == typeof(Uri)) { return new Uri(text, UriKind.RelativeOrAbsolute); }
                if (type == typeof(FileInfo)) { return new FileInfo(text); }
                if (type == typeof(DirectoryInfo)) { return new DirectoryInfo(text); }
            } catch (Exception problem) when (problem is FormatException || problem is OverflowException || problem is ArgumentException
                || problem is NotSupportedException || problem is PathTooLongException || problem is UriFormatException) {
                if (problem is FormatException format && format.Data.Contains(typeof(ValueConverter))) { throw; }
                throw Invalid(text, Describe(type));
            }
            throw new InvalidOperationException("There is no built-in conversion to " + type.Name + "; give the option or argument a parser.");
        }

        private static FormatException Invalid(string text, string expected) {
            return Marked(new FormatException(ParseText.NotA(text, expected)));
        }

        private static FormatException NotOneOf(string text, Type type) => Marked(new FormatException(ParseText.NotOneOf(text, string.Join(", ", EnumNames(type)))));

        private static FormatException Marked(FormatException problem) {
            problem.Data[typeof(ValueConverter)] = true;
            return problem;
        }

        /// <summary>What a value of the type looks like, for messages.</summary>
        internal static string Describe(Type type) {
            WidgetLabels labels = ParseText.Labels;
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte) || type == typeof(uint) || type == typeof(ulong)) {
                return labels.CommandWholeNumber;
            }
            if (type == typeof(double) || type == typeof(float) || type == typeof(decimal)) { return labels.CommandNumber; }
            if (type == typeof(bool)) { return labels.CommandTrueOrFalse; }
            if (type == typeof(TimeSpan)) { return labels.CommandDuration; }
            if (type == typeof(DateTime) || type == typeof(DateTimeOffset)) { return labels.CommandDate; }
            if (type == typeof(Guid)) { return labels.CommandGuid; }
            if (type == typeof(Version)) { return labels.CommandVersion; }
            if (type == typeof(Uri)) { return labels.CommandUri; }
            if (type == typeof(FileInfo) || type == typeof(DirectoryInfo)) { return labels.CommandPath; }
            return string.Format(CultureInfo.InvariantCulture, labels.CommandOtherType, type.Name);
        }

        /// <summary>The placeholder shown in help for a value of the type.</summary>
        internal static string Placeholder(Type type) {
            if (type.IsArray) { type = type.GetElementType()!; }
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type.IsEnum) { return Kebab(type.Name); }
            if (type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte) || type == typeof(uint) || type == typeof(ulong)
                || type == typeof(double) || type == typeof(float) || type == typeof(decimal)) {
                return "number";
            }
            if (type == typeof(TimeSpan)) { return "duration"; }
            if (type == typeof(DateTime) || type == typeof(DateTimeOffset)) { return "date"; }
            if (type == typeof(FileInfo)) { return "file"; }
            if (type == typeof(DirectoryInfo)) { return "directory"; }
            if (type == typeof(Uri)) { return "uri"; }
            if (type == typeof(Version)) { return "version"; }
            if (type == typeof(Guid)) { return "guid"; }
            if (type == typeof(char)) { return "char"; }
            return "value";
        }

        /// <summary>The names an enumeration accepts, in declaration order and in the kebab case help shows.</summary>
        internal static IReadOnlyList<string> EnumNames(Type type) {
            if (type.IsArray) { type = type.GetElementType()!; }
            type = Nullable.GetUnderlyingType(type) ?? type;
            var names = new List<string>();
            foreach (string name in Enum.GetNames(type)) { names.Add(Kebab(name)); }
            return names;
        }

        // A declared name in any case or kebab form. A number is accepted when it is a declared value, and a [Flags]
        // enumeration also takes any number and a comma-separated list of names: read,write.
        private static object ParseEnum(Type type, string text) {
            bool flags = type.IsDefined(typeof(FlagsAttribute), false);
            string[] parts = flags ? text.Split(',') : new[] { text };
            var resolved = new List<string>(parts.Length);
            foreach (string part in parts) {
                string? name = DeclaredName(type, part.Trim());
                if (name == null) { throw NotOneOf(text, type); }
                resolved.Add(name);
            }
            object value;
            try {
                value = Enum.Parse(type, string.Join(", ", resolved));
            } catch (Exception problem) when (problem is OverflowException || problem is ArgumentException) {
                // A number outside the enumeration's underlying type (256 for a byte enumeration).
                throw NotOneOf(text, type);
            }
            if (!flags && !Enum.IsDefined(type, value)) { throw NotOneOf(text, type); }
            return value;
        }

        // The declared name for a token, or the token itself when it is a number.
        private static string? DeclaredName(Type type, string token) {
            string wanted = Normalize(token);
            foreach (string name in Enum.GetNames(type)) {
                if (string.Equals(Normalize(name), wanted, StringComparison.OrdinalIgnoreCase)) { return name; }
            }
            bool number = token.Length > 0 && (char.IsDigit(token[0]) || (token[0] == '-' && token.Length > 1 && char.IsDigit(token[1])));
            if (number && decimal.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) { return token; }
            return null;
        }

        private static string Normalize(string text) => text.Replace("-", string.Empty).Replace("_", string.Empty);

        /// <summary><c>DryRun</c> becomes <c>dry-run</c>; <c>HTTPServer</c> becomes <c>http-server</c>.</summary>
        internal static string Kebab(string name) {
            var result = new StringBuilder(name.Length + 4);
            for (int i = 0; i < name.Length; i++) {
                char c = name[i];
                if (c == '_') { result.Append('-'); continue; }
                bool upper = char.IsUpper(c);
                if (upper && i > 0 && result.Length > 0 && result[result.Length - 1] != '-') {
                    bool previousLower = char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]);
                    bool nextLower = i + 1 < name.Length && char.IsLower(name[i + 1]);
                    if (previousLower || (char.IsUpper(name[i - 1]) && nextLower)) { result.Append('-'); }
                }
                result.Append(char.ToLowerInvariant(c));
            }
            return result.ToString();
        }

        internal static bool? ParseBool(string text) {
            switch (text.Trim().ToLowerInvariant()) {
                case "true": case "yes": case "on": case "1": return true;
                case "false": case "no": case "off": case "0": return false;
                default: return null;
            }
        }

        // 00:05:00 as .NET writes it, or units: 500ms, 30s, 5m, 1h30m, 2d.
        private static TimeSpan ParseTimeSpan(string text) {
            if (TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out TimeSpan exact) && text.IndexOf(':') >= 0) { return exact; }
            TimeSpan total = TimeSpan.Zero;
            int i = 0;
            bool any = false;
            string trimmed = text.Trim();
            while (i < trimmed.Length) {
                int start = i;
                while (i < trimmed.Length && (char.IsDigit(trimmed[i]) || trimmed[i] == '.')) { i++; }
                if (start == i) { throw Invalid(text, Describe(typeof(TimeSpan))); }
                double amount = double.Parse(trimmed.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
                int unitStart = i;
                while (i < trimmed.Length && char.IsLetter(trimmed[i])) { i++; }
                switch (trimmed.Substring(unitStart, i - unitStart).ToLowerInvariant()) {
                    case "ms": total += TimeSpan.FromMilliseconds(amount); break;
                    case "s": total += TimeSpan.FromSeconds(amount); break;
                    case "m": total += TimeSpan.FromMinutes(amount); break;
                    case "h": total += TimeSpan.FromHours(amount); break;
                    case "d": total += TimeSpan.FromDays(amount); break;
                    default: throw Invalid(text, Describe(typeof(TimeSpan)));
                }
                any = true;
            }
            return any ? total : throw Invalid(text, Describe(typeof(TimeSpan)));
        }
    }
}
