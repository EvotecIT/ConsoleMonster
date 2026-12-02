using System;
using System.Collections.Generic;

namespace ConsoleMonster.Text {
    /// <summary>
    /// Shortens a set of labels that share a suffix or a prefix (host names in one domain, "dc-eu-" sites) before they are
    /// truncated, so a narrow column shows what tells the labels apart rather than the same leading characters.
    /// </summary>
    internal static class LabelAffixes {
        private const string Separators = ".-_ /\\:";

        /// <summary>
        /// Strips the longest suffix every label shares, starting at a separator (<c>.corp.example</c>), then the longest
        /// shared prefix ending at one (<c>corp-</c>), each only when the labels stay unique and none becomes empty. A label
        /// that is the suffix itself without its separator (the domain <c>corp.example</c> beside its hosts) is kept whole.
        /// </summary>
        /// <param name="labels">The labels.</param>
        /// <param name="suffix">The suffix removed, with its separator, or an empty string.</param>
        /// <returns>The shortened labels, in the same order.</returns>
        internal static IReadOnlyList<string> Shorten(IReadOnlyList<string> labels, out string suffix) {
            suffix = string.Empty;
            if (labels == null || labels.Count < 2) { return labels ?? Array.Empty<string>(); }
            List<string> current = new List<string>(labels);
            string best = string.Empty;
            foreach (string candidate in Suffixes(labels)) {
                if (candidate.Length > best.Length && SuffixFits(labels, candidate)) { best = candidate; }
            }
            if (best.Length > 0) {
                List<string> stripped = current.ConvertAll(label => label.EndsWith(best, StringComparison.OrdinalIgnoreCase) && label.Length > best.Length
                    ? label.Substring(0, label.Length - best.Length) : label);
                if (Unique(stripped)) {
                    current = stripped;
                    suffix = best;
                }
            }
            string prefix = SharedPrefix(current);
            if (prefix.Length > 0) {
                List<string> stripped = current.ConvertAll(label => label.Substring(prefix.Length));
                if (Unique(stripped)) { current = stripped; }
            }
            return current;
        }

        // Every separator-led tail of every label.
        private static IEnumerable<string> Suffixes(IReadOnlyList<string> labels) {
            foreach (string label in labels) {
                for (int i = 1; i < label.Length - 1; i++) {
                    if (Separators.IndexOf(label[i]) >= 0) { yield return label.Substring(i); }
                }
            }
        }

        // Each label ends with the suffix after some text of its own, or is the suffix without its separator; at least two
        // labels really end with it.
        private static bool SuffixFits(IReadOnlyList<string> labels, string suffix) {
            int ending = 0;
            string bare = suffix.Substring(1);
            foreach (string label in labels) {
                if (label.Length > suffix.Length && label.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) {
                    ending++;
                } else if (!string.Equals(label, bare, StringComparison.OrdinalIgnoreCase)) {
                    return false;
                }
            }
            return ending >= 2;
        }

        // The longest prefix, ending at a separator, that every label has with text after it.
        private static string SharedPrefix(List<string> labels) {
            string first = labels[0];
            string best = string.Empty;
            for (int i = 0; i < first.Length - 1; i++) {
                if (Separators.IndexOf(first[i]) < 0) { continue; }
                string prefix = first.Substring(0, i + 1);
                if (labels.TrueForAll(label => label.Length > prefix.Length && label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) {
                    best = prefix;
                }
            }
            return best;
        }

        private static bool Unique(List<string> labels) {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string label in labels) {
                if (label.Length == 0 || !seen.Add(label)) { return false; }
            }
            return true;
        }
    }
}
