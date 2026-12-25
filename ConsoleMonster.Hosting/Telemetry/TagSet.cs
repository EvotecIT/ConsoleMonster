using System;
using System.Collections.Generic;

namespace ConsoleMonster.Hosting {
    /// <summary>
    /// The identity of a tag combination. Order does not matter. Text and value types compare by value; any other object
    /// counts as its type, so application objects are neither compared, formatted nor kept alive.
    /// </summary>
    internal static class TagSet {
        /// <summary>A measurement with more tags than this counts as "other tags".</summary>
        internal const int MaxTags = 16;

        /// <summary>A measurement with a longer text value than this counts as "other tags"; such values are not kept.</summary>
        internal const int MaxTextLength = 256;

        internal static object? Normalize(object? value) => value == null || value is string || value.GetType().IsValueType ? value : value.GetType();

        internal static bool Fits(ReadOnlySpan<KeyValuePair<string, object?>> tags) {
            if (tags.Length > MaxTags) {
                return false;
            }
            foreach (KeyValuePair<string, object?> tag in tags) {
                if (tag.Value is string text && text.Length > MaxTextLength) {
                    return false;
                }
            }
            return true;
        }

        internal static int Hash(ReadOnlySpan<KeyValuePair<string, object?>> tags) {
            int hash = tags.Length;
            foreach (KeyValuePair<string, object?> tag in tags) {
                // A sum is the same in any order.
                hash = unchecked(hash + ((tag.Key?.GetHashCode() ?? 0) * 397 ^ (Normalize(tag.Value)?.GetHashCode() ?? 0)));
            }
            return hash;
        }

        internal static bool Same(KeyValuePair<string, object?>[] kept, ReadOnlySpan<KeyValuePair<string, object?>> tags) {
            if (kept.Length != tags.Length) {
                return false;
            }
            for (int i = 0; i < kept.Length; i++) {
                // Usually the caller passes tags in the same order each time, so the same position is tried first.
                if (!SameTag(kept[i], tags[i]) && !Contains(tags, kept[i])) {
                    return false;
                }
            }
            return true;
        }

        internal static KeyValuePair<string, object?>[] Copy(ReadOnlySpan<KeyValuePair<string, object?>> tags) {
            KeyValuePair<string, object?>[] copy = new KeyValuePair<string, object?>[tags.Length];
            for (int i = 0; i < copy.Length; i++) {
                copy[i] = new KeyValuePair<string, object?>(tags[i].Key ?? string.Empty, Normalize(tags[i].Value));
            }
            return copy;
        }

        private static bool Contains(ReadOnlySpan<KeyValuePair<string, object?>> tags, KeyValuePair<string, object?> wanted) {
            foreach (KeyValuePair<string, object?> tag in tags) {
                if (SameTag(wanted, tag)) {
                    return true;
                }
            }
            return false;
        }

        private static bool SameTag(KeyValuePair<string, object?> kept, KeyValuePair<string, object?> tag) =>
            string.Equals(kept.Key, tag.Key ?? string.Empty, StringComparison.Ordinal) && Equals(kept.Value, Normalize(tag.Value));
    }
}
