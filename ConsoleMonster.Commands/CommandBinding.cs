using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ConsoleMonster.Commands {
    /// <summary>
    /// Declares a command's options and arguments against a settings class: each one reads its default from a fresh
    /// settings object and writes its value back, so the command's action receives one typed object. No reflection is
    /// involved, so it works with trimming and native AOT.
    /// </summary>
    /// <typeparam name="TSettings">The settings class; its property initialisers are the defaults.</typeparam>
    /// <example>
    /// <code>
    /// var binding = new CommandBinding&lt;ScanSettings&gt;(new Command("scan", "Checks a domain."));
    /// binding.Argument&lt;string&gt;("domain", "The domain to check.", required: true, (s, v) =&gt; s.Domain = v);
    /// binding.Option(new[] { "--depth", "-d" }, "Levels of CNAMEs to follow.", "levels", s =&gt; s.Depth, (s, v) =&gt; s.Depth = v);
    /// binding.SetAction((context, settings) =&gt; Scanner.RunAsync(settings, context.CancellationToken));
    /// </code>
    /// </example>
    public sealed class CommandBinding<TSettings> where TSettings : new() {
        private readonly List<Action<TSettings, ParseResult>> _bindings = new List<Action<TSettings, ParseResult>>();

        /// <summary>Creates bindings for a command.</summary>
        /// <param name="command">The command the options and arguments are added to.</param>
        public CommandBinding(Command command) {
            Command = command ?? throw new ArgumentNullException(nameof(command));
        }

        /// <summary>The command.</summary>
        public Command Command { get; }

        /// <summary>Adds an option whose default is the settings class's value.</summary>
        /// <param name="names">The main name, then aliases.</param>
        /// <param name="description">One sentence for help.</param>
        /// <param name="valueName">The value placeholder in help, or null for the type's.</param>
        /// <param name="readDefault">Reads the default from a fresh settings object.</param>
        /// <param name="assign">Writes the value.</param>
        /// <returns>The option, for further rules.</returns>
        public Option<TValue> Option<TValue>(string[] names, string description, string? valueName, Func<TSettings, TValue> readDefault, Action<TSettings, TValue> assign) {
            if (names == null || names.Length == 0) { throw new ArgumentException("Give the option a name.", nameof(names)); }
            if (readDefault == null) { throw new ArgumentNullException(nameof(readDefault)); }
            if (assign == null) { throw new ArgumentNullException(nameof(assign)); }
            var option = new Option<TValue>(names[0], Rest(names)) {
                Description = description,
                ValueName = valueName,
                DefaultValueFactory = () => readDefault(new TSettings())
            };
            Command.Add(option);
            _bindings.Add((settings, result) => assign(settings, result.GetValue(option)));
            return option;
        }

        /// <summary>Adds an option given once or more, whose default is the settings class's value.</summary>
        /// <param name="names">The main name, then aliases.</param>
        /// <param name="description">One sentence for help.</param>
        /// <param name="valueName">The value placeholder in help, or null for the type's.</param>
        /// <param name="readDefault">Reads the default values from a fresh settings object.</param>
        /// <param name="assign">Writes the values.</param>
        /// <returns>The option, for further rules.</returns>
        public ListOption<TValue> ListOption<TValue>(string[] names, string description, string? valueName, Func<TSettings, IReadOnlyList<TValue>?> readDefault, Action<TSettings, IReadOnlyList<TValue>> assign) {
            if (names == null || names.Length == 0) { throw new ArgumentException("Give the option a name.", nameof(names)); }
            if (readDefault == null) { throw new ArgumentNullException(nameof(readDefault)); }
            if (assign == null) { throw new ArgumentNullException(nameof(assign)); }
            var option = new ListOption<TValue>(names[0], Rest(names)) {
                Description = description,
                ValueName = valueName,
                DefaultValueFactory = () => readDefault(new TSettings()) ?? Array.Empty<TValue>()
            };
            Command.Add(option);
            _bindings.Add((settings, result) => assign(settings, result.GetValue(option)));
            return option;
        }

        /// <summary>Adds a positional argument.</summary>
        /// <param name="name">The name shown in help.</param>
        /// <param name="description">One sentence for help.</param>
        /// <param name="required">Whether the command fails without it.</param>
        /// <param name="assign">Writes the value; not called when an optional argument is missing.</param>
        /// <returns>The argument, for further rules.</returns>
        public Argument<TValue> Argument<TValue>(string name, string description, bool required, Action<TSettings, TValue> assign) {
            if (assign == null) { throw new ArgumentNullException(nameof(assign)); }
            var argument = new Argument<TValue>(name) { Description = description, Optional = !required };
            Command.Add(argument);
            _bindings.Add((settings, result) => {
                if (result.IsGiven(argument)) { assign(settings, result.GetValue(argument)); }
            });
            return argument;
        }

        /// <summary>Adds a positional argument that takes every remaining value.</summary>
        /// <param name="name">The name shown in help.</param>
        /// <param name="description">One sentence for help.</param>
        /// <param name="required">Whether at least one value is needed.</param>
        /// <param name="assign">Writes the values; not called when none were given.</param>
        /// <returns>The argument, for further rules.</returns>
        public ListArgument<TValue> ListArgument<TValue>(string name, string description, bool required, Action<TSettings, IReadOnlyList<TValue>> assign) {
            if (assign == null) { throw new ArgumentNullException(nameof(assign)); }
            var argument = new ListArgument<TValue>(name) { Description = description, Optional = !required };
            Command.Add(argument);
            _bindings.Add((settings, result) => {
                if (result.IsGiven(argument)) { assign(settings, result.GetValue(argument)); }
            });
            return argument;
        }

        /// <summary>Builds the settings from a parsed line: defaults from a fresh object, then every bound value.</summary>
        /// <param name="result">The parsed line.</param>
        /// <returns>The settings.</returns>
        public TSettings Bind(ParseResult result) {
            if (result == null) { throw new ArgumentNullException(nameof(result)); }
            var settings = new TSettings();
            foreach (Action<TSettings, ParseResult> binding in _bindings) { binding(settings, result); }
            return settings;
        }

        /// <summary>Sets the command's action to receive the bound settings, after an optional check that returns a message to reject them.</summary>
        /// <param name="execute">The action.</param>
        /// <param name="validate">Returns a message to stop with a usage error, or null to run.</param>
        public void SetAction(Func<CommandContext, TSettings, Task<int>> execute, Func<TSettings, string?>? validate = null) {
            if (execute == null) { throw new ArgumentNullException(nameof(execute)); }
            Command.SetAction(context => {
                TSettings settings = Bind(context.ParseResult);
                string? problem = validate?.Invoke(settings);
                if (!string.IsNullOrEmpty(problem)) {
                    context.App.WriteError(problem!);
                    return Task.FromResult(ExitCode.Usage);
                }
                return execute(context, settings);
            });
        }

        /// <summary>Sets the command's action to receive the parsed line, the bound settings and the cancellation token.</summary>
        /// <param name="execute">The action.</param>
        /// <param name="validate">Returns a message to stop with a usage error, or null to run.</param>
        public void SetAction(Func<ParseResult, TSettings, CancellationToken, Task<int>> execute, Func<TSettings, string?>? validate = null) {
            if (execute == null) { throw new ArgumentNullException(nameof(execute)); }
            SetAction((context, settings) => execute(context.ParseResult, settings, context.CancellationToken), validate);
        }

        private static string[] Rest(string[] names) {
            var rest = new string[names.Length - 1];
            Array.Copy(names, 1, rest, 0, rest.Length);
            return rest;
        }
    }
}
