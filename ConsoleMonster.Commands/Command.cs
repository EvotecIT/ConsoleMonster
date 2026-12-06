using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ConsoleMonster.Commands {
    /// <summary>
    /// A command: its options, positional arguments, subcommands and the action that runs it. Build the tree with a
    /// collection initializer, <c>new Command("scan", "Checks a domain.") { domain, depth }</c>, and run it through a
    /// <see cref="CommandApp"/>.
    /// </summary>
    public class Command : IEnumerable {
        private readonly List<string> _aliases = new List<string>();
        private readonly List<Option> _options = new List<Option>();
        private readonly List<Argument> _arguments = new List<Argument>();
        private readonly List<Command> _commands = new List<Command>();
        private readonly List<Action<CommandValidation>> _validators = new List<Action<CommandValidation>>();

        /// <summary>Creates a command.</summary>
        /// <param name="name">The name users type, for example <c>scan</c>.</param>
        /// <param name="description">One sentence for help.</param>
        public Command(string name, string? description = null) {
            if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsWhiteSpace)) { throw new ArgumentException("A command needs a name without spaces.", nameof(name)); }
            Name = name;
            Description = description;
        }

        /// <summary>The name users type.</summary>
        public string Name { get; }

        /// <summary>Other names for the command.</summary>
        public IReadOnlyList<string> Aliases => _aliases;

        /// <summary>One sentence for help.</summary>
        public string? Description { get; set; }

        /// <summary>Paragraphs shown in the command's own help, below the description.</summary>
        public IList<string> Details { get; } = new List<string>();

        /// <summary>Examples shown in the command's help.</summary>
        public IList<CommandExample> Examples { get; } = new List<CommandExample>();

        /// <summary>A heading that groups the command in its parent's help.</summary>
        public string? Group { get; set; }

        /// <summary>Whether the command is left out of help. It still runs.</summary>
        public bool Hidden { get; set; }

        /// <summary>
        /// Whether tokens the command does not recognise are collected in <see cref="ParseResult.UnmatchedTokens"/>
        /// instead of being errors, for commands that pass arguments on to another program.
        /// </summary>
        public bool AllowUnmatchedTokens { get; set; }

        /// <summary>The command this one was added to, or null for the root.</summary>
        public Command? Parent { get; private set; }

        /// <summary>The options added to this command.</summary>
        public IReadOnlyList<Option> Options => _options;

        /// <summary>The positional arguments, in order.</summary>
        public IReadOnlyList<Argument> Arguments => _arguments;

        /// <summary>The subcommands.</summary>
        public IReadOnlyList<Command> Subcommands => _commands;

        /// <summary>What runs when this command is chosen; null for a command that only groups subcommands.</summary>
        public Func<CommandContext, Task<int>>? Action { get; set; }

        /// <summary>The command and its parents, root first.</summary>
        public IReadOnlyList<Command> Path {
            get {
                var path = new List<Command>();
                for (Command? current = this; current != null; current = current.Parent) { path.Insert(0, current); }
                return path;
            }
        }

        /// <summary>The options that apply to this command: its own and the recursive options of its parents.</summary>
        public IEnumerable<Option> AvailableOptions {
            get {
                // A nearer option hides an inherited one that shares any of its names, so lookup, required checks,
                // supplied values and help all see the same set.
                var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (Option option in _options) {
                    foreach (string name in option.Names) { taken.Add(name); }
                    yield return option;
                }
                for (Command? parent = Parent; parent != null; parent = parent.Parent) {
                    foreach (Option option in parent._options) {
                        if (!option.Recursive || option.Names.Any(taken.Contains)) { continue; }
                        foreach (string name in option.Names) { taken.Add(name); }
                        yield return option;
                    }
                }
            }
        }

        /// <summary>Adds another name for the command.</summary>
        /// <param name="alias">The alias.</param>
        /// <returns>This command.</returns>
        public Command Alias(string alias) {
            if (string.IsNullOrWhiteSpace(alias) || alias.Any(char.IsWhiteSpace)) { throw new ArgumentException("An alias cannot be empty or contain spaces.", nameof(alias)); }
            Parent?.EnsureFreeCommandName(alias, this);
            _aliases.Add(alias);
            return this;
        }

        /// <summary>Adds an option.</summary>
        /// <param name="option">The option.</param>
        public void Add(Option option) {
            if (option == null) { throw new ArgumentNullException(nameof(option)); }
            foreach (string name in option.Names) {
                Option? clash = _options.FirstOrDefault(existing => existing.Names.Contains(name, StringComparer.OrdinalIgnoreCase));
                if (clash != null) { throw new ArgumentException("The command '" + Name + "' already has an option named " + name + ".", nameof(option)); }
                if (CommandApp.IsBuiltInName(name)) { throw new ArgumentException(name + " is reserved for help.", nameof(option)); }
            }
            _options.Add(option);
        }

        /// <summary>Adds a positional argument after the existing ones.</summary>
        /// <param name="argument">The argument.</param>
        public void Add(Argument argument) {
            if (argument == null) { throw new ArgumentNullException(nameof(argument)); }
            if (_arguments.Count > 0 && _arguments[_arguments.Count - 1].TakesRemaining) {
                throw new ArgumentException("'" + argument.Name + "' cannot follow '" + _arguments[_arguments.Count - 1].Name + "', which takes every remaining value.", nameof(argument));
            }
            if (argument.Required && _arguments.Any(existing => !existing.Required)) {
                throw new ArgumentException("The required argument '" + argument.Name + "' cannot follow an optional one.", nameof(argument));
            }
            if (_arguments.Any(existing => string.Equals(existing.Name, argument.Name, StringComparison.OrdinalIgnoreCase))) {
                throw new ArgumentException("The command '" + Name + "' already has an argument named " + argument.Name + ".", nameof(argument));
            }
            _arguments.Add(argument);
        }

        /// <summary>Adds a subcommand.</summary>
        /// <param name="command">The subcommand.</param>
        public void Add(Command command) {
            if (command == null) { throw new ArgumentNullException(nameof(command)); }
            if (command.Parent != null) { throw new ArgumentException("The command '" + command.Name + "' already belongs to '" + command.Parent.Name + "'.", nameof(command)); }
            if (command is CommandApp) { throw new ArgumentException("An application cannot be a subcommand.", nameof(command)); }
            for (Command? ancestor = this; ancestor != null; ancestor = ancestor.Parent) {
                if (ancestor == command) { throw new ArgumentException("The command '" + command.Name + "' cannot be added below itself.", nameof(command)); }
            }
            foreach (string name in new[] { command.Name }.Concat(command._aliases)) { EnsureFreeCommandName(name, command); }
            command.Parent = this;
            _commands.Add(command);
        }

        internal void RemoveCommand(Command command) {
            if (_commands.Remove(command)) { command.Parent = null; }
        }

        private void EnsureFreeCommandName(string name, Command command) {
            if (_commands.Any(existing => existing != command && (string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase)
                || existing._aliases.Contains(name, StringComparer.OrdinalIgnoreCase)))) {
                throw new ArgumentException("The command '" + Name + "' already has a subcommand named " + name + ".", nameof(command));
            }
        }

        /// <summary>
        /// Adds a check over the whole command line, for rules between options. It runs when every value converted and
        /// rejects the line through <see cref="CommandValidation.AddError"/>. A parent's checks also run for its subcommands.
        /// </summary>
        /// <param name="validator">The check.</param>
        /// <returns>This command.</returns>
        public Command Validate(Action<CommandValidation> validator) {
            _validators.Add(validator ?? throw new ArgumentNullException(nameof(validator)));
            return this;
        }

        internal IReadOnlyList<Action<CommandValidation>> Validators => _validators;

        /// <summary>Sets the action to a method that returns the exit code.</summary>
        /// <param name="action">The action.</param>
        /// <returns>This command.</returns>
        public Command SetAction(Func<CommandContext, int> action) {
            if (action == null) { throw new ArgumentNullException(nameof(action)); }
            Action = context => Task.FromResult(action(context));
            return this;
        }

        /// <summary>Sets the action to a method that succeeds unless it throws.</summary>
        /// <param name="action">The action.</param>
        /// <returns>This command.</returns>
        public Command SetAction(Action<CommandContext> action) {
            if (action == null) { throw new ArgumentNullException(nameof(action)); }
            Action = context => { action(context); return Task.FromResult(ExitCode.Success); };
            return this;
        }

        /// <summary>Sets the action to an asynchronous method that returns the exit code.</summary>
        /// <param name="action">The action.</param>
        /// <returns>This command.</returns>
        public Command SetAction(Func<CommandContext, Task<int>> action) {
            Action = action ?? throw new ArgumentNullException(nameof(action));
            return this;
        }

        /// <summary>Sets the action to an asynchronous method that reads the parsed line and the cancellation token.</summary>
        /// <param name="action">The action.</param>
        /// <returns>This command.</returns>
        public Command SetAction(Func<ParseResult, CancellationToken, Task<int>> action) {
            if (action == null) { throw new ArgumentNullException(nameof(action)); }
            Action = context => action(context.ParseResult, context.CancellationToken);
            return this;
        }

        /// <summary>Sets the action to an asynchronous method that succeeds unless it throws.</summary>
        /// <param name="action">The action.</param>
        /// <returns>This command.</returns>
        public Command SetAction(Func<CommandContext, Task> action) {
            if (action == null) { throw new ArgumentNullException(nameof(action)); }
            Action = async context => { await action(context).ConfigureAwait(false); return ExitCode.Success; };
            return this;
        }

        /// <summary>Finds a subcommand by name or alias.</summary>
        /// <param name="name">The name.</param>
        /// <param name="ignoreCase">Whether case is ignored.</param>
        /// <returns>The subcommand, or null.</returns>
        public Command? FindCommand(string name, bool ignoreCase = false) {
            StringComparison comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return _commands.FirstOrDefault(command => string.Equals(command.Name, name, comparison) || command._aliases.Any(alias => string.Equals(alias, name, comparison)));
        }

        /// <summary>Enumerates the options, arguments and subcommands, so the command supports collection initializers.</summary>
        /// <returns>The items.</returns>
        public IEnumerator GetEnumerator() => _options.Cast<object>().Concat(_arguments).Concat(_commands).GetEnumerator();

        /// <inheritdoc />
        public override string ToString() => string.Join(" ", Path.Select(command => command.Name));
    }

    /// <summary>An example in a command's help.</summary>
    public sealed class CommandExample {
        /// <summary>Creates an example.</summary>
        /// <param name="code">The command line, for example <c>dnscheck scan example.org --depth 3</c>.</param>
        /// <param name="title">What it does, shown above it.</param>
        public CommandExample(string code, string? title = null) {
            Code = code ?? throw new ArgumentNullException(nameof(code));
            Title = title;
        }

        /// <summary>The command line.</summary>
        public string Code { get; }

        /// <summary>What it does.</summary>
        public string? Title { get; }
    }

    /// <summary>The exit codes ConsoleMonster command-line tools share.</summary>
    public static class ExitCode {
        /// <summary>The command did what was asked.</summary>
        public const int Success = 0;

        /// <summary>The command failed while running.</summary>
        public const int Failure = 1;

        /// <summary>The command line was wrong: an unknown option, a missing or invalid value.</summary>
        public const int Usage = 2;

        /// <summary>The user cancelled with Ctrl+C (128 + SIGINT, as shells report it).</summary>
        public const int Cancelled = 130;
    }
}
