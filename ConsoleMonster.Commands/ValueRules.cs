using System;
using System.Collections.Generic;
using System.Linq;

namespace ConsoleMonster.Commands {
    /// <summary>How one typed value is read and checked: the shared part of options and arguments.</summary>
    internal sealed class ValueRules<T> {
        private readonly List<Func<T, string?>> _validators = new List<Func<T, string?>>();
        private List<string>? _allowed;

        internal Func<string, T>? Parser { get; set; }

        internal IReadOnlyList<string>? Allowed => _allowed;

        internal void AcceptOnly(IEnumerable<string> values) {
            if (values == null) { throw new ArgumentNullException(nameof(values)); }
            _allowed = values.ToList();
            if (_allowed.Count == 0) { throw new ArgumentException("Give at least one accepted value.", nameof(values)); }
        }

        internal void Validate(Func<T, string?> validator) => _validators.Add(validator ?? throw new ArgumentNullException(nameof(validator)));

        /// <summary>The allowed values to list in help and in errors: the explicit list, else an enumeration's names.</summary>
        internal IReadOnlyList<string>? ListedValues(Type type) {
            if (_allowed != null) { return _allowed; }
            if (type.IsArray) { type = type.GetElementType()!; }
            Type value = Nullable.GetUnderlyingType(type) ?? type;
            return Parser == null && value.IsEnum ? ValueConverter.EnumNames(value) : null;
        }

        internal static void EnsureConvertible(string name) {
            if (!ValueConverter.IsSupported(typeof(T))) {
                throw new NotSupportedException(name + " has the type " + typeof(T).Name + ", which has no built-in conversion; set its Parser.");
            }
        }

        /// <summary>Reads one token, checking the accepted values first; throws <see cref="FormatException"/>.</summary>
        internal T Read(string text, StringComparison comparison) {
            if (_allowed != null) {
                string? match = _allowed.FirstOrDefault(value => string.Equals(value, text, comparison));
                if (match == null) { throw new FormatException("'" + text + "' is not one of: " + string.Join(", ", _allowed) + "."); }
                text = match;
            }
            if (Parser != null) {
                try {
                    return Parser(text);
                } catch (Exception problem) when (problem is FormatException || problem is ArgumentException || problem is OverflowException) {
                    throw new FormatException(problem.Message, problem);
                }
            }
            return ValueConverter.Convert<T>(text);
        }

        /// <summary>
        /// Reads every token into one array value: each token split by the separator, each part converted on its own. A
        /// parser, when set, reads a whole token into an array and the arrays are joined.
        /// </summary>
        internal T ReadArray(IReadOnlyList<string> tokens, char? separator, StringComparison comparison) {
            Type element = typeof(T).GetElementType()!;
            var items = new List<object?>();
            foreach (string token in tokens) {
                if (Parser != null) {
                    // As for a single value, the accepted values apply to what was typed, before the parser reads it.
                    string typed = token;
                    if (_allowed != null) {
                        typed = _allowed.FirstOrDefault(value => string.Equals(value, token, comparison))
                            ?? throw new FormatException("'" + token + "' is not one of: " + string.Join(", ", _allowed) + ".");
                    }
                    Array parsed;
                    try {
                        parsed = (Array)(object)Parser(typed)!;
                    } catch (Exception problem) when (problem is FormatException || problem is ArgumentException || problem is OverflowException) {
                        throw new FormatException(problem.Message, problem);
                    }
                    foreach (object? item in parsed) { items.Add(item); }
                    continue;
                }
                IEnumerable<string> parts = separator.HasValue ? token.Split(separator.Value).Select(p => p.Trim()).Where(p => p.Length > 0) : new[] { token };
                foreach (string part in parts) {
                    string text = part;
                    if (_allowed != null) {
                        text = _allowed.FirstOrDefault(value => string.Equals(value, part, comparison))
                            ?? throw new FormatException("'" + part + "' is not one of: " + string.Join(", ", _allowed) + ".");
                    }
                    items.Add(ValueConverter.ConvertElement(element, text));
                }
            }
            Array array = ValueConverter.NewArray<T>(items.Count);
            for (int i = 0; i < items.Count; i++) { array.SetValue(items[i], i); }
            return (T)(object)array;
        }

        /// <summary>The first validation message for a value, or null when it is valid.</summary>
        internal string? Check(T value) {
            foreach (Func<T, string?> validator in _validators) {
                string? message = validator(value);
                if (!string.IsNullOrEmpty(message)) { return message; }
            }
            return null;
        }
    }
}
