using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ConsoleMonster.Prompts {
    /// <summary>Placement of the shell prompt's input marker.</summary>
    public enum PromptLayout {
        /// <summary>The prompt and input share one line.</summary>
        Compact,
        /// <summary>Input starts on its own line.</summary>
        TwoLine
    }

    /// <summary>Presentation of shell prompt segments.</summary>
    public enum PromptStyle {
        /// <summary>Spaced text segments.</summary>
        Plain,
        /// <summary>Adjacent solid segments with triangular separators.</summary>
        Powerline,
        /// <summary>Segments with rounded caps.</summary>
        Diamond
    }

    /// <summary>Immutable configuration shared by the shell host and preview.</summary>
    public sealed class PromptConfiguration {
        private static readonly string[] DefaultLeft = { "admin", "session", "path", "git", "jobs", "debug", "status", "duration" };
        private static readonly PromptSegmentOptions DefaultOptions = new PromptSegmentOptions();

        /// <summary>Copies the selected segments and presentation settings. A null transient list disables rewrites.</summary>
        public PromptConfiguration(PromptStyle style = PromptStyle.Plain, PromptLayout layout = PromptLayout.Compact,
            IEnumerable<string>? left = null, IEnumerable<string>? right = null, IEnumerable<string>? transient = null,
            bool hints = false, bool shellIntegration = true, IReadOnlyDictionary<string, PromptSegmentOptions>? segments = null)
            : this(style, layout, left, right, transient, hints, shellIntegration, segments, null) {
        }

        /// <summary>Copies the selected segments, presentation settings and input marker. A null transient list disables rewrites.</summary>
        /// <param name="style">The segment presentation.</param>
        /// <param name="layout">Whether input shares the first line.</param>
        /// <param name="left">Segments at the start of the prompt, or null for the defaults.</param>
        /// <param name="right">Segments aligned to the far edge, or null for none.</param>
        /// <param name="transient">Segments kept in scrollback, or null to disable transient prompts.</param>
        /// <param name="hints">Whether command hints may appear while typing.</param>
        /// <param name="shellIntegration">Whether supported terminals receive prompt and directory marks.</param>
        /// <param name="segments">Options for individual segments.</param>
        /// <param name="marker">The input marker, at most eight characters without control characters, or null for <c>&gt;</c>.
        /// Terminals that cannot draw it show <c>&gt;</c>.</param>
        public PromptConfiguration(PromptStyle style, PromptLayout layout, IEnumerable<string>? left, IEnumerable<string>? right,
            IEnumerable<string>? transient, bool hints, bool shellIntegration, IReadOnlyDictionary<string, PromptSegmentOptions>? segments,
            string? marker) {
            if (!Enum.IsDefined(typeof(PromptStyle), style)) { throw new ArgumentOutOfRangeException(nameof(style)); }
            if (!Enum.IsDefined(typeof(PromptLayout), layout)) { throw new ArgumentOutOfRangeException(nameof(layout)); }
            Style = style;
            Layout = layout;
            Left = Copy(left ?? DefaultLeft);
            Right = Copy(right ?? Array.Empty<string>());
            Transient = transient == null ? null : Copy(transient);
            Hints = hints;
            ShellIntegration = shellIntegration;
            Marker = CheckMarker(marker);
            var options = new Dictionary<string, PromptSegmentOptions>(StringComparer.OrdinalIgnoreCase);
            if (segments != null) {
                foreach (KeyValuePair<string, PromptSegmentOptions> pair in segments) { options.Add(pair.Key, pair.Value); }
            }
            Segments = new ReadOnlyDictionary<string, PromptSegmentOptions>(options);
        }

        /// <summary>The configured segment style.</summary>
        public PromptStyle Style { get; }
        /// <summary>Whether the input starts on the same line.</summary>
        public PromptLayout Layout { get; }
        /// <summary>Segment names at the start of the prompt.</summary>
        public IReadOnlyList<string> Left { get; }
        /// <summary>Segment names aligned to the far edge.</summary>
        public IReadOnlyList<string> Right { get; }
        /// <summary>Segments retained in scrollback, or null when transient prompts are disabled.</summary>
        public IReadOnlyList<string>? Transient { get; }
        /// <summary>Whether the editor may show command hints.</summary>
        public bool Hints { get; }
        /// <summary>Whether a supported terminal receives prompt and directory marks.</summary>
        public bool ShellIntegration { get; }
        /// <summary>Overrides for individual segments.</summary>
        public IReadOnlyDictionary<string, PromptSegmentOptions> Segments { get; }
        /// <summary>The input marker. Terminals that cannot draw it show <c>&gt;</c>.</summary>
        public string Marker { get; }

        internal PromptSegmentOptions Options(string name) => Segments.TryGetValue(name, out PromptSegmentOptions? options) ? options : DefaultOptions;

        /// <summary>The available built-in prompt presets. Every preset takes its colours from the active theme.</summary>
        public static IReadOnlyList<string> Presets { get; } = Array.AsReadOnly(new[] {
            "Plain", "Powerline", "Diamond", "Minimal", "Focus", "Timeline", "Developer", "Cloud"
        });

        /// <summary>Starts a configuration from a built-in preset.</summary>
        public static PromptConfiguration FromPreset(string name) {
            string? match = name == null ? null : Presets.FirstOrDefault(preset => preset.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
            string[] right = { "status", "duration", "time" };
            switch (match) {
                case "Plain": return new PromptConfiguration();
                case "Powerline": return new PromptConfiguration(PromptStyle.Powerline, PromptLayout.TwoLine, DefaultLeft.Take(6), right);
                case "Diamond": return new PromptConfiguration(PromptStyle.Diamond, PromptLayout.TwoLine, DefaultLeft.Take(6), right);
                // Only what changes from folder to folder; scrollback keeps the marker alone.
                case "Minimal": return new PromptConfiguration(PromptStyle.Plain, PromptLayout.Compact, new[] { "path", "git" }, null,
                    Array.Empty<string>(), false, true, Folder, "\u276f");
                // The location stays on the left and everything about the last command moves to the far edge.
                case "Focus": return new PromptConfiguration(PromptStyle.Plain, PromptLayout.TwoLine, new[] { "admin", "session", "path", "git" },
                    new[] { "jobs", "debug", "status", "duration" }, Array.Empty<string>(), false, true, null, "\u276f");
                // A clock at the start of every line, kept in scrollback so earlier commands can be timed.
                case "Timeline": return new PromptConfiguration(PromptStyle.Powerline, PromptLayout.TwoLine, new[] { "time", "path", "git" },
                    new[] { "status", "duration" }, new[] { "time" }, false, true, Folder, null);
                // Toolchains appear in project folders, and as hints when their command is typed.
                case "Developer": return new PromptConfiguration(PromptStyle.Powerline, PromptLayout.TwoLine,
                    new[] { "admin", "path", "git", "dotnet", "node", "python", "go", "rust", "java", "ruby", "terraform" }, right, Array.Empty<string>(), true, true, null, null);
                // The Kubernetes and Azure contexts lead the line so a narrow terminal drops Git before them;
                // AWS and Google Cloud appear as hints while their commands are typed.
                case "Cloud": return new PromptConfiguration(PromptStyle.Diamond, PromptLayout.TwoLine, new[] { "admin", "kubectl", "azure", "path" },
                    new[] { "git", "status", "duration" }, Array.Empty<string>(), true, true, null, null);
                default: throw new ArgumentException("Unknown prompt preset '" + name + "'.", nameof(name));
            }
        }

        private static readonly IReadOnlyDictionary<string, PromptSegmentOptions> Folder = new Dictionary<string, PromptSegmentOptions> {
            ["path"] = new PromptSegmentOptions(new Dictionary<string, string> { ["Style"] = "Folder" })
        };

        internal const int MarkerLength = 8;

        private static string CheckMarker(string? marker) {
            if (marker == null) { return ">"; }
            string trimmed = marker.Trim();
            if (trimmed.Length == 0 || trimmed.Length > MarkerLength) {
                throw new ArgumentException("The input marker needs one to " + MarkerLength + " characters.", nameof(marker));
            }
            if (trimmed.Any(character => char.IsControl(character) || character == '\u2028' || character == '\u2029'
                || (character >= '\u202a' && character <= '\u202e') || (character >= '\u2066' && character <= '\u2069'))) {
                throw new ArgumentException("The input marker cannot contain control or direction characters.", nameof(marker));
            }
            return trimmed;
        }

        private static IReadOnlyList<string> Copy(IEnumerable<string> names) => Array.AsReadOnly(names
            .Select(name => string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("A segment needs a name.") : name.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
    }
}
