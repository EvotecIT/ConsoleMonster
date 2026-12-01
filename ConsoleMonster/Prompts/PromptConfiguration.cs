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
            bool hints = false, bool shellIntegration = true, IReadOnlyDictionary<string, PromptSegmentOptions>? segments = null) {
            if (!Enum.IsDefined(typeof(PromptStyle), style)) { throw new ArgumentOutOfRangeException(nameof(style)); }
            if (!Enum.IsDefined(typeof(PromptLayout), layout)) { throw new ArgumentOutOfRangeException(nameof(layout)); }
            Style = style;
            Layout = layout;
            Left = Copy(left ?? DefaultLeft);
            Right = Copy(right ?? Array.Empty<string>());
            Transient = transient == null ? null : Copy(transient);
            Hints = hints;
            ShellIntegration = shellIntegration;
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

        internal PromptSegmentOptions Options(string name) => Segments.TryGetValue(name, out PromptSegmentOptions? options) ? options : DefaultOptions;

        /// <summary>The available built-in prompt presets.</summary>
        public static IReadOnlyList<string> Presets { get; } = Array.AsReadOnly(new[] { "Plain", "Powerline", "Diamond" });

        /// <summary>Starts a configuration from a built-in preset.</summary>
        public static PromptConfiguration FromPreset(string name) {
            if (!Enum.TryParse(name, true, out PromptStyle style) || !Presets.Contains(name, StringComparer.OrdinalIgnoreCase)) {
                throw new ArgumentException("Unknown prompt preset '" + name + "'.", nameof(name));
            }
            return style == PromptStyle.Plain ? new PromptConfiguration()
                : new PromptConfiguration(style, PromptLayout.TwoLine, DefaultLeft.Take(6), new[] { "status", "duration", "time" });
        }

        private static IReadOnlyList<string> Copy(IEnumerable<string> names) => Array.AsReadOnly(names
            .Select(name => string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("A segment needs a name.") : name.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
    }
}
