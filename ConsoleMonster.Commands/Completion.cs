using System;
using System.Collections.Generic;
using System.Linq;

namespace ConsoleMonster.Commands {
    /// <summary>One shell completion suggestion.</summary>
    public sealed class CompletionItem {
        /// <summary>Creates a suggestion.</summary>
        /// <param name="label">The text inserted.</param>
        /// <param name="detail">A short note shown beside it, where the shell shows one.</param>
        /// <param name="documentation">A longer description.</param>
        public CompletionItem(string label, string? detail = null, string? documentation = null) {
            Label = label ?? throw new ArgumentNullException(nameof(label));
            Detail = detail;
            Documentation = documentation;
        }

        /// <summary>The text inserted.</summary>
        public string Label { get; }

        /// <summary>A short note.</summary>
        public string? Detail { get; }

        /// <summary>A longer description.</summary>
        public string? Documentation { get; }

        /// <inheritdoc />
        public override string ToString() => Label;
    }

    /// <summary>What a completion source knows: the line so far and the word being completed.</summary>
    public sealed class CompletionContext {
        internal CompletionContext(ParseResult result, string word) {
            ParseResult = result;
            WordToComplete = word;
        }

        /// <summary>The words before the one being completed, parsed. It usually has errors, because the line is unfinished.</summary>
        public ParseResult ParseResult { get; }

        /// <summary>The partly typed word; empty at the start of a new word.</summary>
        public string WordToComplete { get; }
    }

    internal static class Completion {
        internal static IReadOnlyList<CompletionItem> Complete(CommandApp app, IReadOnlyList<string> arguments) {
            string word = arguments.Count == 0 ? string.Empty : arguments[arguments.Count - 1];
            List<string> before = arguments.Take(Math.Max(0, arguments.Count - 1)).ToList();
            // The suggestions follow the line as typed: an "@file" word is not read.
            var parser = new Parser(app, asTyped: true);
            Parser.Reading reading = parser.Read(before);
            ParseResult result = parser.Parse(before);
            var context = new CompletionContext(result, word);
            StringComparison comparison = StringComparison.OrdinalIgnoreCase;
            // Suggestions match in any case, but whether an option takes a word follows the parser's case rule.
            StringComparison parsing = app.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var items = new List<CompletionItem>();

            // "--format=" completes the value in the same word.
            Option? valueFor = reading.Pending;
            // Inside a list that already has values, a dash starts the next option rather than another value.
            if (valueFor != null && word.StartsWith("-", StringComparison.Ordinal) && !Parser.IsNumber(word) && reading.Options.TryGetValue(valueFor, out List<string>? given) && given.Count > 0) {
                valueFor = null;
            }
            string prefix = word;
            string lead = string.Empty;
            Option? optional = null;
            int ownValues = 0;
            if (valueFor == null && !reading.EndOfOptions && word.Length > 1 && word[0] == '-') {
                Option? attachedTo = parser.Match(reading.Command, word, out string? attached);
                if (attachedTo != null && attached != null) {
                    valueFor = attachedTo;
                    prefix = attached;
                    lead = word.Substring(0, word.Length - attached.Length);
                }
            }
            if (valueFor != null) {
                Option pending = valueFor;
                if (pending.IsFlag) { return items; }
                IEnumerable<CompletionItem> values = Values(pending.AllowedValues, pending.Completions, context);
                // A value that may be left out is only one choice for the next word: an argument or a subcommand may
                // come instead, and only words the option would take are its values.
                if (!pending.HasImplicitValue || lead.Length > 0) {
                    Add(items, values, prefix, lead, comparison);
                    return items;
                }
                Add(items, values.Where(item => pending.TakesAsValue(item.Label, parsing)), prefix, lead, comparison);
                optional = pending;
                ownValues = items.Count;
            }

            if (!reading.EndOfOptions && word.StartsWith("-", StringComparison.Ordinal)) {
                foreach (Option option in reading.Command.AvailableOptions.Where(o => !o.Hidden)) {
                    if (!option.AllowsMultiple && reading.Options.ContainsKey(option)) { continue; }
                    foreach (string name in option.Names) {
                        if (name.StartsWith(word, comparison)) { items.Add(new CompletionItem(name, option.IsFlag ? null : "<" + option.Placeholder + ">", option.Description)); }
                    }
                }
                if ("--help".StartsWith(word, comparison)) { items.Add(new CompletionItem("--help", null, "Show help for this command.")); }
                return items;
            }

            if (reading.Positionals.Count == 0 && !reading.EndOfOptions) {
                foreach (Command sub in reading.Command.Subcommands.Where(c => !c.Hidden)) {
                    if (sub.Name.StartsWith(word, comparison)) { items.Add(new CompletionItem(sub.Name, null, sub.Description)); }
                }
            }
            int index = 0;
            foreach (Argument argument in reading.Command.Arguments) {
                if (argument.TakesRemaining || index == reading.Positionals.Count) {
                    Add(items, Values(argument.AllowedValues, argument.Completions, context), word, string.Empty, comparison);
                    break;
                }
                index++;
            }
            // A word the optional value would take is never offered as an argument or a subcommand.
            if (optional != null) {
                Option taker = optional;
                for (int at = items.Count - 1; at >= ownValues; at--) {
                    if (taker.TakesAsValue(items[at].Label, parsing)) { items.RemoveAt(at); }
                }
            }
            return items;
        }

        private static IEnumerable<CompletionItem> Values(IReadOnlyList<string>? allowed, Func<CompletionContext, IEnumerable<CompletionItem>>? source, CompletionContext context) {
            IEnumerable<CompletionItem> listed = allowed == null ? Enumerable.Empty<CompletionItem>() : allowed.Select(value => new CompletionItem(value));
            return source == null ? listed : listed.Concat(source(context) ?? Enumerable.Empty<CompletionItem>());
        }

        private static void Add(List<CompletionItem> items, IEnumerable<CompletionItem> candidates, string prefix, string lead, StringComparison comparison) {
            var seen = new HashSet<string>(items.Select(item => item.Label), StringComparer.Ordinal);
            foreach (CompletionItem candidate in candidates) {
                if (!candidate.Label.StartsWith(prefix, comparison)) { continue; }
                string label = lead + candidate.Label;
                if (seen.Add(label)) { items.Add(lead.Length == 0 ? candidate : new CompletionItem(label, candidate.Detail, candidate.Documentation)); }
            }
        }
    }
}
