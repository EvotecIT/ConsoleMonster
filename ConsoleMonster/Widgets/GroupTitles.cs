using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ConsoleMonster.Widgets {
    /// <summary>The order of group headings, shared by live tables and the PowerShell group views.</summary>
    internal static class GroupTitles {
        /// <summary>The heading of rows without a group.</summary>
        internal const string None = "(none)";

        /// <summary>Sorts headings by text, numerically when every one is a number, with <see cref="None"/> last.</summary>
        /// <param name="titles">The headings.</param>
        /// <param name="text">How text compares.</param>
        internal static List<string> Sort(List<string> titles, StringComparer text) {
            List<string> named = titles.Where(title => !string.Equals(title, None, StringComparison.Ordinal)).ToList();
            bool numeric = named.Count > 0 && named.All(title => double.TryParse(title, NumberStyles.Float, CultureInfo.InvariantCulture, out _));
            List<string> sorted = numeric
                ? named.OrderBy(title => double.Parse(title, NumberStyles.Float, CultureInfo.InvariantCulture)).ToList()
                : named.OrderBy(title => title, text).ToList();
            if (named.Count < titles.Count) { sorted.Add(None); }
            return sorted;
        }
    }
}
