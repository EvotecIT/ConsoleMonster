using System;
using System.Collections.Generic;

namespace ConsoleMonster.Commands {
    /// <summary>
    /// A value given by position, such as the domain in <c>scan example.org</c>. Arguments are read in the order they
    /// are added; a <see cref="ListArgument{T}"/> takes every remaining value and must come last.
    /// </summary>
    public abstract class Argument {
        private protected Argument(string name, Type valueType) {
            if (string.IsNullOrWhiteSpace(name)) { throw new ArgumentException("An argument needs a name.", nameof(name)); }
            Name = name;
            ValueType = valueType;
        }

        /// <summary>The name shown in help and errors, for example <c>domain</c>.</summary>
        public string Name { get; }

        /// <summary>One sentence for help.</summary>
        public string? Description { get; set; }

        /// <summary>Whether the argument is left out of help.</summary>
        public bool Hidden { get; set; }

        /// <summary>The default shown in help when it should differ from the default value's text, or be hidden (empty).</summary>
        public string? DefaultText { get; set; }

        /// <summary>The type of the value.</summary>
        public Type ValueType { get; }

        /// <summary>Suggests values for shell completion, beyond the accepted values the argument already lists.</summary>
        public Func<CompletionContext, IEnumerable<CompletionItem>>? Completions { get; set; }

        /// <summary>Whether the command fails when the argument is missing.</summary>
        public abstract bool Required { get; }

        /// <summary>Whether the argument takes all remaining values.</summary>
        public virtual bool TakesRemaining => false;

        /// <summary>The values the argument accepts, when it accepts only some.</summary>
        public abstract IReadOnlyList<string>? AllowedValues { get; }

        /// <summary>Whether the argument has a default value.</summary>
        public abstract bool HasDefaultValue { get; }

        /// <summary>The default value, boxed; null when there is none.</summary>
        public abstract object? GetDefaultValue();

        internal abstract object? Convert(IReadOnlyList<string> tokens, StringComparison comparison);

        /// <inheritdoc />
        public override string ToString() => Name;
    }

    /// <summary>
    /// One positional value of type <typeparamref name="T"/>, or every remaining value when <typeparamref name="T"/> is an
    /// array type. It is required unless it has a default value or <see cref="Optional"/> is set.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    public class Argument<T> : Argument {
        private readonly ValueRules<T> _rules = new ValueRules<T>();
        private Func<T>? _defaultFactory;

        /// <summary>Creates the argument.</summary>
        /// <param name="name">The name shown in help, for example <c>domain</c>.</param>
        public Argument(string name) : base(name, typeof(T)) {
        }

        /// <summary>Whether the argument may be left out; its value is then the default, or <c>default(T)</c>.</summary>
        public bool Optional { get; set; }

        /// <inheritdoc />
        public override bool Required => !Optional && _defaultFactory == null;

        /// <inheritdoc />
        public override bool TakesRemaining => typeof(T).IsArray;

        /// <summary>For an array type, splits each value into several, for example <c>,</c> for <c>a,b c</c>.</summary>
        public char? Separator { get; set; }

        /// <summary>Converts text to the value instead of the built-in conversion.</summary>
        public Func<string, T>? Parser {
            get => _rules.Parser;
            set => _rules.Parser = value;
        }

        /// <summary>The value used when the argument is not given.</summary>
        public T DefaultValue {
            get => _defaultFactory == null ? default! : _defaultFactory();
            set => _defaultFactory = () => value;
        }

        /// <summary>Computes the default value at run time.</summary>
        public Func<T>? DefaultValueFactory {
            get => _defaultFactory;
            set => _defaultFactory = value;
        }

        /// <inheritdoc />
        public override IReadOnlyList<string>? AllowedValues => _rules.ListedValues(typeof(T));

        /// <inheritdoc />
        public override bool HasDefaultValue => _defaultFactory != null;

        /// <inheritdoc />
        public override object? GetDefaultValue() => _defaultFactory == null ? null : _defaultFactory();

        /// <summary>Accepts only these values.</summary>
        /// <param name="values">The accepted values.</param>
        /// <returns>This argument.</returns>
        public Argument<T> AcceptOnly(params string[] values) {
            _rules.AcceptOnly(values);
            return this;
        }

        /// <summary>Adds a check. Return a message to reject the value, or null to accept it.</summary>
        /// <param name="validator">The check.</param>
        /// <returns>This argument.</returns>
        public Argument<T> Validate(Func<T, string?> validator) {
            _rules.Validate(validator);
            return this;
        }

        internal override object? Convert(IReadOnlyList<string> tokens, StringComparison comparison) {
            if (_rules.Parser == null) { ValueRules<T>.EnsureConvertible(Name); }
            T value = typeof(T).IsArray ? _rules.ReadArray(tokens, Separator, comparison) : _rules.Read(tokens[0], comparison);
            string? problem = _rules.Check(value);
            if (problem != null) { throw new FormatException(problem); }
            return value;
        }
    }

    /// <summary>Every remaining positional value, as a list. Required (at least one value) unless <see cref="Optional"/> is set.</summary>
    /// <typeparam name="T">The type of each value.</typeparam>
    public class ListArgument<T> : Argument {
        private readonly ValueRules<T> _rules = new ValueRules<T>();

        /// <summary>Creates the argument.</summary>
        /// <param name="name">The name shown in help, for example <c>files</c>.</param>
        public ListArgument(string name) : base(name, typeof(IReadOnlyList<T>)) {
        }

        /// <summary>Whether no values at all is accepted.</summary>
        public bool Optional { get; set; }

        /// <inheritdoc />
        public override bool Required => !Optional;

        /// <inheritdoc />
        public override bool TakesRemaining => true;

        /// <summary>Converts the text of each value instead of the built-in conversion.</summary>
        public Func<string, T>? Parser {
            get => _rules.Parser;
            set => _rules.Parser = value;
        }

        /// <inheritdoc />
        public override IReadOnlyList<string>? AllowedValues => _rules.ListedValues(typeof(T));

        /// <inheritdoc />
        public override bool HasDefaultValue => false;

        /// <inheritdoc />
        public override object? GetDefaultValue() => null;

        /// <summary>Accepts only these values.</summary>
        /// <param name="values">The accepted values.</param>
        /// <returns>This argument.</returns>
        public ListArgument<T> AcceptOnly(params string[] values) {
            _rules.AcceptOnly(values);
            return this;
        }

        /// <summary>Adds a check for each value.</summary>
        /// <param name="validator">The check.</param>
        /// <returns>This argument.</returns>
        public ListArgument<T> Validate(Func<T, string?> validator) {
            _rules.Validate(validator);
            return this;
        }

        internal override object? Convert(IReadOnlyList<string> tokens, StringComparison comparison) {
            if (_rules.Parser == null) { ValueRules<T>.EnsureConvertible(Name); }
            var values = new List<T>(tokens.Count);
            foreach (string token in tokens) {
                T value = _rules.Read(token, comparison);
                string? problem = _rules.Check(value);
                if (problem != null) { throw new FormatException(problem); }
                values.Add(value);
            }
            return values;
        }
    }
}
