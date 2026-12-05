using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ConsoleMonster.Serialization;

namespace ConsoleMonster.Prompts {
    /// <summary>A prompt theme read from another prompt tool's file, with notes on what could not be carried over.</summary>
    public sealed class PromptThemeImport {
        internal PromptThemeImport(PromptThemeFile theme, IList<string> notes) {
            Theme = theme;
            Notes = new ReadOnlyCollection<string>(notes.ToArray());
        }

        /// <summary>The resulting prompt theme.</summary>
        public PromptThemeFile Theme { get; }
        /// <summary>One line for each part of the source that was left out or approximated.</summary>
        public IReadOnlyList<string> Notes { get; }

        /// <summary>Reads an oh-my-posh JSON theme.</summary>
        /// <remarks>
        /// Segments with a ConsoleMonster equivalent keep their side, order, colours and the options that map
        /// (path style, Git counts and stash, duration threshold, time format). A trailing line that holds only literal
        /// text becomes the input marker. Tooltips become command hints. Segment text templates, conditional colours and
        /// segments without an equivalent are left out and listed in <see cref="Notes"/>.
        /// </remarks>
        /// <param name="json">The theme JSON.</param>
        /// <param name="name">The name for the resulting prompt theme.</param>
        /// <exception cref="FormatException">The JSON is invalid or has no prompt blocks.</exception>
        public static PromptThemeImport FromOhMyPosh(string json, string name) {
            if (json == null) { throw new ArgumentNullException(nameof(json)); }
            object? value = MiniJson.Read(json, preserveNumberTypes: true);
            if (!(value is IDictionary root)) { throw new FormatException("The theme must be a JSON object."); }
            return new OhMyPoshReader(root).Read(name);
        }

        /// <summary>Reads an oh-my-posh JSON theme file. The prompt theme is named after the file.</summary>
        /// <param name="path">A .json file, such as <c>theme.omp.json</c>.</param>
        public static PromptThemeImport LoadOhMyPosh(string path) {
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (name.EndsWith(".omp", StringComparison.OrdinalIgnoreCase)) { name = name.Substring(0, name.Length - 4); }
            return FromOhMyPosh(File.ReadAllText(path, new UTF8Encoding(false, true)), name.Length == 0 ? "Imported" : name);
        }

        private sealed class OhMyPoshReader {
            private static readonly Dictionary<string, string> Types = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                ["path"] = "path", ["git"] = "git", ["root"] = "admin", ["session"] = "session", ["executiontime"] = "duration",
                ["status"] = "status", ["exit"] = "status", ["time"] = "time", ["shell"] = "shell", ["dotnet"] = "dotnet",
                ["node"] = "node", ["python"] = "python", ["go"] = "go", ["rust"] = "rust", ["kubectl"] = "kubectl",
                ["az"] = "azure", ["aws"] = "aws", ["gcp"] = "gcloud", ["battery"] = "battery",
                ["java"] = "java", ["ruby"] = "ruby", ["terraform"] = "terraform", ["docker"] = "docker"
            };

            private static readonly string[] Ansi = {
                "black", "red", "green", "yellow", "blue", "magenta", "cyan", "white",
                "darkGray", "lightRed", "lightGreen", "lightYellow", "lightBlue", "lightMagenta", "lightCyan", "lightWhite"
            };

            private static readonly string[] Ignored = { "$schema", "version", "final_space", "palette", "blocks", "transient_prompt", "tooltips", "shell_integration" };

            private readonly IDictionary _root;
            private readonly Dictionary<string, object?> _palette = new Dictionary<string, object?>(StringComparer.Ordinal);
            private readonly List<string> _notes = new List<string>();
            private readonly List<string> _left = new List<string>();
            private readonly List<string> _right = new List<string>();
            private readonly Dictionary<string, Dictionary<string, string>> _options = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<PromptStyle, int> _styles = new Dictionary<PromptStyle, int>();
            private readonly SortedSet<string> _unmapped = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly SortedSet<string> _repeated = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly SortedSet<string> _unresolved = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            private bool _templates;
            private bool _conditional;
            private bool _separators;

            internal OhMyPoshReader(IDictionary root) { _root = root; }

            internal PromptThemeImport Read(string name) {
                if (_root["palette"] is IDictionary palette) {
                    foreach (DictionaryEntry entry in palette) { if (entry.Key is string key) { _palette[key] = entry.Value; } }
                }
                foreach (DictionaryEntry entry in _root) {
                    if (entry.Key is string key && !Ignored.Contains(key, StringComparer.OrdinalIgnoreCase)) { _notes.Add("Setting '" + key + "' is not read."); }
                }
                if (!(_root["blocks"] is IList blocks) || blocks.Count == 0) { throw new FormatException("The theme has no prompt blocks."); }

                PromptLayout layout = PromptLayout.Compact;
                string? marker = null;
                bool seenSegments = false;
                for (int index = 0; index < blocks.Count; index++) {
                    if (!(blocks[index] is IDictionary block)) { continue; }
                    IList segments = block["segments"] as IList ?? new object[0];
                    bool right = Equals(block["type"], "rprompt") || Equals(block["alignment"], "right");
                    if (!right && Equals(block["newline"], true) && seenSegments) {
                        // A later line: the prompt gets its own input line, and a literal glyph there is the input marker.
                        layout = PromptLayout.TwoLine;
                        string? literal = segments.Count == 1 && segments[0] is IDictionary only && Equals(only["type"], "text") ? Literal(only["template"]) : null;
                        if (literal != null) { marker = literal; continue; }
                    }
                    foreach (object? item in segments) {
                        if (item is IDictionary segment) { Segment(segment, right ? _right : _left); }
                    }
                    seenSegments |= segments.Count > 0;
                }

                List<string>? transient = null;
                if (_root["transient_prompt"] is IDictionary transientPrompt) {
                    transient = new List<string>();
                    string? literal = Literal(transientPrompt["template"]);
                    if (literal == null || literal != (marker ?? ">")) { _notes.Add("The transient prompt keeps only the input marker."); }
                }

                bool hints = false;
                if (_root["tooltips"] is IList tooltips) {
                    foreach (object? item in tooltips) {
                        if (!(item is IDictionary tooltip) || !(tooltip["type"] is string type)) { continue; }
                        if (!Types.TryGetValue(type, out string? segment)) { _unmapped.Add(type); continue; }
                        if (tooltip["tips"] is IList tips) {
                            string commands = string.Join(",", tips.OfType<string>().Select(tip => tip.Trim()).Where(tip => tip.Length > 0 && tip.IndexOf(',') < 0));
                            if (commands.Length > 0) { Option(segment, "Commands", commands); hints = true; }
                        }
                    }
                }

                if (_unmapped.Count > 0) { _notes.Add("Segments without a ConsoleMonster equivalent were left out: " + string.Join(", ", _unmapped) + "."); }
                if (_repeated.Count > 0) { _notes.Add("A segment appears once; later copies of " + string.Join(", ", _repeated) + " and their colours were left out."); }
                if (_templates) { _notes.Add("Segment text templates are not read; each segment shows its standard text."); }
                if (_conditional) { _notes.Add("Conditional colours are not read; each segment keeps its base colour."); }
                if (_separators) { _notes.Add("Custom separators and caps use the glyphs of the chosen style."); }
                if (_unresolved.Count > 0) { _notes.Add("Colours " + string.Join(", ", _unresolved) + " follow the theme instead."); }

                PromptStyle style = _styles.Count == 0 ? PromptStyle.Plain : _styles.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).First().Key;
                if (_styles.Count > 1) { _notes.Add("Mixed segment styles use " + style + " for every segment."); }
                if (marker != null && (marker.Length > PromptConfiguration.MarkerLength || marker.Any(char.IsControl))) {
                    _notes.Add("The input marker '" + marker + "' is too long; the prompt uses >.");
                    marker = null;
                }
                bool integration = !(_root["shell_integration"] is bool flag) || flag;
                var options = _options.ToDictionary(pair => pair.Key, pair => new PromptSegmentOptions(pair.Value), StringComparer.OrdinalIgnoreCase);
                var configuration = new PromptConfiguration(style, layout, _left, _right, transient, hints, integration, options, marker);
                return new PromptThemeImport(PromptThemeFile.FromConfiguration(name, configuration), _notes);
            }

            private void Segment(IDictionary segment, List<string> side) {
                string type = segment["type"] as string ?? string.Empty;
                if (!Types.TryGetValue(type, out string? name)) { _unmapped.Add(type.Length == 0 ? "(no type)" : type); return; }
                // A segment shows once, so a later copy (a second path on the right) would only overwrite the first one's colours.
                if (_left.Contains(name) || _right.Contains(name)) { _repeated.Add(type); return; }
                side.Add(name);
                PromptStyle style = (segment["style"] as string ?? "plain").ToLowerInvariant() switch {
                    "powerline" => PromptStyle.Powerline,
                    "accordion" => PromptStyle.Powerline,
                    "diamond" => PromptStyle.Diamond,
                    _ => PromptStyle.Plain
                };
                _styles[style] = _styles.TryGetValue(style, out int count) ? count + 1 : 1;
                _templates |= segment.Contains("template") || segment.Contains("templates");
                _conditional |= segment.Contains("foreground_templates") || segment.Contains("background_templates");
                _separators |= segment.Contains("powerline_symbol") || segment.Contains("leading_diamond") || segment.Contains("trailing_diamond");
                Colour(name, "Foreground", segment["foreground"]);
                if (style != PromptStyle.Plain || segment["background"] != null) { Colour(name, "Background", segment["background"]); }

                IDictionary properties = segment["options"] as IDictionary ?? segment["properties"] as IDictionary ?? new Hashtable();
                switch (name) {
                    case "path":
                        string? pathStyle = (properties["style"] as string)?.ToLowerInvariant();
                        if (pathStyle == null) { break; }
                        string mapped = pathStyle == "folder" ? "Folder" : pathStyle == "full" ? "Full" : pathStyle == "unique" ? "Unique" : "Agnoster";
                        if (mapped == "Agnoster" && !pathStyle.StartsWith("agnoster", StringComparison.Ordinal)) { _notes.Add("Path style '" + pathStyle + "' uses Agnoster."); }
                        Option(name, "Style", mapped);
                        if (Number(properties["max_width"]) is long width && width > 0) { Option(name, "MaxWidth", width.ToString(CultureInfo.InvariantCulture)); }
                        break;
                    case "git":
                        if (properties["fetch_status"] is bool counts) { Option(name, "Counts", counts ? "true" : "false"); }
                        if (properties["fetch_stash_count"] is bool stash) { Option(name, "Stash", stash ? "true" : "false"); }
                        break;
                    case "duration":
                        if (Number(properties["threshold"]) is long threshold && threshold >= 0) {
                            Option(name, "Threshold", TimeSpan.FromMilliseconds(threshold).ToString("c", CultureInfo.InvariantCulture));
                        }
                        break;
                    case "status":
                        if (properties["always_enabled"] is bool always) { Option(name, "Always", always ? "true" : "false"); }
                        break;
                    case "time":
                        if (properties["time_format"] is string layout) {
                            string? format = DotNetTime(layout);
                            if (format == null) { _notes.Add("Time format '" + layout + "' uses the culture's short time."); }
                            else { Option(name, "Format", format); }
                        }
                        break;
                }
            }

            private void Colour(string segment, string option, object? value) {
                string? colour = ResolveColour(value, 0);
                if (colour != null) { Option(segment, option, colour); }
            }

            private string? ResolveColour(object? value, int depth) {
                if (!(value is string text) || text.Trim().Length == 0) { return null; }
                text = text.Trim();
                if (text.StartsWith("p:", StringComparison.Ordinal)) {
                    if (depth < 4 && _palette.TryGetValue(text.Substring(2), out object? entry)) { return ResolveColour(entry, depth + 1); }
                    _unresolved.Add(text);
                    return null;
                }
                int index = Array.FindIndex(Ansi, name => name.Equals(text, StringComparison.OrdinalIgnoreCase));
                if (index >= 0) { return index.ToString(CultureInfo.InvariantCulture); }
                if (text[0] == '#' && (text.Length == 7 || text.Length == 4) && PromptRenderer.IsSegmentColor(text)) { return text.ToLowerInvariant(); }
                _unresolved.Add(text);
                return null;
            }

            private void Option(string segment, string key, string value) {
                if (!_options.TryGetValue(segment, out Dictionary<string, string>? values)) {
                    values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    _options.Add(segment, values);
                }
                values[key] = value;
            }

            private static long? Number(object? value) => value switch {
                long number => number,
                int number => number,
                double number when number >= 0 && number <= long.MaxValue => (long)number,
                _ => null
            };

            // Literal template text, without template actions or surrounding space; null when the template computes text.
            private static string? Literal(object? template) {
                if (!(template is string text)) { return null; }
                text = text.Trim();
                return text.Length == 0 || text.IndexOf("{{", StringComparison.Ordinal) >= 0 || text.IndexOf('<') >= 0 ? null : text;
            }

            // Converts a Go reference-time layout to a .NET format; null when part of it has no equivalent.
            internal static string? DotNetTime(string layout) {
                string[][] tokens = {
                    new[] { "Monday", "dddd" }, new[] { "January", "MMMM" }, new[] { "2006", "yyyy" }, new[] { "Mon", "ddd" },
                    new[] { "Jan", "MMM" }, new[] { "MST", null! }, new[] { "-0700", "zzz" }, new[] { "-07:00", "zzz" },
                    new[] { "15", "HH" }, new[] { "03", "hh" }, new[] { "01", "MM" }, new[] { "02", "dd" }, new[] { "_2", "%d" },
                    new[] { "04", "mm" }, new[] { "05", "ss" }, new[] { "06", "yy" }, new[] { "PM", "tt" }, new[] { "pm", "tt" },
                    new[] { "3", "%h" }, new[] { "1", "%M" }, new[] { "2", "%d" }, new[] { "4", "%m" }, new[] { "5", "%s" }
                };
                var result = new StringBuilder();
                var literal = new StringBuilder();
                for (int i = 0; i < layout.Length;) {
                    string[]? match = tokens.FirstOrDefault(token => string.CompareOrdinal(layout, i, token[0], 0, token[0].Length) == 0);
                    if (match == null) {
                        if (char.IsLetterOrDigit(layout[i]) || layout[i] == '\'' || layout[i] == '\\' || layout[i] == '"') { return null; }
                        literal.Append(layout[i++]);
                        continue;
                    }
                    if (match[1] == null) { return null; }
                    Flush();
                    // Single-letter .NET formats need a % on their own and no % inside a longer pattern.
                    result.Append(match[1]);
                    i += match[0].Length;
                }
                Flush();
                string format = result.ToString();
                if (format.Length == 0) { return null; }
                // Drop the % before single-letter tokens, but keep a % inside a quoted literal ("15%" stays HH'%').
                var plain = new StringBuilder(format.Length);
                bool quoted = false;
                foreach (char c in format) {
                    if (c == '\'') { quoted = !quoted; }
                    if (c == '%' && !quoted) { continue; }
                    plain.Append(c);
                }
                return plain.Length == 1 ? "%" + plain : plain.ToString();

                void Flush() {
                    if (literal.Length == 0) { return; }
                    result.Append('\'').Append(literal).Append('\'');
                    literal.Clear();
                }
            }
        }
    }
}
