using System;
using System.Collections.Generic;
using System.Threading;

namespace ConsoleMonster.Commands {
    /// <summary>What a command line means: the chosen command, the typed values and any errors.</summary>
    public sealed class ParseResult {
        private readonly Dictionary<Option, object?> _options;
        private readonly Dictionary<Argument, object?> _arguments;
        // Each default is computed once, so a command check and the action see the same value.
        private readonly Dictionary<object, object?> _defaults;

        internal ParseResult(CommandApp app, Command command, IReadOnlyList<string> tokens, Dictionary<Option, object?> options,
            Dictionary<Argument, object?> arguments, List<ParseError> errors, List<string> unmatched, bool helpRequested, bool versionRequested,
            Dictionary<object, object?>? defaults = null) {
            _defaults = defaults ?? new Dictionary<object, object?>();
            App = app;
            Command = command;
            Tokens = tokens;
            _options = options;
            _arguments = arguments;
            Errors = errors;
            UnmatchedTokens = unmatched;
            HelpRequested = helpRequested;
            VersionRequested = versionRequested;
        }

        /// <summary>The application that parsed the line.</summary>
        public CommandApp App { get; }

        /// <summary>The command the line chose.</summary>
        public Command Command { get; }

        /// <summary>The tokens after response files were expanded.</summary>
        public IReadOnlyList<string> Tokens { get; }

        /// <summary>The problems found, in the order they appear. Empty when the line is valid.</summary>
        public IReadOnlyList<ParseError> Errors { get; }

        /// <summary>Tokens a command with <see cref="Command.AllowUnmatchedTokens"/> did not recognise, and everything after <c>--</c> it did not take.</summary>
        public IReadOnlyList<string> UnmatchedTokens { get; }

        /// <summary>Whether <c>--help</c>, <c>-h</c>, <c>-?</c>, <c>/?</c> or the <c>help</c> command asked for help.</summary>
        public bool HelpRequested { get; }

        /// <summary>Whether <c>--version</c> was given to the application.</summary>
        public bool VersionRequested { get; }

        /// <summary>The value of an option: what was given, else its default, else <c>default(T)</c> (an empty array for an array type).</summary>
        /// <param name="option">The option.</param>
        /// <returns>The value.</returns>
        public T GetValue<T>(Option<T> option) {
            if (option == null) { throw new ArgumentNullException(nameof(option)); }
            if (_options.TryGetValue(option, out object? value)) { return (T)value!; }
            return option.HasDefaultValue ? (T)Default(option, () => option.DefaultValue)! : Empty<T>();
        }

        /// <summary>The values of a list option: what was given, else its default, else an empty list.</summary>
        /// <param name="option">The option.</param>
        /// <returns>The values.</returns>
        public IReadOnlyList<T> GetValue<T>(ListOption<T> option) {
            if (option == null) { throw new ArgumentNullException(nameof(option)); }
            if (_options.TryGetValue(option, out object? value)) { return (IReadOnlyList<T>)value!; }
            return (IReadOnlyList<T>?)Default(option, () => option.DefaultValue) ?? Array.Empty<T>();
        }

        /// <summary>The value of an argument: what was given, else its default, else <c>default(T)</c>.</summary>
        /// <param name="argument">The argument.</param>
        /// <returns>The value.</returns>
        public T GetValue<T>(Argument<T> argument) {
            if (argument == null) { throw new ArgumentNullException(nameof(argument)); }
            if (_arguments.TryGetValue(argument, out object? value)) { return (T)value!; }
            return argument.HasDefaultValue ? (T)Default(argument, () => argument.DefaultValue)! : Empty<T>();
        }

        /// <summary>The values of a list argument; empty when none were given.</summary>
        /// <param name="argument">The argument.</param>
        /// <returns>The values.</returns>
        public IReadOnlyList<T> GetValue<T>(ListArgument<T> argument) {
            if (argument == null) { throw new ArgumentNullException(nameof(argument)); }
            return _arguments.TryGetValue(argument, out object? value) ? (IReadOnlyList<T>)value! : Array.Empty<T>();
        }

        // An array that was not given is empty rather than null, so callers can enumerate it.
        private static T Empty<T>() => typeof(T).IsArray ? (T)(object)ValueConverter.NewArray<T>(0) : default!;

        /// <summary>Whether the option was written on the command line (or supplied by <see cref="CommandApp.ValueSource"/>), as opposed to taking its default.</summary>
        /// <param name="option">The option.</param>
        /// <returns>True when given.</returns>
        public bool IsGiven(Option option) => _options.ContainsKey(option ?? throw new ArgumentNullException(nameof(option)));

        /// <summary>Whether the argument was written on the command line.</summary>
        /// <param name="argument">The argument.</param>
        /// <returns>True when given.</returns>
        public bool IsGiven(Argument argument) => _arguments.ContainsKey(argument ?? throw new ArgumentNullException(nameof(argument)));

        /// <summary>The value of an option or argument as an object, with defaults applied; for code that walks the model.</summary>
        /// <param name="option">The option.</param>
        /// <returns>The value, boxed.</returns>
        public object? GetValueObject(Option option) {
            if (option == null) { throw new ArgumentNullException(nameof(option)); }
            if (_options.TryGetValue(option, out object? value)) { return value; }
            return option.HasDefaultValue ? Default(option, option.GetDefaultValue) : null;
        }

        /// <summary>The value of an argument as an object, with defaults applied.</summary>
        /// <param name="argument">The argument.</param>
        /// <returns>The value, boxed.</returns>
        public object? GetValueObject(Argument argument) {
            if (argument == null) { throw new ArgumentNullException(nameof(argument)); }
            if (_arguments.TryGetValue(argument, out object? value)) { return value; }
            return argument.HasDefaultValue ? Default(argument, argument.GetDefaultValue) : null;
        }

        private object? Default(object owner, Func<object?> resolve) {
            lock (_defaults) {
                if (!_defaults.TryGetValue(owner, out object? value)) {
                    value = resolve();
                    _defaults[owner] = value;
                }
                return value;
            }
        }
    }

    /// <summary>One problem with a command line.</summary>
    public sealed class ParseError {
        internal ParseError(string message, string? token = null, Option? option = null, Argument? argument = null) {
            Message = message;
            Token = token;
            Option = option;
            Argument = argument;
        }

        /// <summary>The message, written for the person at the terminal.</summary>
        public string Message { get; }

        /// <summary>The token that caused it, when there is one.</summary>
        public string? Token { get; }

        /// <summary>The option it concerns, when there is one.</summary>
        public Option? Option { get; }

        /// <summary>The argument it concerns, when there is one.</summary>
        public Argument? Argument { get; }

        /// <inheritdoc />
        public override string ToString() => Message;
    }

    /// <summary>What a command's action receives: the parsed line and the cancellation token for Ctrl+C.</summary>
    public sealed class CommandContext {
        internal CommandContext(ParseResult result, CancellationToken cancellationToken) {
            ParseResult = result;
            CancellationToken = cancellationToken;
        }

        /// <summary>The parsed command line.</summary>
        public ParseResult ParseResult { get; }

        /// <summary>The command being run.</summary>
        public Command Command => ParseResult.Command;

        /// <summary>The application.</summary>
        public CommandApp App => ParseResult.App;

        /// <summary>Cancelled when the user presses Ctrl+C or the caller cancels.</summary>
        public CancellationToken CancellationToken { get; }

        /// <summary>Values that middleware shares with the action, such as an output policy chosen from an option.</summary>
        public IDictionary<string, object?> Items { get; } = new Dictionary<string, object?>(StringComparer.Ordinal);

        /// <summary>The value of an option.</summary>
        /// <param name="option">The option.</param>
        /// <returns>The value.</returns>
        public T GetValue<T>(Option<T> option) => ParseResult.GetValue(option);

        /// <summary>The values of a list option.</summary>
        /// <param name="option">The option.</param>
        /// <returns>The values.</returns>
        public IReadOnlyList<T> GetValue<T>(ListOption<T> option) => ParseResult.GetValue(option);

        /// <summary>The value of an argument.</summary>
        /// <param name="argument">The argument.</param>
        /// <returns>The value.</returns>
        public T GetValue<T>(Argument<T> argument) => ParseResult.GetValue(argument);

        /// <summary>The values of a list argument.</summary>
        /// <param name="argument">The argument.</param>
        /// <returns>The values.</returns>
        public IReadOnlyList<T> GetValue<T>(ListArgument<T> argument) => ParseResult.GetValue(argument);
    }
}
