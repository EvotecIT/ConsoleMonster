using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Data;
using ConsoleMonster.Text;

namespace ConsoleMonster.Changes {
    /// <summary>
    /// Compares objects and collections: objects are matched by key, then compared property by property (nested objects
    /// by path), giving added, removed and changed objects with counts. Show the result with <see cref="ChangeView"/> or
    /// ask before acting with <see cref="ChangePreview"/>.
    /// </summary>
    public static partial class ObjectDiff {
        private static readonly string[] DefaultKeys = { "Id", "Key", "Name", "FullName", "DistinguishedName", "SamAccountName", "DisplayName", "Path" };
        private static readonly IMemberSource Reflection = new ReflectionMemberSource();
        private static readonly IMemberSource Dictionaries = new DictionaryMemberSource();

        /// <summary>Compares two values: two collections item by item (matched by key), anything else as one object.</summary>
        /// <param name="before">The old value.</param>
        /// <param name="after">The new value.</param>
        /// <param name="options">Options, or null.</param>
        /// <returns>The change set.</returns>
        public static ChangeSet Compare(object? before, object? after, DiffOptions? options = null) {
            if (IsCollection(before) || IsCollection(after)) {
                return Compare(Items(before), Items(after), options);
            }
            options ??= new DiffOptions();
            options.Reset();
            return WithNotCompared(CompareOne(before, after, options), options);
        }

        private static ChangeSet WithNotCompared(ChangeSet set, DiffOptions options) {
            set.NotCompared = options.NotCompared.ToArray();
            return set;
        }

        private static ChangeSet CompareOne(object? before, object? after, DiffOptions options) {
            if (before == null && after == null) {
                return new ChangeSet(new ObjectChange[0]);
            }
            string key = before != null ? KeyOf(before, options, 0) : KeyOf(after!, options, 0);
            if (before == null) {
                return new ChangeSet(new[] { Described(new ObjectChange(ChangeKind.Added, key, null, after), after!, options) });
            }
            if (after == null) {
                return new ChangeSet(new[] { Described(new ObjectChange(ChangeKind.Removed, key, before, null), before, options) });
            }
            IReadOnlyList<PropertyChange> properties = CompareObjectsCore(before, after, options);
            ObjectChange change = new ObjectChange(properties.Any(p => !p.IsCaseOnly) ? ChangeKind.Changed : ChangeKind.Unchanged, key, before, after, properties);
            return new ChangeSet(change.Kind == ChangeKind.Unchanged && properties.Count == 0 && !options.IncludeUnchanged ? new ObjectChange[0] : new[] { change }, change.Kind == ChangeKind.Unchanged ? 1 : 0);
        }

        /// <summary>Compares two collections: items are matched by key and compared property by property.</summary>
        /// <param name="before">The old items.</param>
        /// <param name="after">The new items.</param>
        /// <param name="options">Options, or null.</param>
        /// <returns>The change set.</returns>
        public static ChangeSet Compare(IEnumerable<object?> before, IEnumerable<object?> after, DiffOptions? options = null) {
            options ??= new DiffOptions();
            options.Reset();
            return WithNotCompared(CompareMany(before, after, options), options);
        }

        private static ChangeSet CompareMany(IEnumerable<object?> before, IEnumerable<object?> after, DiffOptions options) {
            List<object> oldItems = (before ?? new object?[0]).Where(item => item != null).Select(item => item!).ToList();
            List<object> newItems = (after ?? new object?[0]).Where(item => item != null).Select(item => item!).ToList();
            Dictionary<string, Queue<object>> oldByKey = new Dictionary<string, Queue<object>>(options.CaseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < oldItems.Count; i++) {
                string key = KeyOf(oldItems[i], options, i);
                if (!oldByKey.TryGetValue(key, out Queue<object>? queue)) {
                    oldByKey[key] = queue = new Queue<object>();
                }
                queue.Enqueue(oldItems[i]);
            }
            List<ObjectChange> added = new List<ObjectChange>();
            List<ObjectChange> changed = new List<ObjectChange>();
            List<ObjectChange> unchanged = new List<ObjectChange>();
            int same = 0;
            for (int i = 0; i < newItems.Count; i++) {
                string key = KeyOf(newItems[i], options, i);
                if (oldByKey.TryGetValue(key, out Queue<object>? queue) && queue.Count > 0) {
                    object old = queue.Dequeue();
                    IReadOnlyList<PropertyChange> properties = CompareObjectsCore(old, newItems[i], options);
                    if (properties.Any(p => !p.IsCaseOnly)) {
                        changed.Add(new ObjectChange(ChangeKind.Changed, key, old, newItems[i], properties));
                    } else {
                        same++;
                        if (options.IncludeUnchanged || properties.Count > 0) {
                            unchanged.Add(new ObjectChange(ChangeKind.Unchanged, key, old, newItems[i], properties));
                        }
                    }
                } else {
                    added.Add(Described(new ObjectChange(ChangeKind.Added, key, null, newItems[i]), newItems[i], options));
                }
            }
            List<ObjectChange> removed = new List<ObjectChange>();
            foreach (KeyValuePair<string, Queue<object>> left in oldByKey) {
                foreach (object old in left.Value) {
                    removed.Add(Described(new ObjectChange(ChangeKind.Removed, left.Key, old, null), old, options));
                }
            }
            List<ObjectChange> all = new List<ObjectChange>();
            all.AddRange(removed);
            all.AddRange(changed);
            all.AddRange(added);
            all.AddRange(unchanged);
            return new ChangeSet(all, same);
        }

        // A comparison another tool already decided (PowerShell's Compare-Object): each value is only in the old set
        // (Removed), only in the new set (Added) or in both (Unchanged). Keys and descriptions follow Compare.
        internal static ChangeSet FromSides(IEnumerable<KeyValuePair<ChangeKind, object>> sides, DiffOptions options) {
            options.Budget = new Values.ShapeBudget(options.TimeBudget, int.MaxValue);
            options.Shape = null;
            List<ObjectChange> removed = new List<ObjectChange>();
            List<ObjectChange> added = new List<ObjectChange>();
            List<ObjectChange> unchanged = new List<ObjectChange>();
            int index = 0;
            foreach (KeyValuePair<ChangeKind, object> side in sides) {
                object value = side.Value;
                string key = KeyOf(value, options, index++);
                switch (side.Key) {
                    case ChangeKind.Removed:
                        removed.Add(Described(new ObjectChange(ChangeKind.Removed, key, value, null), value, options));
                        break;
                    case ChangeKind.Added:
                        added.Add(Described(new ObjectChange(ChangeKind.Added, key, null, value), value, options));
                        break;
                    default:
                        unchanged.Add(new ObjectChange(ChangeKind.Unchanged, key, value, value));
                        break;
                }
            }
            List<ObjectChange> all = new List<ObjectChange>(removed);
            all.AddRange(added);
            all.AddRange(unchanged);
            return new ChangeSet(all);
        }

        /// <summary>The changed properties of two objects (nested objects by path, up to <see cref="DiffOptions.Depth"/>).</summary>
        /// <param name="before">The old object.</param>
        /// <param name="after">The new object.</param>
        /// <param name="options">Options, or null.</param>
        /// <returns>The changes.</returns>
        public static IReadOnlyList<PropertyChange> CompareObjects(object? before, object? after, DiffOptions? options = null) {
            options ??= new DiffOptions();
            options.Reset();
            return CompareObjectsCore(before, after, options);
        }

        private static IReadOnlyList<PropertyChange> CompareObjectsCore(object? before, object? after, DiffOptions options) {
            List<PropertyChange> changes = new List<PropertyChange>();
            CompareInto(changes, string.Empty, before, after, options, 0);
            return changes;
        }

        /// <summary>A value as display text: null as empty, collections as <c>{a, b}</c>.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The text.</returns>
        public static string Text(object? value) {
            if (value == null) {
                return string.Empty;
            }
            if (value is string text) {
                return text;
            }
            if (value is IEnumerable sequence && !(value is IDictionary)) {
                List<string> parts = new List<string>();
                foreach (object? item in sequence) {
                    parts.Add(Text(item));
                }
                return "{" + string.Join(", ", parts) + "}";
            }
            if (value is System.Security.SecureString || value is byte[]) {
                return Values.ValueShaper.ScalarText(value);
            }
            if (string.Equals(value.GetType().FullName, "System.Management.Automation.PSObject", StringComparison.Ordinal)) {
                // A host wrapper (a PowerShell object) knows its own text (@{Name=...}); reflection would only find the wrapper.
                return Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty;
            }
            if (!ObjectInspector.IsScalarValue(value)) {
                // A nested record past the comparison depth: its title (pwsh (90836)), not its .NET type name.
                return Values.ValueShaper.Title(value);
            }
            // Dates read as they do in tables and records (yyyy-MM-dd HH:mm, with a mark when it is not local time).
            return Presenters.DatePresenter.Text(value) ?? Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty;
        }

        /// <summary>
        /// A value as display text next to the value it is compared with: when two different dates would read the same (they
        /// differ below a minute), the seconds are shown, so a change never looks like no change.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <param name="other">The value on the other side.</param>
        /// <returns>The text.</returns>
        public static string PairText(object? value, object? other) => PairText(value, other, Localization.WidgetLabels.Current);

        internal static string PairText(object? value, object? other, Localization.WidgetLabels labels) {
            string? marker = Values.ValueDisplay.ComparisonMarker(value, labels);
            if (marker != null) return marker;
            string text = Text(value);
            if ((value is DateTime || value is DateTimeOffset) && (other is DateTime || other is DateTimeOffset) && !Equals(value, other) && Text(other) == text) {
                string precise = Presenters.DatePresenter.Text(value, null, true) ?? text;
                if (precise == Presenters.DatePresenter.Text(other, null, true)) {
                    precise = Presenters.DatePresenter.ExactText(value) ?? precise;
                }
                return precise;
            }
            return text;
        }

        private static void CompareInto(List<PropertyChange> changes, string path, object? before, object? after, DiffOptions options, int depth, bool hasBefore = true, bool hasAfter = true, bool normalize = true) {
            before = before == null ? null : options.Unwrap?.Invoke(before) ?? before;
            after = after == null ? null : options.Unwrap?.Invoke(after) ?? after;
            if (before is Values.BudgetExceeded || after is Values.BudgetExceeded) {
                // A member that stopped being read (its getter kept stalling) is not compared: neither changed nor the same.
                // The change set lists it, so the view can say so.
                options.Skip(path.Length == 0 ? "(value)" : path);
                return;
            }
            string label = path.Length == 0 ? "(value)" : path;
            if (options.Deep != null && !options.Deep.TryEnter(depth)) { return; }
            if ((!hasBefore || !hasAfter) &&
                (options.Normalize.ContainsKey(label) || depth >= options.Depth || IsCollection(before) ||
                    IsCollection(after) || IsLeaf(before) && IsLeaf(after))) {
                changes.Add(new PropertyChange(label, before, after, hasBefore, hasAfter));
                return;
            }
            if (normalize && options.Normalize.TryGetValue(label, out Func<object?, object?>? normalizer)) {
                var normalized = new List<PropertyChange>();
                CompareInto(normalized, path, normalizer(before), normalizer(after), options, depth, hasBefore, hasAfter, normalize: false);
                if (normalized.Count > 0) {
                    changes.Add(new PropertyChange(label, before, after, hasBefore, hasAfter, isCaseOnly: normalized.All(p => p.IsCaseOnly)));
                }
                return;
            }
            if (options.Deep == null && depth >= options.Depth && !IsLeaf(before) && !IsLeaf(after)) {
                CompareBelowDepth(changes, label, path, before!, after!, options, depth);
                return;
            }
            if (IsLeaf(before) && IsLeaf(after) || options.Deep == null && depth >= options.Depth) {
                bool equal = ValuesEqual(before, after, options.CaseSensitive);
                bool caseOnly = equal && !options.CaseSensitive && !ValuesEqual(before, after, true);
                if (!equal || caseOnly) {
                    changes.Add(new PropertyChange(label, before, after, isCaseOnly: caseOnly));
                }
                return;
            }
            if (IsCollection(before) || IsCollection(after)) {
                var items = new List<PropertyChange>();
                int skips = options.Skips;
                int listed = options.NotCompared.Count;
                bool equal = CollectionsEqual(before, after, options, depth, items);
                if (options.Skips > skips) {
                    // Items have no path of their own, so what was skipped in them is listed as the collection.
                    options.NotCompared.RemoveRange(listed, options.NotCompared.Count - listed);
                    if (equal) { options.Skip(label); }
                }
                if (!equal || items.Count > 0) {
                    changes.Add(new PropertyChange(label, before, after, isCaseOnly: equal));
                }
                return;
            }
            Dictionary<string, object?> oldMembers = Members(before, options);
            Dictionary<string, object?> newMembers = Members(after, options);
            List<string> names = new List<string>(oldMembers.Keys);
            foreach (string name in newMembers.Keys) {
                if (!oldMembers.ContainsKey(name)) {
                    names.Add(name);
                }
            }
            if (names.Count == 0 && (!hasBefore || !hasAfter)) {
                changes.Add(new PropertyChange(label, before, after, hasBefore, hasAfter));
                return;
            }
            if (names.Count == 0) {
                CompareWithoutMembers(changes, label, before, after, options);
                return;
            }
            foreach (string name in names) {
                if (options.Deep != null && changes.Any(p => !p.IsCaseOnly)) { return; }
                string child = path.Length == 0 ? name : path + "." + name;
                if (depth == 0 && options.Properties.Count > 0 && !options.Properties.Any(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase))) {
                    continue;
                }
                if (Ignored(child, name, options)) {
                    continue;
                }
                bool oldPresent = oldMembers.TryGetValue(name, out object? oldValue);
                bool newPresent = newMembers.TryGetValue(name, out object? newValue);
                CompareInto(changes, child, oldValue, newValue, options, depth + 1, oldPresent, newPresent);
            }
        }

        // Two objects at the depth limit: the nested values are still compared, as one property and within a bound, so equal
        // objects are no change. What the bound leaves out is listed as not compared.
        private static void CompareBelowDepth(List<PropertyChange> changes, string label, string path, object before, object after, DiffOptions options, int depth) {
            if (ReferenceEquals(before, after)) { return; }
            var nested = new List<PropertyChange>();
            DeepComparison deep = options.StartDeep(depth);
            try {
                CompareInto(nested, path, before, after, options, depth, normalize: false);
            } finally {
                options.EndDeep();
            }
            if (nested.Count > 0) {
                changes.Add(new PropertyChange(label, before, after, isCaseOnly: nested.All(p => p.IsCaseOnly)));
            }
            if (deep.Incomplete && nested.All(p => p.IsCaseOnly)) { options.Skip(label); }
        }

        // Objects that show nothing to compare member by member: their own equality decides, and where that only means "the
        // same instance" the value is listed as not compared.
        private static void CompareWithoutMembers(List<PropertyChange> changes, string label, object? before, object? after, DiffOptions options) {
            if (before == null || after == null) {
                changes.Add(new PropertyChange(label, before, after));
                return;
            }
            bool emptyBefore = IsEmptyRecord(before);
            bool emptyAfter = IsEmptyRecord(after);
            if (emptyBefore && emptyAfter || before.Equals(after)) { return; }
            if (before.GetType() != after.GetType() || before is ValueType) {
                changes.Add(new PropertyChange(label, before, after));
            } else {
                options.Skip(label);
            }
        }

        private static bool IsEmptyRecord(object value) => value is IDictionary || value.GetType() == typeof(object)
            || Values.ValueShaper.FindStructuralAdapter(value) != null
            || value.GetType().FullName is "System.Management.Automation.PSCustomObject" or "System.Management.Automation.PSObject" or "System.Text.Json.JsonElement";

        // An added or removed object's compared simple properties (not its key, not empty) with the value on its side, and
        // the short summary of the first few.
        private static ObjectChange Described(ObjectChange change, object value, DiffOptions options) {
            if (IsLeaf(value) || IsCollection(value)) {
                change.Summary = Text(value);
                return change;
            }
            bool added = change.Kind == ChangeKind.Added;
            List<PropertyChange> values = new List<PropertyChange>();
            foreach (KeyValuePair<string, object?> member in Members(value, options)) {
                if (options.Key.Any(k => string.Equals(k, member.Key, StringComparison.OrdinalIgnoreCase)) || Ignored(member.Key, member.Key, options)
                    || (options.Properties.Count > 0 && !options.Properties.Any(p => string.Equals(p, member.Key, StringComparison.OrdinalIgnoreCase)))
                    || !IsLeaf(member.Value) || member.Value == null || Text(member.Value).Length == 0) {
                    continue;
                }
                values.Add(new PropertyChange(member.Key, added ? null : member.Value, added ? member.Value : null, !added, added));
            }
            change.Values = values;
            List<string> parts = values.Take(5).Select(v => v.Path + ": " + Text(added ? v.After : v.Before)).ToList();
            change.Summary = string.Join("; ", parts) + (values.Count > 5 ? "; +" + (values.Count - 5).ToString(CultureInfo.InvariantCulture) + " more" : string.Empty);
            return change;
        }

        private static bool Ignored(string path, string name, DiffOptions options) {
            foreach (string pattern in options.Ignore) {
                if (WildcardText.IsMatch(path, pattern) || WildcardText.IsMatch(name, pattern)) {
                    return true;
                }
            }
            return false;
        }

        private static Dictionary<string, object?> Members(object? value, DiffOptions options) {
            Dictionary<string, object?> members = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            if (value == null) {
                return members;
            }
            // The shared field rules: registered and data adapters first, then the caller's sources, then reflection, with
            // plumbing members (CIM metadata, provider paths, collection synchronisation) left out.
            Values.ShapeOptions? shape = options.Shape;
            if (shape == null) {
                shape = new Values.ShapeOptions { Unwrap = options.Unwrap };
                foreach (IMemberSource source in options.Sources) {
                    shape.Sources.Add(source);
                }
                options.Shape = shape;
            }
            object prepared = Values.ValueShaper.Prepare(value, shape) ?? value;
            if (Values.ValueShaper.FindAdapter(prepared, shape) == null) {
                IMemberSource fallback = Dictionaries.CanRead(prepared) ? Dictionaries : Reflection;
                foreach (InspectMember member in fallback.GetMembers(prepared)) {
                    members[member.Name] = Read(member);
                }
                return members;
            }
            Values.ShapeBudget budget = options.Budget ?? new Values.ShapeBudget(options.TimeBudget, int.MaxValue);
            foreach (InspectMember member in Values.ValueShaper.Fields(prepared, shape)) {
                // Members whose getters keep stalling (remote objects) stop being read once the stalls use up the budget.
                members[member.Name] = budget.Guard(member.Name, () => Read(member));
            }
            return members;
        }

        // A part that holds the separator is quoted, so ("a|b", "c") and ("a", "b|c") stay different keys.
        private static string KeyPart(string part) =>
            part.IndexOf('|') >= 0 || part.StartsWith("\"", StringComparison.Ordinal) ? "\"" + part.Replace("\"", "\"\"") + "\"" : part;

        /// <summary>Whether a comparison finds this member, by its complete name or as the start of a path.</summary>
        internal static bool HasMember(object? item, string name, DiffOptions options) {
            Dictionary<string, object?> members = Members(item, options);
            return members.ContainsKey(name) || members.ContainsKey(name.Split('.', '[')[0]);
        }

        private static string KeyOf(object item, DiffOptions options, int index) {
            if (options.KeySelector != null) {
                return Text(options.KeySelector(item));
            }
            if (IsLeaf(item)) {
                return Text(item);
            }
            Dictionary<string, object?> members = Members(item, options);
            if (options.Key.Count > 0) {
                IEnumerable<string> parts = options.Key.Select(name => members.TryGetValue(name, out object? value) ? Text(value) : string.Empty);
                return options.Key.Count == 1 ? parts.First() : string.Join("|", parts.Select(KeyPart));
            }
            foreach (string name in DefaultKeys) {
                if (members.TryGetValue(name, out object? value) && value != null && IsLeaf(value)) {
                    return Text(value);
                }
            }
            return "#" + (index + 1).ToString(CultureInfo.InvariantCulture);
        }

        private static object? Read(InspectMember member) {
            try {
                return member.Value;
            } catch (Exception ex) when (!(ex is OutOfMemoryException) && !ObjectInspector.IsCancellation(ex)) {
                return null;
            }
        }

        private static bool ValuesEqual(object? a, object? b, bool caseSensitive) {
            if (a is string leftText && b is string rightText) {
                return string.Equals(leftText, rightText, caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
            }
            // Secure strings cannot be compared without revealing them; two of them count as the same value.
            if (a is System.Security.SecureString && b is System.Security.SecureString) {
                return true;
            }
            if (a == null || b == null) {
                return a == null && b == null || (a == null ? Text(b).Length == 0 && b is string : Text(a).Length == 0 && a is string);
            }
            if (a.Equals(b)) {
                return true;
            }
            // These only equal themselves; their text is the value.
            if (a is System.Text.RegularExpressions.Regex leftPattern && b is System.Text.RegularExpressions.Regex rightPattern) {
                return leftPattern.Options == rightPattern.Options && string.Equals(leftPattern.ToString(), rightPattern.ToString(), StringComparison.Ordinal);
            }
            if (ObjectInspector.IsScriptBlock(a) && ObjectInspector.IsScriptBlock(b)) {
                return ValuesEqual(a.ToString(), b.ToString(), caseSensitive);
            }
            if (IsNumber(a) && IsNumber(b)) {
                // Integral and decimal values share an exact decimal representation. Floating-point values only
                // compare across float/double; mixing them with fixed precision must not hide a rounded value.
                bool floatingA = a is double || a is float;
                bool floatingB = b is double || b is float;
                if (floatingA != floatingB) { return false; }
                if (floatingA) {
                    return Convert.ToDouble(a, CultureInfo.InvariantCulture).Equals(Convert.ToDouble(b, CultureInfo.InvariantCulture));
                }
                return Convert.ToDecimal(a, CultureInfo.InvariantCulture) == Convert.ToDecimal(b, CultureInfo.InvariantCulture);
            }
            return false;
        }

        private static bool CollectionsEqual(object? before, object? after, DiffOptions options, int depth, List<PropertyChange> differences) {
            if (!IsCollection(before) || !IsCollection(after)) { return false; }
            using (IEnumerator<object?> left = Items(before).GetEnumerator())
            using (IEnumerator<object?> right = Items(after).GetEnumerator()) {
                while (left.MoveNext()) {
                    if (!right.MoveNext()) { return false; }
                    List<PropertyChange> itemChanges = new List<PropertyChange>();
                    CompareInto(itemChanges, string.Empty, left.Current, right.Current, options, depth + 1);
                    differences.AddRange(itemChanges);
                    if (itemChanges.Any(p => !p.IsCaseOnly)) { return false; }
                    if (options.Deep != null && options.Deep.Incomplete) { return true; }
                }
                return !right.MoveNext();
            }
        }

        private static bool IsLeaf(object? value) => value == null || ObjectInspector.IsScalarValue(value);

        private static bool IsCollection(object? value) => value is IEnumerable && !(value is string) && !(value is IDictionary);

        private static IEnumerable<object?> Items(object? value) {
            if (value == null) {
                yield break;
            }
            if (IsCollection(value)) {
                foreach (object? item in (IEnumerable)value) {
                    yield return item;
                }
            } else {
                yield return value;
            }
        }

        private static bool IsNumber(object value) => value is int || value is long || value is double || value is float || value is decimal
            || value is short || value is byte || value is uint || value is ulong || value is ushort || value is sbyte;

    }
}
