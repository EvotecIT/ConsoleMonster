using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using System.Management.Automation;
using System.Xml;
using ConsoleMonster.Text;
using ConsoleMonster.Values;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    internal static partial class EverydayDataView {
        private const int ExpansionDepth = 2;
        private const int InlineItemLimit = 6;
        private const int NestedRowLimit = 5;

        // These are display budgets, never mutations or enumeration limits on the pipeline objects.
        private sealed class ExpansionBudget {
            internal int Containers = 128;
            internal int Rows = 24;
        }

        private sealed class DataRecord {
            internal readonly List<KeyValuePair<string, object?>> Fields = new List<KeyValuePair<string, object?>>();
            internal int Count;
            internal object Source = null!;
            internal bool StoredOnly;
            /// <summary>The XML element's name, which heads its record: a name or id attribute stays a field.</summary>
            internal string? Element;
            /// <summary>The element's name without its namespace prefix, as its parent's field is named.</summary>
            internal string? ElementField;

            /// <summary>The name that says whether a field is secret: text in an XML element ("#text", "#cdata-section") belongs to the element.</summary>
            internal string SecretName(string field) => ElementField != null && field.StartsWith("#", StringComparison.Ordinal) ? ElementField : field;

            // Column selection belongs to the whole table, not each row's property order. Keep all names available
            // without reading discarded values, and resolve a selected field even when it occurs later in this row.
            internal IEnumerable<string> Names() {
                if (Unwrap(Source) is IDictionary dictionary) {
                    foreach (object key in dictionary.Keys) { yield return Convert.ToString(key, CultureInfo.CurrentCulture) ?? string.Empty; }
                } else {
                    foreach (PSPropertyInfo property in ((PSObject)Source).Properties) {
                        if (Readable(property, StoredOnly)) { yield return property.Name; }
                    }
                }
            }

            internal object? GetValue(string name) {
                foreach (KeyValuePair<string, object?> field in Fields) {
                    if (field.Key == name) { return field.Value; }
                }
                if (Count <= Fields.Count) { return null; }
                if (Unwrap(Source) is IDictionary dictionary) {
                    foreach (DictionaryEntry entry in dictionary) {
                        if ((Convert.ToString(entry.Key, CultureInfo.CurrentCulture) ?? string.Empty) == name) { return entry.Value; }
                    }
                    return null;
                }
                PSPropertyInfo? property = ((PSObject)Source).Properties[name];
                return property != null && Readable(property, StoredOnly) ? ReadValue(property) : null;
            }
        }

        /// <summary>
        /// The columns of a table of records. Records may spell one name differently and share its column, while a case-sensitive
        /// dictionary may hold several spellings as separate fields. Each field gets one column.
        /// </summary>
        private sealed class FieldColumns {
            private readonly Dictionary<string, List<string>> _spellings = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            internal readonly List<string> Names = new List<string>();

            internal FieldColumns() { }
            internal FieldColumns(List<string> names) { names.ForEach(Add); }

            internal void Add(string name) {
                if (!_spellings.TryGetValue(name, out List<string>? spellings)) { _spellings[name] = spellings = new List<string>(); }
                spellings.Add(name);
                Names.Add(name);
            }

            /// <summary>One record's field for each column: the same spelling, or else one no other field of the record uses.</summary>
            internal Dictionary<string, string> Match(List<string> fields, out List<string> unmatched) {
                Dictionary<string, string> matched = new Dictionary<string, string>(StringComparer.Ordinal);
                HashSet<string> own = new HashSet<string>(fields, StringComparer.Ordinal);
                unmatched = new List<string>();
                foreach (string field in fields) {
                    string? column = !_spellings.TryGetValue(field, out List<string>? spellings) ? null
                        : spellings.Contains(field) ? field : spellings.Find(name => !own.Contains(name) && !matched.ContainsKey(name));
                    if (column == null) { unmatched.Add(field); } else { matched[column] = field; }
                }
                return matched;
            }
        }

        // The fields PowerShell reads from a node ($node.name): attributes, then child nodes under their local names. A repeated
        // name is a list, and an element with only text (or CDATA) is that text. PSObject.Properties would add every .NET member of the node.
        private static OrderedDictionary XmlFields(XmlNode node) {
            // XML names are case-sensitive, and the spelling can decide whether a value is secret (pass, but not Pass).
            OrderedDictionary fields = new OrderedDictionary(StringComparer.Ordinal);
            IEnumerable<XmlNode> nodes = node.ChildNodes.Cast<XmlNode>().Where(child => !(child is XmlWhitespace) && !(child is XmlSignificantWhitespace));
            if (node.Attributes != null) { nodes = node.Attributes.Cast<XmlNode>().Concat(nodes); }
            // An element's text is one value however it is written: a secret split by a comment, a child element or CDATA is still that secret.
            bool text = node.ChildNodes.Cast<XmlNode>().Any(child => child is XmlText);
            foreach (IGrouping<string, XmlNode> named in nodes.GroupBy(child => text && child is XmlCDataSection ? "#text" : child.LocalName, StringComparer.Ordinal)) {
                object[] values = named.Select(XmlValue).ToArray();
                fields.Add(named.Key, values.Length == 1 ? values[0] : !named.Key.StartsWith("#", StringComparison.Ordinal) ? (object)values
                    : string.Join(named.Key == "#comment" ? " " : string.Empty, values));
            }
            return fields;
        }

        private static object XmlValue(XmlNode node) =>
            node is XmlElement element && (element.HasAttributes || element.ChildNodes.Cast<XmlNode>().Any(child => child is XmlElement)) ? node
                : node is XmlElement || node is XmlAttribute ? node.InnerText : node.Value ?? string.Empty;

        private static object? Unwrap(object? value) => value is PSObject wrapped ? wrapped.BaseObject : value;
        // An XML element's attributes and child elements are its fields, under the names PowerShell gives them.
        private static bool IsRecord(object? value) => Unwrap(value) is PSCustomObject || Unwrap(value) is IDictionary || IsXml(value);
        internal static bool IsXml(object? value) => Unwrap(value) is XmlElement || Unwrap(value) is XmlDocument;
        private static bool IsNested(object? value) => Unwrap(value) is object raw && !ValueShaper.IsScalar(raw);

        // Only stored JSON/data fields are visited below the root. Script properties and arbitrary .NET getters stay out.
        private static DataRecord ReadRecord(object value, bool nested = true) {
            if (Unwrap(value) is XmlNode node) {
                DataRecord xml = ReadRecord(XmlFields(node), nested);
                xml.Element = (node as XmlElement)?.Name;
                xml.ElementField = (node as XmlElement)?.LocalName;
                return xml;
            }
            DataRecord record = new DataRecord { Source = value as PSObject ?? PSObject.AsPSObject(value), StoredOnly = nested };
            if (Unwrap(value) is IDictionary dictionary) {
                record.Count = dictionary.Count;
                foreach (DictionaryEntry entry in dictionary) {
                    if (record.Fields.Count == ColumnLimit) { break; }
                    record.Fields.Add(new KeyValuePair<string, object?>(Convert.ToString(entry.Key, CultureInfo.CurrentCulture) ?? string.Empty, entry.Value));
                }
            } else {
                PSObject wrapper = value as PSObject ?? PSObject.AsPSObject(value);
                foreach (PSPropertyInfo property in wrapper.Properties) {
                    if (!Readable(property, nested)) { continue; }
                    record.Count++;
                    if (record.Fields.Count >= ColumnLimit) { continue; }
                    record.Fields.Add(new KeyValuePair<string, object?>(property.Name, ReadValue(property)));
                }
            }
            return record;
        }

        private static bool Readable(PSPropertyInfo property, bool storedOnly) => property.IsGettable && (!storedOnly || property.MemberType == PSMemberTypes.NoteProperty);

        /// <summary>Whether a value is nested JSON-like or XML data all the way to the depth shown here, so its fields can be listed without running .NET getters.</summary>
        internal static bool IsNestedData(object? value) => IsNested(value) && IsData(value, 0);

        // A type with a registered view or shaper is shown through it, not as plain data.
        private static bool HasOwnView(object? value) => value != null && ConsoleFormatting.Find(PSObject.AsPSObject(value), includeBuiltIns: false) != null;

        private static bool IsData(object? value, int depth) {
            object? raw = Unwrap(value);
            if (HasOwnView(value)) { return false; }
            if (raw == null || ValueShaper.IsScalar(raw)) { return true; }
            if (IsRecord(value)) {
                // Default display properties name the only fields to show, which the ordinary views follow.
                if (Binding.PropertyBinder.GetDefaultDisplayForSource(PSObject.AsPSObject(value!)) != null) { return false; }
                return depth > ExpansionDepth || ReadRecord(value!).Fields.All(field => IsData(field.Value, depth + 1));
            }
            if (!(raw is IList list)) { return false; }
            for (int i = 0; i < Math.Min(list.Count, InlineItemLimit); i++) {
                if (depth <= ExpansionDepth && !IsData(list[i], depth + 1)) { return false; }
            }
            return true;
        }

        /// <summary>Adds nested data fields to a record that another builder lays out, as they are shown at the prompt.</summary>
        internal sealed class NestedFields {
            private readonly RecordView _view;
            private readonly int _level;
            private readonly ExpansionBudget _budget;
            private readonly List<KeyValuePair<string, object?>> _branches = new List<KeyValuePair<string, object?>>();

            internal NestedFields(RecordView view, int level) : this(view, level, new ExpansionBudget()) { }
            private NestedFields(RecordView view, int level, ExpansionBudget budget) { _view = view; _level = level; _budget = budget; }

            /// <summary>Returns false, adding nothing, for a record this view would only count the keys of: the caller's summary names it.</summary>
            internal bool TryAdd(string name, object? value) {
                if (!IsNestedData(value)) { return false; }
                if (IsRecord(value) && !IsBranch(value, 0) && ReadRecord(value!).Count > InlineItemLimit) { return false; }
                AddField(_view, _level, new KeyValuePair<string, object?>(name, value), name, 0, _budget, _branches);
                return true;
            }

            /// <summary>Tables and nested records follow the plain fields, so a field is never read as part of the table above it.</summary>
            internal void Complete() => AddBranches(_view, _level, _branches, 0, _budget);
        }

        private static object? ReadValue(PSPropertyInfo property) {
            try { return property.Value; }
            catch (Exception ex) when (!(ex is PipelineStoppedException) && !(ex is OperationCanceledException)) { return "<unavailable>"; }
        }

        private static bool IsRecordArray(object? value) {
            if (!(Unwrap(value) is IList list) || list.Count == 0) { return false; }
            for (int i = 0; i < Math.Min(list.Count, NestedRowLimit); i++) {
                if (!IsRecord(list[i])) { return false; }
            }
            return true;
        }

        private static RecordView BuildRecord(DataRecord record, int depth, ExpansionBudget budget, bool title) {
            int key = title && record.Element == null ? ValueShaper.TitleIndex(record.Fields.Select(field => field.Key).ToList()) : -1;
            string? heading = null;
            if (key >= 0 && !IsNested(record.Fields[key].Value)) { heading = Placeholders.Resolve(InlineText(record.Fields[key].Value), Capabilities.GlyphTier.Full); }
            else {
                key = -1;
                if (title) { heading = record.Element; }
            }
            RecordView view = new RecordView(heading == null ? null : Markup.Escape(heading)) { HideEmpty = false };
            List<KeyValuePair<string, object?>> branches = new List<KeyValuePair<string, object?>>();
            for (int i = 0; i < record.Fields.Count; i++) {
                if (i == key) { continue; }
                AddField(view, 0, record.Fields[i], record.SecretName(record.Fields[i].Key), depth, budget, branches);
            }
            AddBranches(view, 0, branches, depth, budget);
            if (record.Count > ColumnLimit) { view.Summary = More(record.Count - ColumnLimit, "fields"); }
            if (record.Count == 0) { view.FieldAt(0, "fields", TableCell.FromValue("(none)")); }
            return view;
        }

        // Shown under its own heading: a list of records, or a record holding one.
        private static bool IsBranch(object? value, int depth) => depth < ExpansionDepth
            && (IsRecordArray(value) || (IsRecord(value) && ReadRecord(value!).Fields.Any(child => IsRecordArray(child.Value))));

        private static void AddField(RecordView view, int level, KeyValuePair<string, object?> field, string secretName, int depth, ExpansionBudget budget, List<KeyValuePair<string, object?>> branches) {
            if (budget.Rows > 0 && IsBranch(field.Value, depth)) {
                branches.Add(field);
            } else {
                view.FieldAt(level, BoundedText(field.Key, 48), ToCell(MaskedOr(secretName, field.Value) ?? FormatValue(field.Value, secretName, depth + 1, budget)));
            }
        }

        private static void AddBranches(RecordView view, int level, List<KeyValuePair<string, object?>> branches, int depth, ExpansionBudget budget) {
            foreach (KeyValuePair<string, object?> branch in branches) {
                view.Heading(Markup.Escape(BoundedText(branch.Key, 48)), level);
                if (Unwrap(branch.Value) is IList list) {
                    int count = Math.Min(Math.Min(list.Count, NestedRowLimit), budget.Rows);
                    budget.Rows -= count;
                    List<DataRecord> rows = new List<DataRecord>();
                    for (int i = 0; i < count; i++) { rows.Add(ReadRecord(list[i]!)); }
                    if (count > 0) { view.WidgetAt(level + 1, BuildTable(rows, list.Count - count, depth + 1, budget, true)); }
                    else { view.FieldAt(level + 1, "items", TableCell.FromValue(ItemCount(list.Count))); }
                } else {
                    view.WidgetAt(level + 1, BuildRecord(ReadRecord(branch.Value!), depth + 1, budget, false));
                }
            }
        }

        // A cell value: ConsoleMonster's placeholders (missing, cut, nested) are drawn for the glyph tier of the output.
        private static object? FormatValue(object? value, string name, int depth, ExpansionBudget budget) {
            object? shaped = ShapeValue(value, name, depth, budget);
            return shaped is string text ? Placeholders.Cell(text) : shaped;
        }

        private static TableCell ToCell(object? value) => value as TableCell ?? TableCell.FromValue(value);

        // A text value to mask (a password, token or key by its name or shape), or null; masking is display-only.
        private static string? Secret(string name, object? value) =>
            Unwrap(value) is string text && SecretValues.Enabled && SecretValues.ShouldMask(name, text) ? text : null;

        /// <summary>Whether a record's fields are masked in the ordinary tables and lists of the automatic view: plain data without a registered view or shaper, as at the prompt.</summary>
        internal static bool IsMaskedRecord(PSObject item) => IsRecord(item) && !HasOwnView(item);

        /// <summary>The cell of a field that holds a secret: text by its name or shape, or a list by its name. Null for any other value.</summary>
        internal static TableCell? MaskedCell(string name, object? value) =>
            MaskedOr(name, value) is object text ? ToCell(text) : IsSecretList(name, value) ? ToCell(FormatValue(value, name, 1, new ExpansionBudget())) : null;

        private static bool IsSecretList(string name, object? value) =>
            Unwrap(value) is IList && SecretValues.Enabled && SecretValues.IsSecretName(name) && IsNestedData(value) && HasSecretText(name, value, 0);

        // Deeper lists count as secret unread: this view only counts their items.
        private static bool HasSecretText(string name, object? value, int depth) =>
            Unwrap(value) is IList list ? depth > ExpansionDepth || list.Cast<object?>().Any(item => HasSecretText(name, item, depth + 1)) : Secret(name, value) != null;

        private static object? MaskedOr(string name, object? value) => Secret(name, value) is string secret ? SecretValues.Cell(secret) : null;

        private static object? ShapeValue(object? value, string name, int depth, ExpansionBudget budget) {
            object? raw = Unwrap(value);
            if (raw == null) { return Placeholders.Missing; }
            if (raw is TableCell cell) { return cell; }
            if (raw is string scalar) { return Secret(name, scalar) is string secret ? SecretValues.Masked(secret) : BoundedText(scalar, 160, Placeholders.Ellipsis); }
            if (ValueShaper.IsScalar(raw)) { return raw; }
            if (IsRecord(value)) {
                DataRecord record = ReadRecord(value!);
                if (record.Count == 0) { return "(none)"; }
                if (depth > ExpansionDepth || record.Count > InlineItemLimit || budget.Containers-- <= 0) {
                    return "{" + Placeholders.Ellipsis + "} " + record.Count.ToString("N0", CultureInfo.CurrentCulture) + (record.Count == 1 ? " key" : " keys");
                }
                string text = string.Join(", ", record.Fields.Select(field => BoundedText(field.Key, 48, Placeholders.Ellipsis) + "="
                    + InlineText(ShapeValue(field.Value, record.SecretName(field.Key), depth + 1, budget))));
                return BoundedText(depth > 1 ? "{" + text + "}" : text, 160, Placeholders.Ellipsis);
            }
            if (raw is IList list) {
                // Items have no name of their own: the list's name says whether they are secret.
                if (list.Count == 0) { return "(none)"; }
                if (depth > ExpansionDepth || budget.Containers-- <= 0) { return ItemCount(list.Count); }
                int count = Math.Min(list.Count, InlineItemLimit);
                List<string> values = new List<string>();
                for (int i = 0; i < count; i++) {
                    values.Add(TextWrapper.Truncate(InlineText(ShapeValue(list[i], name, depth + 1, budget)), 48, Placeholders.Ellipsis));
                }
                if (list.Count > count) { values.Add(More(list.Count - count, null)); }
                return string.Join(", ", values);
            }
            return raw is ICollection collection ? ItemCount(collection.Count) : "{" + Placeholders.Ellipsis + "}";
        }

        // A display limit applies to text as well as containers. Bound raw input before normalizing line breaks so a
        // very large response body cannot create an unbounded record/frame. Shared TextWrapper handles display cells.
        private static string BoundedText(string text, int cells = 160, string ellipsis = TextWrapper.Ellipsis) {
            const int characterLimit = 512;
            bool shortened = text.Length > characterLimit;
            int length = Math.Min(text.Length, characterLimit);
            if (length > 0 && char.IsHighSurrogate(text[length - 1])) { length--; }
            string line = text.Substring(0, length).Replace('\r', ' ').Replace('\n', ' ');
            return TextWrapper.Truncate(line + (shortened ? ellipsis : string.Empty), cells, ellipsis);
        }

        private static string InlineText(object? value) => value == null ? Placeholders.Missing : BoundedText(ValueShaper.ScalarText(value), 160, Placeholders.Ellipsis);
        private static string ItemCount(int count) => count.ToString("N0", CultureInfo.CurrentCulture) + (count == 1 ? " item" : " items");
        private static string More(int count, string? kind) {
            if (count == 1 && (kind == "rows" || kind == "fields")) { kind = kind.Substring(0, kind.Length - 1); }
            return "+" + count.ToString("N0", CultureInfo.CurrentCulture) + " more" + (kind == null ? string.Empty : " " + kind);
        }
    }
}
