using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ConsoleMonster.Commands {
    /// <summary>
    /// Reads a command line in two steps: first which command, options and positional values the tokens are, then the
    /// typed values. Supplied values (<see cref="CommandApp.ValueSource"/>) slot in between, before required options are
    /// checked.
    /// </summary>
    internal sealed class Parser {
        private readonly CommandApp _app;
        private readonly StringComparison _comparison;
        private readonly bool _asTyped;

        // asTyped reads the words without response-file expansion, as completion sees them on the command line.
        internal Parser(CommandApp app, bool asTyped = false) {
            _app = app;
            _asTyped = asTyped;
            _comparison = app.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        }

        internal sealed class Reading {
            internal Command Command = null!;
            internal readonly List<string> Tokens = new List<string>();
            internal readonly Dictionary<Option, List<string>> Options = new Dictionary<Option, List<string>>();
            internal readonly HashSet<Option> MissingValue = new HashSet<Option>();
            internal readonly List<string> Positionals = new List<string>();
            // Where each positional token stood, so unmatched tokens keep their order.
            internal readonly List<int> PositionalAt = new List<int>();
            internal readonly List<KeyValuePair<int, string>> UnmatchedAt = new List<KeyValuePair<int, string>>();
            internal readonly List<string> Unmatched = new List<string>();
            internal readonly List<ParseError> Errors = new List<ParseError>();
            internal bool Help;
            internal bool Version;
            // Whether "--" ended the options; completion then offers values, not option names.
            internal bool EndOfOptions;
            // The option whose value the last token was waiting for; completion uses it.
            internal Option? Pending;
        }

        internal ParseResult Parse(IReadOnlyList<string> arguments) {
            using (ParseText.Use(_app)) { return ParseInLanguage(arguments); }
        }

        private ParseResult ParseInLanguage(IReadOnlyList<string> arguments) {
            Reading reading = Read(arguments);
            var options = new Dictionary<Option, object?>();
            var values = new Dictionary<Argument, object?>();
            Convert(reading, options, values);

            // Both results share resolved defaults, so a value source and the action see the same default.
            var defaults = new Dictionary<object, object?>();
            if (_app.ValueSource != null && !reading.Help && !reading.Version) {
                var early = new ParseResult(_app, reading.Command, reading.Tokens, options, values, new List<ParseError>(), reading.Unmatched, false, false, defaults);
                foreach (Option option in reading.Command.AvailableOptions.ToList()) {
                    if (reading.Options.ContainsKey(option)) { continue; }
                    IReadOnlyList<string>? supplied;
                    try {
                        supplied = _app.ValueSource(early, option);
                    } catch (Exception problem) when (problem is FormatException || problem is ArgumentException || problem is IOException
                        || problem is UnauthorizedAccessException || problem is InvalidOperationException) {
                        // A source's message may quote the value; a sensitive one is never repeated.
                        reading.Errors.Add(new ParseError(option.Sensitive ? ParseText.InvalidSecret(option.Name) : problem.Message, option: option));
                        break;
                    }
                    if (supplied == null || supplied.Count == 0) { continue; }
                    ConvertOption(option, supplied.ToList(), options, reading.Errors);
                }
            }

            if (!reading.Help && !reading.Version) {
                foreach (Option option in reading.Command.AvailableOptions) {
                    if (option.Required && !options.ContainsKey(option) && !reading.MissingValue.Contains(option) && !option.HasDefaultValue) {
                        reading.Errors.Add(new ParseError(ParseText.RequiredOption(option.Name), option: option));
                    }
                }
                foreach (Argument argument in reading.Command.Arguments) {
                    if (argument.Required && !values.ContainsKey(argument) && !reading.Errors.Any(e => e.Argument == argument)) {
                        reading.Errors.Add(new ParseError(ParseText.RequiredArgument(argument.Name), argument: argument));
                    }
                }
            }

            var result = new ParseResult(_app, reading.Command, reading.Tokens, options, values, reading.Errors, reading.Unmatched, reading.Help, reading.Version, defaults);
            if (reading.Errors.Count == 0 && !reading.Help && !reading.Version) {
                foreach (Command command in reading.Command.Path) {
                    foreach (Action<CommandValidation> validator in command.Validators) {
                        var validation = new CommandValidation(result);
                        validator(validation);
                        foreach (string message in validation.Messages) { reading.Errors.Add(new ParseError(message)); }
                    }
                }
            }
            return result;
        }

        internal Reading Read(IReadOnlyList<string> arguments) {
            using (ParseText.Use(_app)) { return ReadInLanguage(arguments); }
        }

        private Reading ReadInLanguage(IReadOnlyList<string> arguments) {
            var reading = new Reading { Command = _app };
            // A completion request carries the words as typed: the last one may be an unfinished "@file".
            if (_asTyped || (_app.ShellCompletion && arguments.Count > 0 && arguments[0] == CompletionScripts.Directive)) {
                reading.Tokens.AddRange(arguments);
            } else {
                Expand(arguments, reading);
            }
            List<string> tokens = reading.Tokens;
            bool endOfOptions = false;
            int start = 0;
            if (_app.HelpCommand && tokens.Count > 0 && _app.Subcommands.Count > 0 && string.Equals(tokens[0], "help", _comparison) && _app.FindCommand("help", _app.IgnoreCase) == null) {
                reading.Help = true;
                start = 1;
            }
            for (int i = start; i < tokens.Count; i++) {
                string token = tokens[i];
                reading.Pending = null;
                if (!endOfOptions && token == "--") { endOfOptions = true; reading.EndOfOptions = true; continue; }
                if (!endOfOptions && _app.IsHelpToken(token)) { reading.Help = true; continue; }
                if (!endOfOptions && IsVersionToken(reading.Command, token)) {
                    reading.Version = true;
                    continue;
                }
                if (!endOfOptions && reading.Positionals.Count == 0) {
                    Command? sub = reading.Command.FindCommand(token, _app.IgnoreCase);
                    if (sub != null) { reading.Command = sub; continue; }
                }
                if (!endOfOptions && LooksLikeOption(token, reading.Command)) {
                    Option? option = Match(reading.Command, token, out string? attached);
                    if (option != null) {
                        TakeOption(reading, ref i, option, attached, token);
                        continue;
                    }
                    if (IsNumber(token)) { AddPositional(reading, token, i); continue; }
                    List<KeyValuePair<Option, string?>>? bundle = Bundle(reading.Command, token);
                    if (bundle != null) {
                        foreach (KeyValuePair<Option, string?> part in bundle) { TakeOption(reading, ref i, part.Key, part.Value, token); }
                    } else if (reading.Command.AllowUnmatchedTokens) {
                        reading.UnmatchedAt.Add(new KeyValuePair<int, string>(i, token));
                    } else {
                        reading.Errors.Add(new ParseError(UnknownOption(reading.Command, token), token));
                    }
                    continue;
                }
                AddPositional(reading, token, i);
            }
            return reading;
        }

        // Reads one option at tokens[i] and its value: the attached text, or the tokens after it.
        private void TakeOption(Reading reading, ref int i, Option option, string? attached, string token) {
            List<string> tokens = reading.Tokens;
            if (!reading.Options.TryGetValue(option, out List<string>? given)) {
                given = new List<string>();
                reading.Options[option] = given;
            }
            if (option.IsFlag) {
                if (attached != null) { given.Add(attached); }
                else if (i + 1 < tokens.Count && ValueConverter.ParseBool(tokens[i + 1]) != null && IsBoolLiteral(tokens[i + 1])) { given.Add(tokens[++i]); }
                else { given.Add("true"); }
                return;
            }
            // A word that reads as options, "-xv" included, is never taken as a value.
            bool next = i + 1 < tokens.Count && tokens[i + 1] != "--" && !IsOptionName(reading.Command, tokens[i + 1]) && !IsBuiltIn(reading.Command, tokens[i + 1])
                && Bundle(reading.Command, tokens[i + 1]) == null;
            if (attached != null) {
                given.Add(attached);
            } else if (option.HasImplicitValue) {
                // The value may be left out, so the next word is taken only when it is one the option accepts.
                if (next && option.TakesAsValue(tokens[i + 1], _comparison)) {
                    given.Add(tokens[++i]);
                } else {
                    if (i + 1 >= tokens.Count) { reading.Pending = option; }
                    given.Add(Option.Bare);
                }
                return;
            } else if (next) {
                given.Add(tokens[++i]);
            } else {
                if (i + 1 >= tokens.Count) { reading.Pending = option; }
                reading.MissingValue.Add(option);
                reading.Errors.Add(new ParseError(ParseText.NeedsValue(option.Name), token, option));
                return;
            }
            if (option.AllowsMultiple && option.TakesFollowingValues) {
                while (i + 1 < tokens.Count && tokens[i + 1] != "--" && !IsBuiltIn(reading.Command, tokens[i + 1])
                    && (!LooksLikeOption(tokens[i + 1], reading.Command) || IsNumber(tokens[i + 1]))
                    && reading.Command.FindCommand(tokens[i + 1], _app.IgnoreCase) == null) {
                    given.Add(tokens[++i]);
                }
                // The line ends inside the list, so the next word would be another value.
                if (i + 1 >= tokens.Count) { reading.Pending = option; }
            }
        }

        // "-xvf" is "-x -v -f" when each letter is a one-letter option. Letters up to the first option that takes a value
        // must be switches; the rest of the word is that option's value ("-ofile"), or it takes the next word.
        internal List<KeyValuePair<Option, string?>>? Bundle(Command command, string token) {
            if (token.Length < 3 || token[0] != '-' || token[1] == '-' || IsNumber(token)) { return null; }
            var parts = new List<KeyValuePair<Option, string?>>();
            for (int at = 1; at < token.Length; at++) {
                Option? option = Match(command, "-" + token[at], out _);
                if (option == null) { return null; }
                if (!option.IsFlag) {
                    parts.Add(new KeyValuePair<Option, string?>(option, at + 1 < token.Length ? token.Substring(at + 1) : null));
                    return parts;
                }
                // The last switch may still take a following true or false, as it would on its own.
                parts.Add(new KeyValuePair<Option, string?>(option, at + 1 < token.Length ? "true" : null));
            }
            return parts;
        }

        // The built-in help and version names end a value list and are never taken as an option's value.
        private bool IsBuiltIn(Command command, string token) => _app.IsHelpToken(token) || IsVersionToken(command, token);

        private bool IsVersionToken(Command command, string token) =>
            command == _app && _app.Version != null && string.Equals(token, "--version", _comparison) && Match(_app, token, out _) == null;

        private static void AddPositional(Reading reading, string token, int index) {
            reading.Positionals.Add(token);
            reading.PositionalAt.Add(index);
        }

        private static bool IsBoolLiteral(string text) {
            string lower = text.ToLowerInvariant();
            return lower == "true" || lower == "false";
        }

        private void Convert(Reading reading, Dictionary<Option, object?> options, Dictionary<Argument, object?> values) {
            foreach (KeyValuePair<Option, List<string>> pair in reading.Options) {
                if (pair.Value.Count == 0 || reading.MissingValue.Contains(pair.Key) && !pair.Key.AllowsMultiple) { continue; }
                ConvertOption(pair.Key, pair.Value, options, reading.Errors);
            }
            Command command = reading.Command;
            int position = 0;
            foreach (Argument argument in command.Arguments) {
                if (position >= reading.Positionals.Count) { break; }
                List<string> taken = argument.TakesRemaining
                    ? reading.Positionals.Skip(position).ToList()
                    : new List<string> { reading.Positionals[position] };
                position += taken.Count;
                try {
                    values[argument] = argument.Convert(taken, _comparison);
                } catch (FormatException problem) {
                    reading.Errors.Add(new ParseError(ParseText.InvalidArgument(argument.Name, problem.Message), taken[0], argument: argument));
                }
            }
            for (; position < reading.Positionals.Count; position++) {
                string extra = reading.Positionals[position];
                if (command.AllowUnmatchedTokens) {
                    reading.UnmatchedAt.Add(new KeyValuePair<int, string>(reading.PositionalAt[position], extra));
                } else if (command.Subcommands.Count > 0 && command.Arguments.Count == 0 && position == 0) {
                    reading.Errors.Add(new ParseError(UnknownCommand(command, extra), extra));
                    break;
                } else {
                    reading.Errors.Add(new ParseError(ParseText.UnexpectedArgument(extra), extra));
                }
            }
            // Unknown options and the values after them are forwarded in the order they were typed.
            reading.Unmatched.Clear();
            reading.Unmatched.AddRange(reading.UnmatchedAt.OrderBy(pair => pair.Key).Select(pair => pair.Value));
        }

        private void ConvertOption(Option option, List<string> tokens, Dictionary<Option, object?> options, List<ParseError> errors) {
            try {
                options[option] = option.Convert(tokens, _comparison);
            } catch (FormatException problem) {
                string message = option.Sensitive
                    ? ParseText.InvalidSecret(option.Name)
                    : ParseText.InvalidValue(option.Name, problem.Message);
                errors.Add(new ParseError(message, option.Sensitive ? null : tokens[tokens.Count - 1], option));
            }
        }

        // A token is read as an option when it starts with a dash (other than a lone "-", which means standard input) or
        // when it is exactly the name of an option, such as a "/x" alias.
        private bool LooksLikeOption(string token, Command command) =>
            token.Length > 1 && token[0] == '-' || IsOptionName(command, token);

        private bool IsOptionName(Command command, string token) {
            if (token.Length < 2) { return false; }
            foreach (Option option in command.AvailableOptions) {
                foreach (string name in option.Names) {
                    if (string.Equals(name, token, _comparison)) { return true; }
                    if (token.Length > name.Length && token.StartsWith(name, _comparison) && (token[name.Length] == '=' || token[name.Length] == ':')) { return true; }
                }
            }
            return false;
        }

        internal static bool IsNumber(string token) => double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

        // "--depth", "--depth=3" and "--depth:3". A command's own options win over the recursive options of its parents.
        internal Option? Match(Command command, string token, out string? attached) {
            attached = null;
            foreach (Option option in command.AvailableOptions) {
                foreach (string name in option.Names) {
                    if (string.Equals(name, token, _comparison)) { return option; }
                }
            }
            int split = -1;
            for (int i = 1; i < token.Length; i++) {
                if (token[i] == '=' || token[i] == ':') { split = i; break; }
            }
            if (split < 0) { return null; }
            string head = token.Substring(0, split);
            foreach (Option option in command.AvailableOptions) {
                foreach (string name in option.Names) {
                    if (string.Equals(name, head, _comparison)) {
                        attached = token.Substring(split + 1);
                        return option;
                    }
                }
            }
            return null;
        }

        private string UnknownOption(Command command, string token) {
            int split = token.IndexOfAny(new[] { '=', ':' }, 1);
            string name = split > 0 ? token.Substring(0, split) : token;
            string? suggestion = Suggest(name, command.AvailableOptions.Where(option => !option.Hidden).SelectMany(option => option.Names));
            return ParseText.UnknownOption(name, suggestion);
        }

        private string UnknownCommand(Command command, string token) {
            string? suggestion = Suggest(token, command.Subcommands.Where(sub => !sub.Hidden).SelectMany(sub => new[] { sub.Name }.Concat(sub.Aliases)));
            return ParseText.UnknownCommand(token, suggestion);
        }

        // The closest name within two edits, or one that the token starts.
        internal static string? Suggest(string token, IEnumerable<string> names) {
            string? best = null;
            int bestDistance = int.MaxValue;
            foreach (string name in names) {
                int distance = Distance(token.ToLowerInvariant(), name.ToLowerInvariant());
                if (distance < bestDistance) { best = name; bestDistance = distance; }
            }
            if (best == null) { return null; }
            int allowed = Math.Max(1, Math.Min(2, token.Length / 3));
            return bestDistance <= allowed ? best : null;
        }

        // Edits between two names, where swapping two neighbouring letters ("scna") counts as one.
        private static int Distance(string a, string b) {
            int[,] d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) { d[i, 0] = i; }
            for (int j = 0; j <= b.Length; j++) { d[0, j] = j; }
            for (int i = 1; i <= a.Length; i++) {
                for (int j = 1; j <= b.Length; j++) {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    d[i, j] = Math.Min(Math.Min(d[i, j - 1] + 1, d[i - 1, j] + 1), d[i - 1, j - 1] + cost);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) { d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1); }
                }
            }
            return d[a.Length, b.Length];
        }

        // "@file" reads more tokens from a file: one or more per line, quoted with " or ' when they contain spaces;
        // lines starting with # are comments. "@" alone and anything after "--" stay as written.
        private void Expand(IReadOnlyList<string> arguments, Reading reading) {
            bool endOfOptions = false;
            foreach (string argument in arguments) {
                if (argument == null) { throw new ArgumentException("The arguments cannot contain null.", nameof(arguments)); }
                if (argument == "--") { endOfOptions = true; }
                if (endOfOptions || !_app.ResponseFiles || argument.Length < 2 || argument[0] != '@') {
                    reading.Tokens.Add(argument);
                    continue;
                }
                string path = argument.Substring(1);
                try {
                    foreach (string line in File.ReadAllLines(path)) {
                        string trimmed = line.Trim();
                        if (trimmed.Length == 0 || trimmed[0] == '#') { continue; }
                        foreach (string token in SplitLine(trimmed)) {
                            // A -- in the file ends the options for the rest of the line too, so later @ tokens stay as written.
                            if (token == "--") { endOfOptions = true; }
                            reading.Tokens.Add(token);
                        }
                    }
                } catch (Exception problem) when (problem is IOException || problem is UnauthorizedAccessException || problem is ArgumentException || problem is NotSupportedException) {
                    reading.Errors.Add(new ParseError(ParseText.ResponseFile(path, problem.Message), argument));
                }
            }
        }

        // Splits on whitespace outside quotes. With escapes, a backslash keeps the next character the way a POSIX shell does
        // (inside double quotes only before \, ", $ and `); response files leave backslashes alone, so Windows paths survive.
        internal static IEnumerable<string> SplitLine(string line, bool escapes = false) {
            var token = new StringBuilder();
            char quote = '\0';
            bool any = false;
            for (int i = 0; i < line.Length; i++) {
                char c = line[i];
                if (escapes && c == '\\' && quote != '\'' && i + 1 < line.Length && (quote == '\0' || "\\\"$`".IndexOf(line[i + 1]) >= 0)) {
                    token.Append(line[++i]);
                    any = true;
                    continue;
                }
                if (quote != '\0') {
                    if (c == quote) { quote = '\0'; } else { token.Append(c); }
                    continue;
                }
                if (c == '"' || c == '\'') { quote = c; any = true; continue; }
                if (char.IsWhiteSpace(c)) {
                    if (any || token.Length > 0) { yield return token.ToString(); token.Clear(); any = false; }
                    continue;
                }
                token.Append(c);
            }
            if (any || token.Length > 0) { yield return token.ToString(); }
        }
    }

    /// <summary>Collects problems a command validator finds over the whole command line.</summary>
    public sealed class CommandValidation {
        private readonly List<string> _messages = new List<string>();

        internal CommandValidation(ParseResult result) { ParseResult = result; }

        /// <summary>The parsed line, with every value converted.</summary>
        public ParseResult ParseResult { get; }

        internal IReadOnlyList<string> Messages => _messages;

        /// <summary>Rejects the command line with a message for the person at the terminal.</summary>
        /// <param name="message">The message.</param>
        public void AddError(string message) {
            if (string.IsNullOrWhiteSpace(message)) { throw new ArgumentException("Give a message.", nameof(message)); }
            _messages.Add(message);
        }
    }
}
