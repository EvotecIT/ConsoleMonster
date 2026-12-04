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
                if (!(stored is IDictionary section)) { throw new FormatException("Expected a JSON object."); }
                return Validate(PromptThemeFile.ReadSettings(section));
            } catch (Exception error) when (error is ArgumentException || error is FormatException) {
                warning("Settings file: Prompt: " + error.Message);
                return new PromptConfiguration();
            }
        }

        internal static PromptConfiguration Validate(PromptConfiguration configuration) {
            PromptThemeFile.Validate(configuration);
            foreach (KeyValuePair<string, PromptSegmentOptions> segment in configuration.Segments) {
                _ = CommandPatterns(segment.Key, segment.Value.Get("Commands"));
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
            IDictionary<string, object?> data = PromptThemeFile.FromConfiguration("Settings", configuration).ToData();
            foreach (string header in new[] { "SchemaVersion", "Name", "Description" }) { data.Remove(header); }
            if (!data.ContainsKey("Transient")) { data["Transient"] = null; }
            ConsoleSettings.SaveSection("Prompt", new Dictionary<string, object?>(data, StringComparer.OrdinalIgnoreCase));
        }
    }
}
