using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Threading;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Prompts {
    /// <summary>Whether a provider runs in the foreground or is refreshed outside the input path.</summary>
    public enum PromptSegmentKind {
        /// <summary>A provider that returns from the context without I/O.</summary>
        Immediate,
        /// <summary>A cached provider that probes outside the input path.</summary>
        Async
    }

    /// <summary>A segment provider in the shell prompt.</summary>
    public interface IPromptSegment {
        /// <summary>The segment name in the configuration.</summary>
        string Name { get; }
        /// <summary>The scheduling policy for the provider.</summary>
        PromptSegmentKind Kind { get; }
        /// <summary>Returns the value for the context, or null when the segment has nothing to show.</summary>
        PromptSegmentValue? Evaluate(PromptContext context, PromptSegmentOptions options);
    }

    /// <summary>Data for a prompt segment. The renderer owns all terminal markup.</summary>
    public sealed class PromptSegmentValue {
        /// <summary>Creates a value with an optional icon key and a safe URL.</summary>
        public PromptSegmentValue(string text, ThemeToken role, int priority = 0, string? icon = null, string? link = null) {
            Text = text ?? throw new ArgumentNullException(nameof(text));
            Role = role;
            Priority = priority;
            Icon = icon;
            Link = link;
        }
        /// <summary>The literal segment text.</summary>
        public string Text { get; }
        /// <summary>The theme role used to colour this value.</summary>
        public ThemeToken Role { get; }
        /// <summary>Higher values stay visible longer as width shrinks.</summary>
        public int Priority { get; }
        /// <summary>An optional icon key.</summary>
        public string? Icon { get; }
        /// <summary>An optional URL.</summary>
        public string? Link { get; }
    }

    /// <summary>Configuration and cancellation for a segment probe.</summary>
    public sealed class PromptSegmentOptions {
        /// <summary>Copies the provider's string options.</summary>
        public PromptSegmentOptions(IReadOnlyDictionary<string, string>? values = null) {
            var copy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (values != null) {
                foreach (KeyValuePair<string, string> pair in values) { copy.Add(pair.Key, pair.Value); }
            }
            Values = new ReadOnlyDictionary<string, string>(copy);
        }

        private PromptSegmentOptions(IReadOnlyDictionary<string, string> values, CancellationToken cancellation) {
            Values = values;
            Cancellation = cancellation;
        }

        /// <summary>The immutable named options.</summary>
        public IReadOnlyDictionary<string, string> Values { get; }
        /// <summary>The asynchronous probe's time and lifetime limit.</summary>
        public CancellationToken Cancellation { get; }
        /// <summary>Gets the specified option, or its default.</summary>
        public string Get(string name, string fallback = "") => Values.TryGetValue(name, out string? value) ? value : fallback;
        internal bool Flag(string name, bool fallback) => bool.TryParse(Get(name), out bool value) ? value : fallback;
        internal int Int(string name, int fallback, int min, int max) => int.TryParse(Get(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? Math.Max(min, Math.Min(max, value)) : fallback;
        internal PromptSegmentOptions WithCancellation(CancellationToken cancellation) => new PromptSegmentOptions(Values, cancellation);
    }
}
