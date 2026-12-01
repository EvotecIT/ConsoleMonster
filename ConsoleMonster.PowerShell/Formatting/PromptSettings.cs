using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management.Automation;
using ConsoleMonster.Prompts;

namespace ConsoleMonster.PowerShell {
    internal static class PromptSettings {
        internal static PromptConfiguration Effective(FormattingSessionState session, Action<string> warning) {
            if (session.PromptConfiguration != null) { return session.PromptConfiguration; }
            object? stored = ConsoleSettings.Section("Prompt");
            if (stored == null) {
                if (ConsoleSettings.Section("Formatting") is IDictionary legacy
                    && (legacy.Contains("PromptLayout") || legacy.Contains("PromptSegments"))) {
                    warning("Settings file: the prompt has moved out of Formatting. Use Set-ConsolePrompt -Save to save the prompt choices.");
                }
                return new PromptConfiguration();
            }
            try {
                if (!(stored is IDictionary section)) { throw new ArgumentException("Expected a JSON object."); }
                return Parse(section);
            } catch (ArgumentException error) {
                warning("Settings file: Prompt: " + error.Message);
                return new PromptConfiguration();
            }
        }

        private static PromptConfiguration Parse(IDictionary section) {
            var defaults = new PromptConfiguration();
            return Validate(new PromptConfiguration(
                Choice(section, "Style", defaults.Style), Choice(section, "Layout", defaults.Layout),
                List(section, "Left"), List(section, "Right"), List(section, "Transient"),
                Flag(section, "Hints", defaults.Hints), Flag(section, "ShellIntegration", defaults.ShellIntegration),
                section["Segments"] is IDictionary segments ? Options(segments) : null));
        }

        internal static PromptConfiguration Validate(PromptConfiguration configuration) {
            foreach (string name in configuration.Left.Concat(configuration.Right).Concat(configuration.Transient ?? Array.Empty<string>()).Concat(configuration.Segments.Keys)) {
                if (!PromptEngine.SegmentNames.Contains(name, StringComparer.OrdinalIgnoreCase)) { throw new ArgumentException("Unknown prompt segment '" + name + "'."); }
            }
            foreach (KeyValuePair<string, PromptSegmentOptions> segment in configuration.Segments) {
                _ = CommandPatterns(segment.Key, segment.Value.Get("Commands"));
            }
            if (configuration.Segments.TryGetValue("time", out PromptSegmentOptions? time)) {
                try { new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero).ToString(time.Get("Format", "t"), CultureInfo.InvariantCulture); }
                catch (FormatException error) { throw new ArgumentException("The time segment has an invalid .NET format.", error); }
            }
            return configuration;
        }

        internal static IEnumerable<WildcardPattern> CommandPatterns(string segment, string commands) {
            if (string.IsNullOrWhiteSpace(commands)) { return Array.Empty<WildcardPattern>(); }
            var patterns = new List<WildcardPattern>();
            foreach (string entry in commands.Split(',')) {
                string text = entry.Trim();
                if (text.Length == 0) { continue; }
                try {
                    var pattern = new WildcardPattern(text, WildcardOptions.IgnoreCase);
                    _ = pattern.IsMatch(string.Empty);
                    patterns.Add(pattern);
                } catch (Exception error) when (error is WildcardPatternException || error is ArgumentException) {
                    throw new ArgumentException("The " + segment + " segment has an invalid command pattern '" + text + "'.", error);
                }
            }
            return patterns;
        }

        internal static IReadOnlyDictionary<string, PromptSegmentOptions> Options(IDictionary input) {
            var result = new Dictionary<string, PromptSegmentOptions>(StringComparer.OrdinalIgnoreCase);
            foreach (DictionaryEntry item in input) {
                if (!(item.Key is string name) || !(item.Value is IDictionary entries)) { throw new ArgumentException("Each segment option must be a named hashtable."); }
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (DictionaryEntry field in entries) {
                    if (!(field.Key is string key) || field.Value == null || field.Value is IEnumerable && !(field.Value is string)) {
                        throw new ArgumentException("Segment options must be named scalar values.");
                    }
                    values.Add(key, Convert.ToString(field.Value, CultureInfo.InvariantCulture) ?? string.Empty);
                }
                result.Add(name, new PromptSegmentOptions(values));
            }
            return result;
        }

        internal static void Save(PromptConfiguration configuration) {
            var sections = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, PromptSegmentOptions> segment in configuration.Segments) {
                var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, string> option in segment.Value.Values) {
                    values[option.Key] = option.Value;
                }
                sections[segment.Key] = values;
            }
            ConsoleSettings.SaveSection("Prompt", new Dictionary<string, object?> {
                ["Style"] = configuration.Style.ToString(), ["Layout"] = configuration.Layout.ToString(),
                ["Left"] = configuration.Left.Cast<object?>().ToList(), ["Right"] = configuration.Right.Cast<object?>().ToList(),
                ["Transient"] = configuration.Transient?.Cast<object?>().ToList(),
                ["Hints"] = configuration.Hints, ["ShellIntegration"] = configuration.ShellIntegration, ["Segments"] = sections
            });
        }

        private static T Choice<T>(IDictionary source, string key, T fallback) where T : struct {
            if (!source.Contains(key)) { return fallback; }
            if (source[key] is string name && Enum.TryParse(name, true, out T value) && Enum.IsDefined(typeof(T), value)) { return value; }
            throw new ArgumentException(key + " has an invalid value.");
        }

        private static bool Flag(IDictionary source, string key, bool fallback) {
            if (!source.Contains(key)) { return fallback; }
            return source[key] is bool value ? value : throw new ArgumentException(key + " must be true or false.");
        }

        private static string[]? List(IDictionary source, string key) {
            if (source[key] == null) { return null; }
            if (!(source[key] is IList values)) { throw new ArgumentException(key + " must be a list of segment names."); }
            var result = new string[values.Count];
            for (int i = 0; i < values.Count; i++) {
                result[i] = values[i] as string ?? throw new ArgumentException(key + " must contain only segment names.");
            }
            return result;
        }
    }
}
