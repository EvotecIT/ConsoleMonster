using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management.Automation;
using ConsoleMonster.Presenters;
using ConsoleMonster.Values;

namespace ConsoleMonster.PowerShell.Binding {
    /// <summary>Groups PowerShell objects by a property name or script block.</summary>
    internal static class GroupBinder {
        private const string NoKey = Widgets.GroupTitles.None;

        /// <summary>Groups objects in the order their keys first appear (case-insensitive keys).</summary>
        public static IReadOnlyList<KeyValuePair<string, IReadOnlyList<PSObject>>> Group(
            IReadOnlyList<PSObject> items,
            object groupBy
        ) => Group(items, groupBy, false, null);

        /// <summary>
        /// Groups objects by a property name or script block. Keys compare case-insensitively; with <paramref name="sort"/>
        /// the groups are sorted by key (numerically when every key is a number, "(none)" last) and rows keep their order
        /// inside a group, otherwise groups keep the order their keys first appear.
        /// </summary>
        /// <param name="items">The objects.</param>
        /// <param name="groupBy">A property name or a script block.</param>
        /// <param name="sort">Whether to sort the groups by key.</param>
        /// <param name="options">Shape options, or null for PowerShell defaults.</param>
        /// <returns>The groups by their heading.</returns>
        internal static IReadOnlyList<KeyValuePair<string, IReadOnlyList<PSObject>>> Group(
            IReadOnlyList<PSObject> items,
            object groupBy,
            bool sort,
            ShapeOptions? options
        ) {
            if (items == null)
                throw new ArgumentNullException(nameof(items));
            if (groupBy == null)
                throw new ArgumentNullException(nameof(groupBy));
            ShapeOptions shape = options ?? PSShaping.Options();
            List<string> keys = new List<string>();
            Dictionary<string, List<PSObject>> groups = new Dictionary<string, List<PSObject>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> headings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (PSObject item in items) {
                string key = Title(item, groupBy, shape, out string? heading) ?? NoKey;
                if (!groups.TryGetValue(key, out List<PSObject>? group)) {
                    group = new List<PSObject>();
                    groups.Add(key, group);
                    headings[key] = heading ?? key;
                    keys.Add(key);
                }
                group.Add(item);
            }
            if (sort) {
                keys = Widgets.GroupTitles.Sort(keys, StringComparer.CurrentCultureIgnoreCase);
            }
            List<KeyValuePair<string, IReadOnlyList<PSObject>>> result = new List<KeyValuePair<string, IReadOnlyList<PSObject>>>();
            string[] shown = Widgets.GroupTitles.Headings(keys, headings);
            for (int i = 0; i < keys.Count; i++)
                result.Add(new KeyValuePair<string, IReadOnlyList<PSObject>>(shown[i], groups[keys[i]].AsReadOnly()));
            return result.AsReadOnly();
        }

        /// <summary>The group key of one object, the same in every culture, or null when it has no value to group by.</summary>
        /// <param name="item">The object.</param>
        /// <param name="groupBy">A property name or a script block.</param>
        /// <param name="shape">Shape options.</param>
        /// <param name="heading">The heading, written like the cells of a column, when it differs from the key.</param>
        internal static string? Title(PSObject item, object groupBy, ShapeOptions shape, out string? heading) {
            heading = null;
            object? raw;
            try {
                raw = ValueShaper.Prepare(PropertyBinder.Evaluate(item, groupBy, shape), shape);
            } catch (Exception ex) when (!(ex is PipelineStoppedException) && !(ex is OperationCanceledException)) {
                raw = null;
            }
            if (raw == null || raw is FieldError) { return null; }
            if (raw is byte[] || !ValueShaper.IsScalar(raw)) {
                (string itemsKey, string text) = ValueShaper.KeyAndText(raw, shape);
                heading = text;
                return itemsKey.Length == 0 ? null : itemsKey;
            }
            string key = ValueShaper.KeyText(raw, shape);
            if (key.Length == 0) { return null; }
            if (raw is DateTime || raw is DateTimeOffset) { heading = DatePresenter.Text(raw); }
            else if (!(raw is Enum) && PresenterValues.TryGetNumber(raw, out _)) { heading = PresenterValues.ToText(raw, shape.ResolvedCulture); }
            return key;
        }
    }
}
