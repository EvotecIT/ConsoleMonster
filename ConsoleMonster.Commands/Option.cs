using System;
using System.Collections.Generic;
using System.Linq;

namespace ConsoleMonster.Commands {
    /// <summary>
    /// A named value on the command line, such as <c>--depth 3</c> or <c>-v</c>. Create <see cref="Option{T}"/> for one
    /// value or <see cref="ListOption{T}"/> for several, and add it to a <see cref="Command"/>.
    /// </summary>
    public abstract class Option {
        private readonly List<string> _aliases;

        private protected Option(string name, string[] aliases, Type valueType) {
            if (string.IsNullOrWhiteSpace(name)) { throw new ArgumentException("An option needs a name.", nameof(name)); }
            if (aliases == null) { throw new ArgumentNullException(nameof(aliases)); }
            if (name.Any(char.IsWhiteSpace) || aliases.Any(alias => string.IsNullOrWhiteSpace(alias) || alias.Any(char.IsWhiteSpace))) {
                throw new ArgumentException("Option names cannot be empty or contain spaces.", nameof(name));
            }
            Name = name;
            _aliases = aliases.ToList();
            ValueType = valueType;
        }

        /// <summary>The main name, written as users type it, for example <c>--depth</c>.</summary>
        public string Name { get; }

        /// <summary>Other names that mean the same option, for example <c>-d</c>.</summary>
        public IReadOnlyList<string> Aliases => _aliases;

        /// <summary>The name and the aliases.</summary>
        public IEnumerable<string> Names => new[] { Name }.Concat(_aliases);

        /// <summary>One sentence for help.</summary>
        public string? Description { get; set; }

        /// <summary>The value placeholder in help, without brackets, for example <c>path</c>. Defaults to one from the type.</summary>
        public string? ValueName { get; set; }

        /// <summary>A heading that groups the option in help.</summary>
        public string? Group { get; set; }

        /// <summary>Whether the command fails without this option.</summary>
        public bool Required { get; set; }

        /// <summary>Whether the option is left out of help. It still parses.</summary>
        public bool Hidden { get; set; }

        /// <summary>Whether the option also applies to every subcommand of the command it is added to.</summary>
        public bool Recursive { get; set; }

        /// <summary>Whether the value is secret, such as a password: errors never repeat it.</summary>
        public bool Sensitive { get; set; }

        /// <summary>Suggests values for shell completion, beyond the accepted values the option already lists.</summary>
        public Func<CompletionContext, IEnumerable<CompletionItem>>? Completions { get; set; }

        /// <summary>The default shown in help when it should differ from the default value's text, or be hidden (empty).</summary>
        public string? DefaultText { get; set; }

        /// <summary>The type of the value the option produces.</summary>
        public Type ValueType { get; }

        /// <summary>Whether the option is a switch: present means true and it takes no value unless written <c>--name=false</c>.</summary>
        public bool IsFlag => ValueType == typeof(bool) || ValueType == typeof(bool?);

        /// <summary>Whether the option may be given more than once, collecting a value each time: a list option or an array type.</summary>
        public virtual bool AllowsMultiple => false;

        /// <summary>For an option that collects values, splits each occurrence into several, for example <c>,</c> for <c>--tag a,b</c>. Off by default.</summary>
        public char? Separator { get; set; }

        /// <summary>For an option that collects values, whether the values after it are all taken until the next option: <c>--tag a b c</c>. Off by default.</summary>
        public bool TakesFollowingValues { get; set; }

        /// <summary>The values the option accepts, when it accepts only some: an explicit list or an enumeration's names.</summary>
        public abstract IReadOnlyList<string>? AllowedValues { get; }

        /// <summary>Whether the value may be left out, so the option alone gives its implicit value (see <see cref="Option{T}.ImplicitValue"/>).</summary>
        public virtual bool HasImplicitValue => false;

        // Stands for "given without a value" among the tokens of an option with an implicit value.
        internal static readonly string Bare = new string('\0', 1);

        // Whether a word after an option with an implicit value is its value rather than the next argument.
        internal virtual bool TakesAsValue(string token, StringComparison comparison) => false;

        /// <summary>Whether the option has a default value.</summary>
        public abstract bool HasDefaultValue { get; }

        /// <summary>The default value, boxed; null when there is none.</summary>
        public abstract object? GetDefaultValue();

        internal string Placeholder => ValueName ?? DefaultPlaceholder;

        internal abstract string DefaultPlaceholder { get; }

        /// <summary>Converts and checks the tokens given for this option; throws <see cref="FormatException"/>.</summary>
        internal abstract object? Convert(IReadOnlyList<string> tokens, StringComparison comparison);

        /// <inheritdoc />
        public override string ToString() => Name;
    }

    /// <summary>
    /// An option with a value of type <typeparamref name="T"/>. A <see cref="bool"/> option is a switch. An array type,
    /// such as <c>string[]</c>, collects a value from every occurrence.
    /// </summary>
    /// <typeparam name="T">The value type. Strings, numbers, enumerations, durations, dates, paths, URIs and one-dimensional arrays of them convert without a parser.</typeparam>
    public class Option<T> : Option {
        private readonly ValueRules<T> _rules = new ValueRules<T>();
        private Func<T>? _defaultFactory;
        private T _implicitValue = default!;
        private bool _hasImplicitValue;

        /// <summary>Creates the option.</summary>
        /// <param name="name">The main name, for example <c>--depth</c>.</param>
        /// <param name="aliases">Other names, for example <c>-d</c>.</param>
        public Option(string name, params string[] aliases) : base(name, aliases, typeof(T)) {
        }

        /// <summary>
        /// Converts the text of one occurrence to the value instead of the built-in conversion. Throw
        /// <see cref="FormatException"/> with a readable message to reject it. For an array type the arrays read from
        /// each occurrence are joined.
        /// </summary>
        public Func<string, T>? Parser {
            get => _rules.Parser;
            set => _rules.Parser = value;
        }

        /// <inheritdoc />
        public override bool AllowsMultiple => typeof(T).IsArray;

        /// <summary>A default value used when the option is not given.</summary>
        public T DefaultValue {
            get => _defaultFactory == null ? default! : _defaultFactory();
            set => _defaultFactory = () => value;
        }

        /// <summary>Computes the default when the option is not given; set it instead of <see cref="DefaultValue"/> for values read at run time.</summary>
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

        /// <summary>
        /// The value the option gives when it is written without one: <c>--log</c> instead of <c>--log debug</c>. Setting
        /// it makes the value optional. A value is then read from <c>--log=debug</c>, or from the next word when that word
        /// is one the option accepts: a listed value, or text that converts to the type. A string option, or one with its
        /// own <see cref="Parser"/>, without listed values takes only the attached form. Left out entirely, the option still gives <see cref="DefaultValue"/>.
        /// </summary>
        public T ImplicitValue {
            get => _implicitValue;
            set {
                if (typeof(T).IsArray) { throw new InvalidOperationException("An option that collects values cannot leave its value out."); }
                if (IsFlag) { throw new InvalidOperationException("A switch is true when written alone; give it a DefaultValue instead."); }
                _implicitValue = value;
                _hasImplicitValue = true;
            }
        }

        /// <inheritdoc />
        public override bool HasImplicitValue => _hasImplicitValue;

        internal override bool TakesAsValue(string token, StringComparison comparison) {
            if (_rules.Allowed != null) { return _rules.Allowed.Any(value => string.Equals(value, token, comparison)); }
            if (_rules.Parser != null || typeof(T) == typeof(string) || !ValueConverter.IsSupported(typeof(T))) { return false; }
            // Every form the conversion takes counts (an enumeration's numbers and other spellings too); the message of
            // a failed try is never shown, so it is not looked up in the error output's language.
            using (ParseText.Probe()) {
                try {
                    _rules.Read(token, comparison);
                    return true;
                } catch (FormatException) {
                    return false;
                }
            }
        }

        internal override string DefaultPlaceholder => ValueConverter.Placeholder(typeof(T));

        /// <summary>Accepts only these values. Matching follows the application's case setting; the listed spelling is what the command receives.</summary>
        /// <param name="values">The accepted values.</param>
        /// <returns>This option.</returns>
        public Option<T> AcceptOnly(params string[] values) {
            _rules.AcceptOnly(values);
            return this;
        }

        /// <summary>Adds a check. Return a message to reject the value, or null to accept it.</summary>
        /// <param name="validator">The check.</param>
        /// <returns>This option.</returns>
        public Option<T> Validate(Func<T, string?> validator) {
            _rules.Validate(validator);
            return this;
        }

        internal override object? Convert(IReadOnlyList<string> tokens, StringComparison comparison) {
            if (_hasImplicitValue && ReferenceEquals(tokens[tokens.Count - 1], Bare)) {
                string? check = _rules.Check(_implicitValue);
                if (check != null) { throw new FormatException(check); }
                return _implicitValue;
            }
            if (_rules.Parser == null) { ValueRules<T>.EnsureConvertible(Name); }
            // The last occurrence wins, as in most tools: a later "--depth 5" overrides an earlier one from a response file.
            T value = typeof(T).IsArray ? _rules.ReadArray(tokens, Separator, comparison) : _rules.Read(tokens[tokens.Count - 1], comparison);
            string? problem = _rules.Check(value);
            if (problem != null) { throw new FormatException(problem); }
            return value;
        }
    }

    /// <summary>An option given once or more, collecting every value: <c>--tag a --tag b</c>, or <c>--tag a,b</c> with a <see cref="Option.Separator"/>.</summary>
    /// <typeparam name="T">The type of each value.</typeparam>
    public class ListOption<T> : Option {
        private readonly ValueRules<T> _rules = new ValueRules<T>();
        private Func<IReadOnlyList<T>>? _defaultFactory;

        /// <summary>Creates the option.</summary>
        /// <param name="name">The main name, for example <c>--tag</c>.</param>
        /// <param name="aliases">Other names.</param>
        public ListOption(string name, params string[] aliases) : base(name, aliases, typeof(IReadOnlyList<T>)) {
        }

        /// <inheritdoc />
        public override bool AllowsMultiple => true;

        /// <summary>Converts the text of each value instead of the built-in conversion.</summary>
        public Func<string, T>? Parser {
            get => _rules.Parser;
            set => _rules.Parser = value;
        }

        /// <summary>The values used when the option is not given. Without one the value is an empty list.</summary>
        public IReadOnlyList<T>? DefaultValue {
            get => _defaultFactory?.Invoke();
            set => _defaultFactory = value == null ? null : () => value;
        }

        /// <summary>Computes the default values at run time.</summary>
        public Func<IReadOnlyList<T>>? DefaultValueFactory {
            get => _defaultFactory;
            set => _defaultFactory = value;
        }

        /// <inheritdoc />
        public override IReadOnlyList<string>? AllowedValues => _rules.ListedValues(typeof(T));

        /// <inheritdoc />
        public override bool HasDefaultValue => _defaultFactory != null;

        /// <inheritdoc />
        public override object? GetDefaultValue() => _defaultFactory?.Invoke();

        internal override string DefaultPlaceholder => ValueConverter.Placeholder(typeof(T));

        /// <summary>Accepts only these values.</summary>
        /// <param name="values">The accepted values.</param>
        /// <returns>This option.</returns>
        public ListOption<T> AcceptOnly(params string[] values) {
            _rules.AcceptOnly(values);
            return this;
        }

        /// <summary>Adds a check for each value. Return a message to reject the value, or null to accept it.</summary>
        /// <param name="validator">The check.</param>
        /// <returns>This option.</returns>
        public ListOption<T> Validate(Func<T, string?> validator) {
            _rules.Validate(validator);
            return this;
        }

        internal override object? Convert(IReadOnlyList<string> tokens, StringComparison comparison) {
            if (_rules.Parser == null) { ValueRules<T>.EnsureConvertible(Name); }
            var values = new List<T>();
            foreach (string token in tokens) {
                IEnumerable<string> parts = Separator.HasValue ? token.Split(Separator.Value).Select(p => p.Trim()).Where(p => p.Length > 0) : new[] { token };
                foreach (string part in parts) {
                    T value = _rules.Read(part, comparison);
                    string? problem = _rules.Check(value);
                    if (problem != null) { throw new FormatException(problem); }
                    values.Add(value);
                }
            }
            return values;
        }
    }
}
