using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ConsoleMonster.Serialization;

namespace ConsoleMonster.Prompts {
    /// <summary>
    /// An immutable, validated prompt theme document: a named, shareable prompt configuration. Loading never installs
    /// the prompt or changes the session.
    /// </summary>
    /// <remarks>
    /// Documents contain SchemaVersion (1), Name, an optional Description and the prompt settings: Style, Layout, Marker,
    /// Left, Right, Transient, Hints, ShellIntegration and Segments. Keys are case-insensitive. Omitted settings use the
    /// defaults; an omitted Transient disables transient prompts. Segment options are scalar values. The Background and
    /// Foreground options take a theme role (Accent, Info) or a colour (#61afef, orange1, 208); without them, segments
    /// follow the active theme.
    /// </remarks>
    public sealed class PromptThemeFile {
        private static readonly string[] Settings = { "Style", "Layout", "Marker", "Left", "Right", "Transient", "Hints", "ShellIntegration", "Segments" };

        private PromptThemeFile(string name, string? description, PromptConfiguration configuration) {
            Name = name;
            Description = description;
            Configuration = configuration;
        }

        /// <summary>The theme name.</summary>
        public string Name { get; }
        /// <summary>An optional one-line description.</summary>
        public string? Description { get; }
        /// <summary>The validated prompt configuration.</summary>
        public PromptConfiguration Configuration { get; }

        /// <summary>Validates a configuration and names it as a theme document.</summary>
        /// <param name="name">The theme name.</param>
        /// <param name="configuration">The prompt configuration.</param>
        /// <param name="description">An optional one-line description.</param>
        /// <exception cref="FormatException">The name is empty or the configuration names an unknown segment or invalid option.</exception>
        public static PromptThemeFile FromConfiguration(string name, PromptConfiguration configuration, string? description = null) {
            if (configuration == null) { throw new ArgumentNullException(nameof(configuration)); }
            Validate(configuration);
            return new PromptThemeFile(Text(name, "Name"), description == null ? null : Text(description, "Description"), configuration);
        }

        /// <summary>Returns a built-in preset as a theme document, for sharing or as a starting point.</summary>
        /// <param name="preset">A name from <see cref="PromptConfiguration.Presets"/>.</param>
        public static PromptThemeFile FromPreset(string preset) {
            PromptConfiguration configuration = PromptConfiguration.FromPreset(preset);
            string name = PromptConfiguration.Presets.First(candidate => candidate.Equals(preset.Trim(), StringComparison.OrdinalIgnoreCase));
            return FromConfiguration(name, configuration);
        }

        /// <summary>Parses JSON and validates every key, segment and option before returning.</summary>
        /// <param name="json">One JSON object. Comments, duplicate keys and trailing content are rejected.</param>
        /// <exception cref="FormatException">The JSON or prompt data is invalid.</exception>
        public static PromptThemeFile Parse(string json) {
            if (json == null) { throw new ArgumentNullException(nameof(json)); }
            object? value = MiniJson.Read(json, preserveNumberTypes: true);
            if (!(value is IDictionary data)) { throw Error("Prompt theme", "must be an object"); }
            return Import(data);
        }

        /// <summary>Reads a UTF-8 JSON prompt theme file without changing the session.</summary>
        /// <param name="path">A file-system path.</param>
        /// <exception cref="FormatException">The document is invalid.</exception>
        public static PromptThemeFile Load(string path) => Parse(File.ReadAllText(path, new UTF8Encoding(false, true)));

        /// <summary>Validates data supplied by an adapter, such as a PowerShell hashtable.</summary>
        /// <param name="data">SchemaVersion (optional, 1), Name, optional Description and the prompt settings.</param>
        /// <exception cref="FormatException">An unknown key, segment or invalid value is present.</exception>
        public static PromptThemeFile Import(IDictionary data) {
            Dictionary<string, object?> root = Map(data, "Prompt theme", new[] { "SchemaVersion", "Name", "Description" }.Concat(Settings).ToArray());
            if (root.TryGetValue("SchemaVersion", out object? version) && !(version is long number && number == 1) && !(version is int small && small == 1)) {
                throw Error("SchemaVersion", "must be 1");
            }
            string name = Text(root.TryGetValue("Name", out object? named) ? named : null, "Name");
            string? description = root.TryGetValue("Description", out object? text) && text != null ? Text(text, "Description") : null;
            return new PromptThemeFile(name, description, ReadConfiguration(root, string.Empty));
        }

        // The settings file's Prompt section holds the same settings without the document header.
        internal static PromptConfiguration ReadSettings(IDictionary section) => ReadConfiguration(Map(section, "Prompt", Settings), string.Empty);

        private static PromptConfiguration ReadConfiguration(Dictionary<string, object?> root, string prefix) {
            var defaults = new PromptConfiguration();
            PromptConfiguration configuration;
            try {
                configuration = new PromptConfiguration(
                    Choice(root, "Style", defaults.Style, prefix), Choice(root, "Layout", defaults.Layout, prefix),
                    List(root, "Left", prefix), List(root, "Right", prefix), List(root, "Transient", prefix),
                    Flag(root, "Hints", defaults.Hints, prefix), Flag(root, "ShellIntegration", defaults.ShellIntegration, prefix),
                    root.TryGetValue("Segments", out object? segments) && segments != null ? Options(segments, prefix + "Segments") : null,
                    root.TryGetValue("Marker", out object? marker) && marker != null ? marker as string ?? throw Error(prefix + "Marker", "must be text") : null);
            } catch (ArgumentException error) {
                throw new FormatException(prefix + error.Message.Split(new[] { " (Parameter" }, StringSplitOptions.None)[0], error);
            }
            Validate(configuration);
            return configuration;
        }

        /// <summary>Checks segment names, the time format and segment colours. Command patterns belong to the shell adapter.</summary>
        internal static void Validate(PromptConfiguration configuration) {
            const string prefix = "";
            foreach (string name in configuration.Left.Concat(configuration.Right).Concat(configuration.Transient ?? Array.Empty<string>()).Concat(configuration.Segments.Keys)) {
                if (!PromptEngine.SegmentNames.Contains(name, StringComparer.OrdinalIgnoreCase)) { throw new FormatException("Unknown prompt segment '" + name + "'."); }
            }
            foreach (KeyValuePair<string, PromptSegmentOptions> segment in configuration.Segments) {
                foreach (string option in new[] { "Background", "Foreground" }) {
                    string value = segment.Value.Get(option);
                    if (value.Length != 0 && !PromptRenderer.IsSegmentColor(value)) {
                        throw Error(prefix + "Segments." + segment.Key + "." + option, "must be a theme role or a colour, not '" + value + "'");
                    }
                }
            }
            if (configuration.Segments.TryGetValue("time", out PromptSegmentOptions? time)) {
                try { new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero).ToString(time.Get("Format", "t"), CultureInfo.InvariantCulture); }
                catch (FormatException error) { throw new FormatException(prefix + "Segments.time.Format is not a valid .NET date format.", error); }
            }
        }

        /// <summary>Returns a complete data-only dictionary suitable for an adapter's native serialization.</summary>
        public IDictionary<string, object?> ToData() {
            PromptConfiguration configuration = Configuration;
            var segments = new Dictionary<string, object?>();
            foreach (KeyValuePair<string, PromptSegmentOptions> segment in configuration.Segments) {
                var values = new Dictionary<string, object?>();
                foreach (KeyValuePair<string, string> option in segment.Value.Values) { values[option.Key] = option.Value; }
                segments[segment.Key] = values;
            }
            var data = new Dictionary<string, object?> { ["SchemaVersion"] = 1, ["Name"] = Name };
            if (Description != null) { data["Description"] = Description; }
            data["Style"] = configuration.Style.ToString();
            data["Layout"] = configuration.Layout.ToString();
            data["Marker"] = configuration.Marker;
            data["Left"] = configuration.Left.ToList();
            data["Right"] = configuration.Right.ToList();
            if (configuration.Transient != null) { data["Transient"] = configuration.Transient.ToList(); }
            data["Hints"] = configuration.Hints;
            data["ShellIntegration"] = configuration.ShellIntegration;
            data["Segments"] = segments;
            return data;
        }

        /// <summary>Writes complete, indented JSON.</summary>
        /// <returns>The JSON document, ending in a newline.</returns>
        public string ToJson() => MiniJson.Write(ToData()) + "\n";

        /// <summary>Writes this document as UTF-8 JSON without a byte order mark. The parent directory must already exist.</summary>
        public void Save(string path) {
            if (path == null) { throw new ArgumentNullException(nameof(path)); }
            // Write beside the target and move it into place: a reader never sees half a file, and a link at the
            // target is replaced rather than written through, so the file it points to is left alone.
            string full = Path.GetFullPath(path);
            string temporary = Path.Combine(Path.GetDirectoryName(full)!, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(temporary, ToJson(), new UTF8Encoding(false));
            try {
#if NET
                File.Move(temporary, full, overwrite: true);
#else
                if (!File.Exists(full)) {
                    File.Move(temporary, full);
                } else if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) {
                    // A link is removed, not followed; the theme it pointed to stays as it was.
                    File.Delete(full);
                    File.Move(temporary, full);
                } else {
                    // Replaces the existing document in one step, so a stop part-way leaves the old one.
                    File.Replace(temporary, full, null);
                }
#endif
            } finally {
                if (File.Exists(temporary)) { File.Delete(temporary); }
            }
        }

        private static Dictionary<string, object?> Map(object? value, string path, params string[] allowed) {
            if (!(value is IDictionary source)) { throw Error(path, "must be an object"); }
            var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (DictionaryEntry entry in source) {
                if (!(entry.Key is string key)) { throw Error(path, "has a key that is not text"); }
                string? known = allowed.Length == 0 ? key : allowed.FirstOrDefault(name => name.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (known == null) { throw Error(path + "." + key, "is not a known setting"); }
                if (result.ContainsKey(known)) { throw Error(path + "." + key, "is a duplicate key"); }
                result.Add(known, entry.Value);
            }
            return result;
        }

        private static IReadOnlyDictionary<string, PromptSegmentOptions> Options(object value, string path) {
            var result = new Dictionary<string, PromptSegmentOptions>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, object?> segment in Map(value, path)) {
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, object?> option in Map(segment.Value, path + "." + segment.Key)) {
                    values.Add(option.Key, Scalar(option.Value, path + "." + segment.Key + "." + option.Key));
                }
                result.Add(segment.Key, new PromptSegmentOptions(values));
            }
            return result;
        }

        private static string Scalar(object? value, string path) {
            switch (value) {
                case string text: return text;
                case bool flag: return flag ? "true" : "false";
                case null: throw Error(path, "needs a value");
                case IEnumerable _: throw Error(path, "must be a single value");
                default:
                    if (value is IFormattable formattable) { return formattable.ToString(null, CultureInfo.InvariantCulture); }
                    throw Error(path, "must be a single value");
            }
        }

        private static T Choice<T>(Dictionary<string, object?> source, string key, T fallback, string prefix) where T : struct {
            if (!source.TryGetValue(key, out object? value) || value == null) { return fallback; }
            if (value is string name && !name.Trim().All(char.IsDigit) && Enum.TryParse(name, true, out T parsed) && Enum.IsDefined(typeof(T), parsed)) { return parsed; }
            throw Error(prefix + key, "has an invalid value; use " + string.Join(" or ", Enum.GetNames(typeof(T))));
        }

        private static bool Flag(Dictionary<string, object?> source, string key, bool fallback, string prefix) {
            if (!source.TryGetValue(key, out object? value) || value == null) { return fallback; }
            return value is bool flag ? flag : throw Error(prefix + key, "must be true or false");
        }

        private static string[]? List(Dictionary<string, object?> source, string key, string prefix) {
            if (!source.TryGetValue(key, out object? value) || value == null) { return null; }
            if (value is string || !(value is IList values)) { throw Error(prefix + key, "must be a list of segment names"); }
            var result = new string[values.Count];
            for (int i = 0; i < values.Count; i++) {
                result[i] = values[i] as string ?? throw Error(prefix + key, "must contain only segment names");
            }
            return result;
        }

        private static string Text(object? value, string path) {
            if (!(value is string text) || text.Trim().Length == 0) { throw Error(path, "must be non-empty text"); }
            if (text.Any(char.IsControl)) { throw Error(path, "cannot contain control characters"); }
            return text.Trim();
        }

        private static FormatException Error(string path, string message) => new FormatException(path + " " + message + ".");
    }
}
