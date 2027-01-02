using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ConsoleMonster.Widgets {
    /// <summary>The order of group headings, shared by live tables and the PowerShell group views.</summary>
    internal static class GroupTitles {
        /// <summary>The heading of rows without a group.</summary>
        internal const string None = "(none)";

        /// <summary>The headings to show for group keys: the written form of each, a date with all its digits where two groups would look the same, or else the key itself.</summary>
        /// <param name="keys">The keys.</param>
        /// <param name="written">The written form of the keys that have one.</param>
        internal static string[] Headings(IReadOnlyList<string> keys, IReadOnlyDictionary<string, string> written) {
            string[] shown = keys.Select(key => written.TryGetValue(key, out string? text) ? text : key).ToArray();
            shown = Distinguish(shown, i => Presenters.DatePresenter.FullText(keys[i], shown[i]) ?? shown[i]);
            return Distinguish(shown, i => keys[i]);
        }

        private static string[] Distinguish(string[] shown, Func<int, string> longer) {
            HashSet<string> repeated = new HashSet<string>(shown.GroupBy(text => text, StringComparer.Ordinal).Where(same => same.Count() > 1).Select(same => same.Key), StringComparer.Ordinal);
            return shown.Select((text, i) => repeated.Contains(text) ? longer(i) : text).ToArray();
        }

        /// <summary>Sorts headings by text, numerically when every one is a number and by time when every one is a date, with <see cref="None"/> last.</summary>
        /// <param name="titles">The headings.</param>
        /// <param name="text">How text compares.</param>
        internal static List<string> Sort(List<string> titles, StringComparer text) {
            List<string> named = titles.Where(title => !string.Equals(title, None, StringComparison.Ordinal)).ToList();
            bool numeric = named.Count > 0 && named.All(title => double.TryParse(title, NumberStyles.Float, CultureInfo.InvariantCulture, out _));
            bool dates = !numeric && named.Count > 0 && named.All(title => Presenters.DatePresenter.TryReadKey(title, out _));
            List<string> sorted = dates
                ? named.OrderBy(title => Presenters.DatePresenter.TryReadKey(title, out DateTimeOffset time) ? time : default).ToList()
                : numeric
                ? named.OrderBy(title => double.Parse(title, NumberStyles.Float, CultureInfo.InvariantCulture)).ToList()
                : named.OrderBy(title => title, text).ToList();
            if (named.Count < titles.Count) { sorted.Add(None); }
            return sorted;
        }
    }
}
