using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Help;

namespace ConsoleMonster.Commands {
    /// <summary>Builds the help page of a command as a <see cref="HelpTopic"/>, which <see cref="Widgets.HelpView"/> draws.</summary>
    public static class CommandHelp {
        private const int InlineValuesLength = 40;

        /// <summary>The help topic for a command: usage, subcommands, arguments, options and examples.</summary>
        /// <param name="command">The command; it must belong to a <see cref="CommandApp"/>.</param>
        /// <param name="result">The line that asked for help, when there is one; <see cref="CommandApp.HelpTopicCreated"/> receives it.</param>
        /// <returns>The topic.</returns>
        public static HelpTopic CreateTopic(Command command, ParseResult? result = null) {
            if (command == null) { throw new ArgumentNullException(nameof(command)); }
            IReadOnlyList<Command> path = command.Path;
            CommandApp? app = path[0] as CommandApp;
            string program = path[0].Name;
            string name = string.Join(" ", path.Select(c => c.Name));
            var topic = new HelpTopic(name) {
                Synopsis = command.Description,
                Version = command == app ? app.Version : null,
                CommandLine = new CommandLineHelp { Program = program }
            };
            foreach (string paragraph in command.Details) { topic.Description.Add(paragraph); }

            List<Command> subcommands = command.Subcommands.Where(c => !c.Hidden).ToList();
            foreach (Command sub in subcommands) {
                string label = sub.Aliases.Count == 0 ? sub.Name : sub.Name + " (" + string.Join(", ", sub.Aliases) + ")";
                topic.CommandLine.Commands.Add(new HelpCommand(label, sub.Description ?? string.Empty, sub.Group));
            }

            var syntax = new HelpSyntax(name);
            var usage = new List<string>();
            foreach (Argument argument in command.Arguments.Where(a => !a.Hidden)) {
                string placeholder = "<" + argument.Name + ">" + (argument.TakesRemaining ? "..." : string.Empty);
                usage.Add(argument.Required ? placeholder : "[" + placeholder + "]");
                syntax.Parameters.Add(new HelpSyntaxParameter(argument.Name) { Named = false, Positional = true, Required = argument.Required });
                // Arguments get their own section, so a positional value is not listed among the options.
                // The renderer adds the localized required and default labels.
                topic.CommandLine.Values.Add(new HelpValue(placeholder, WithValues(argument.Description, argument.AllowedValues, inline: false)) {
                    Required = argument.Required,
                    Default = DefaultText(argument.DefaultText, argument.HasDefaultValue, argument.GetDefaultValue)
                });
            }
            if (topic.CommandLine.Values.Count > 0) { topic.CommandLine.ValuesHeading = "Arguments"; }

            List<Option> options = command.AvailableOptions.Where(o => !o.Hidden).ToList();
            foreach (Option option in options) {
                string placeholder = Placeholder(option);
                string names = string.Join(", ", option.Names.OrderBy(n => n.Length).ThenBy(n => n, StringComparer.Ordinal));
                syntax.Parameters.Add(new HelpSyntaxParameter(ParameterName(option.Name)) { Required = option.Required, Type = option.IsFlag ? null : placeholder });
                var parameter = new HelpParameter(ParameterName(option.Name)) {
                    Required = option.Required,
                    Type = option.IsFlag ? null : placeholder,
                    Default = option.IsFlag ? null : DefaultText(option.DefaultText, option.HasDefaultValue, option.GetDefaultValue),
                    Description = WithValues(option.Description, option.AllowedValues, inline: option.ValueName == null && Inline(option.AllowedValues)) + (option.AllowsMultiple ? " Can be repeated." : string.Empty),
                    Group = option.Group,
                    Syntax = option.IsFlag ? names : option.HasImplicitValue ? names + " [<" + placeholder + ">]" : names + " <" + placeholder + ">" + (option.AllowsMultiple ? "..." : string.Empty)
                };
                foreach (string alias in option.Aliases) { parameter.Aliases.Add(alias); }
                topic.Parameters.Add(parameter);
            }
            topic.Parameters.Add(new HelpParameter("-help") { Description = "Show help for this command.", Syntax = "-h, --help" });
            if (app != null && command == app && app.Version != null) {
                topic.Parameters.Add(new HelpParameter("-version") { Description = "Show the version.", Syntax = "--version" });
            }

            if (subcommands.Count > 0) { syntax.Parameters.Add(new HelpSyntaxParameter("command") { Named = false, Positional = true }); }
            topic.CommandLine.Usage = name + (usage.Count > 0 ? " " + string.Join(" ", usage) : string.Empty)
                + (subcommands.Count > 0 ? " [command]" : string.Empty) + " [options]";
            topic.Syntax.Add(syntax);
            foreach (CommandExample example in command.Examples) { topic.Examples.Add(new HelpExample(example.Title, example.Code)); }
            app?.HelpTopicCreated?.Invoke(topic, command, result);
            return topic;
        }

        // Help views put one dash before a parameter name, so --depth is stored as -depth and -v as v.
        private static string ParameterName(string option) => option.StartsWith("-", StringComparison.Ordinal) ? option.Substring(1) : option;

        private static string Placeholder(Option option) {
            IReadOnlyList<string>? values = option.AllowedValues;
            return option.ValueName == null && Inline(values) ? string.Join("|", values!) : option.Placeholder;
        }

        // Short lists of accepted values read best in the placeholder: --format <table|json|markdown>.
        private static bool Inline(IReadOnlyList<string>? values) => values != null && values.Count > 0 && string.Join("|", values).Length <= InlineValuesLength;

        private static string WithValues(string? description, IReadOnlyList<string>? values, bool inline) {
            string text = description ?? string.Empty;
            if (values == null || values.Count == 0 || inline) { return text; }
            return (text.Length == 0 ? string.Empty : text.TrimEnd() + " ") + "Values: " + string.Join(", ", values) + ".";
        }

        private static string? DefaultText(string? overridden, bool hasDefault, Func<object?> value) {
            if (overridden != null) { return overridden.Length == 0 ? null : overridden; }
            if (!hasDefault) { return null; }
            object? current;
            try {
                current = value();
            } catch (Exception problem) when (problem is InvalidOperationException || problem is System.IO.IOException || problem is UnauthorizedAccessException) {
                return null;
            }
            return Format(current);
        }

        internal static string? Format(object? value) {
            switch (value) {
                case null: return null;
                case string text: return text.Length == 0 ? null : text;
                case bool flag: return flag ? "true" : "false";
                case Enum named: return ValueConverter.Kebab(named.ToString());
                case TimeSpan span: return span.ToString("c", CultureInfo.InvariantCulture);
                case System.IO.FileSystemInfo path: return path.ToString();
                case System.Collections.IEnumerable list:
                    var items = new List<string>();
                    foreach (object? item in list) {
                        string? formatted = Format(item);
                        if (formatted != null) { items.Add(formatted); }
                    }
                    return items.Count == 0 ? null : string.Join(", ", items);
                case IFormattable formattable: return formattable.ToString(null, CultureInfo.InvariantCulture);
                default: return value.ToString();
            }
        }
    }
}
