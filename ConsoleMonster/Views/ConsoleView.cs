using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Data;
using ConsoleMonster.Highlighting;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Views {
    /// <summary>The view <see cref="ConsoleView"/> picks for some data.</summary>
    public enum ConsoleViewKind {
        /// <summary>Nothing to show.</summary>
        Empty,

        /// <summary>Plain text: strings or scalar values.</summary>
        Text,

        /// <summary>Highlighted code: strings in a detected language (JSON, PowerShell, XML, YAML, C#...).</summary>
        Code,

        /// <summary>One object (or objects of different shapes) as an inspector.</summary>
        Inspector,

        /// <summary>Objects of one shape as a table (cards when the window is narrow).</summary>
        Table,

        /// <summary>Objects of one shape as cards, one per object.</summary>
        Cards,

        /// <summary>Hierarchical objects (a child collection of the same type) as a tree; found automatically only for containers whose other fields are just a name.</summary>
        Tree,

        /// <summary>A numeric series as a bar chart.</summary>
        Chart,

        /// <summary>The interactive grid (filter, sort, select).</summary>
        Grid,
        /// <summary>Choose from the shape and content of the input.</summary>
        Auto,
        /// <summary>Labelled fields for each input record.</summary>
        List,
        /// <summary>Indented and highlighted JSON.</summary>
        Json,
        /// <summary>Exception descriptions and stack frames.</summary>
        Error,
        /// <summary>Markdown display supplied by ConsoleMonster.Markdown.</summary>
        Markdown,
        /// <summary>A one-line section separator.</summary>
        Rule
    }

    /// <summary>
    /// Picks the best view for data and builds it: one object becomes an inspector, objects of one shape a table (cards
    /// when narrow), hierarchical objects a tree, a numeric series a chart, strings highlighted code when a language is
    /// detected and text otherwise. Columns get presenters from their member names and types
    /// (<see cref="CellPresenters.ForMember(string, System.Type, System.Type)"/>). <c>Show-Console</c> is the PowerShell front end.
    /// </summary>
    public static partial class ConsoleView {

        /// <summary>Builds the automatic view for a value: a sequence is shown as its items, anything else as one item.</summary>
        /// <param name="value">The value.</param>
        /// <param name="options">Options, or null.</param>
        /// <returns>The widget.</returns>
        public static IWidget Auto(object? value, ConsoleViewOptions? options = null) {
            List<object?> items = new List<object?>();
            if (value is IEnumerable sequence && !(value is string) && !(value is IDictionary)) {
                foreach (object? item in sequence) {
                    items.Add(item);
                }
            } else if (value != null) {
                items.Add(value);
            }
            return Auto(items, options);
        }

        /// <summary>Builds the automatic (or requested) view for some items.</summary>
        /// <param name="items">The items.</param>
        /// <param name="options">Options, or null.</param>
        /// <returns>The widget.</returns>
        public static IWidget Auto(IReadOnlyList<object?> items, ConsoleViewOptions? options = null) {
            if (items == null) {
                throw new ArgumentNullException(nameof(items));
            }
            options ??= new ConsoleViewOptions();
            switch (Decide(items, options)) {
                case ConsoleViewKind.Empty:
                    return TextBlock.FromMarkup(string.Empty);
                case ConsoleViewKind.Text:
                    return Values.Placeholders.Block(Markup.Escape(string.Join("\n", items.Select(item => TextOf(item, options)))));
                case ConsoleViewKind.Code: case ConsoleViewKind.Json:
                    return BuildCode(items, options);
                case ConsoleViewKind.List:
                    return BuildList(items, options);
                case ConsoleViewKind.Error:
                    return BuildErrors(items, options);
                case ConsoleViewKind.Rule:
                    return new Rule(options.Title ?? (items.Count == 0 ? null : Values.ValueShaper.Text(items[0]))) { Alignment = options.Alignment };
                case ConsoleViewKind.Markdown:
                    return (options.Provider ?? throw new InvalidOperationException("Markdown display requires the ConsoleMonster.Markdown package and a MarkdownViewProvider.")).Create(items, options);
                case ConsoleViewKind.Chart:
                    return BuildChart(items, options);
                case ConsoleViewKind.Tree:
                    return BuildTree(items, options);
                case ConsoleViewKind.Inspector:
                    return BuildInspector(items, options);
                case ConsoleViewKind.Cards:
                    Table cards = BuildTable(items, options);
                    cards.AlwaysCards = true;
                    return cards;
                default:
                    return BuildTable(items, options);
            }
        }

        /// <summary>The view the data gets (see the class remarks): <see cref="ConsoleViewOptions.View"/> wins when set.</summary>
        /// <param name="items">The items.</param>
        /// <param name="options">Options, or null.</param>
        /// <returns>The view.</returns>
        public static ConsoleViewKind Decide(IReadOnlyList<object?> items, ConsoleViewOptions? options = null) {
            if (items == null) {
                throw new ArgumentNullException(nameof(items));
            }
            options ??= new ConsoleViewOptions();
            if (options.View.HasValue && options.View != ConsoleViewKind.Auto) {
                if (!Enum.IsDefined(typeof(ConsoleViewKind), options.View.Value)) { throw new ArgumentOutOfRangeException(nameof(options.View)); }
                return options.View.Value;
            }
            List<object> present = items.Where(item => item != null).Select(item => item!).ToList();
            if (present.Count == 0) {
                return ConsoleViewKind.Empty;
            }
            if (present.All(item => item is string)) {
                string text = string.Join("\n", present.Cast<string>());
                ITextHighlighter? highlighter = Highlighters.Detect(text);
                return highlighter != null && !(highlighter is SmartHighlighter) ? ConsoleViewKind.Code : ConsoleViewKind.Text;
            }
            if (present.All(IsNumber)) {
                return present.Count > 1 ? ConsoleViewKind.Chart : ConsoleViewKind.Text;
            }
            if (present.All(IsScalar)) {
                return ConsoleViewKind.Text;
            }
            // Found automatically, children make a tree only of containers: records with fields of their own show those.
            string? childProperty = options.ChildrenProperty ?? FindChildProperty(present[0], options, containersOnly: true);
            if (childProperty != null && options.ChildrenProperty != null) {
                return ConsoleViewKind.Tree;
            }
            if (present.Count == 1) {
                return childProperty != null ? ConsoleViewKind.Tree : ConsoleViewKind.Inspector;
            }
            if (present.All(item => HasNoFields(item, options))) {
                return ConsoleViewKind.Text;
            }
            string type = TypeName(present[0], options);
            if (present.Any(item => !string.Equals(TypeName(item, options), type, StringComparison.Ordinal))) {
                return ConsoleViewKind.Inspector;
            }
            return childProperty != null ? ConsoleViewKind.Tree : ConsoleViewKind.Table;
        }

        /// <summary>A table of the items' members, with presenters chosen by member name and type.</summary>
        /// <param name="items">The items.</param>
        /// <param name="options">Options, or null.</param>
        /// <returns>The table.</returns>
        public static Table BuildTable(IReadOnlyList<object?> items, ConsoleViewOptions? options = null) {
            options ??= new ConsoleViewOptions();
            List<object> present = items.Where(item => item != null).Select(item => item!).ToList();
            List<Record> records = present.Select(item => new Record(item, options)).ToList();
            RecordColumns columns = new RecordColumns(records, options);
            Table table = new Table { Title = options.Title };
            foreach (TableColumn column in columns.Columns) {
                table.Column(column);
            }
            foreach (Record record in records) {
                table.Values(columns.Values(record));
            }
            return table;
        }

        /// <summary>A tree of the items and their children (<see cref="ConsoleViewOptions.ChildrenProperty"/> or found automatically).</summary>
        /// <param name="items">The items.</param>
        /// <param name="options">Options, or null.</param>
        /// <returns>The tree.</returns>
        public static Tree BuildTree(IReadOnlyList<object?> items, ConsoleViewOptions? options = null) {
            options ??= new ConsoleViewOptions();
            Tree tree = new Tree(options.Title);
            List<object> present = items.Where(item => item != null).Select(item => item!).ToList();
            string? child = options.ChildrenProperty ?? (present.Count > 0 ? FindChildProperty(present[0], options) : null);
            foreach (object item in present) {
                AddNode(tree.Root, item, child, options, 0);
            }
            return tree;
        }

        /// <summary>A bar chart: numbers as they are, or objects as label (first text member) and value (first number member).</summary>
        /// <param name="items">The items.</param>
        /// <param name="options">Options, or null.</param>
        /// <returns>The chart.</returns>
        public static BarChart BuildChart(IReadOnlyList<object?> items, ConsoleViewOptions? options = null) {
            options ??= new ConsoleViewOptions();
            BarChart chart = new BarChart();
            int index = 0;
            foreach (object? item in items) {
                index++;
                if (item == null) {
                    continue;
                }
                if (IsNumber(item)) {
                    chart.Add(index.ToString(CultureInfo.InvariantCulture), Convert.ToDouble(item, CultureInfo.InvariantCulture));
                    continue;
                }
                string? label = null;
                double? value = null;
                foreach (InspectMember member in Members(item, options)) {
                    object? read = SafeRead(member);
                    if (label == null && read is string text) {
                        label = text;
                    } else if (value == null && read != null && IsNumber(read)) {
                        value = Convert.ToDouble(read, CultureInfo.InvariantCulture);
                    }
                }
                if (value.HasValue) {
                    chart.Add(label ?? index.ToString(CultureInfo.InvariantCulture), value.Value);
                }
            }
            return chart;
        }

#if NET10_0_OR_GREATER
        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
            "Trimming", "IL2026",
            Justification = "An object whose properties were trimmed is shown as its text (ToString), so nothing disappears; the other member sources do not reflect."
        )]
#endif
        private static IWidget BuildInspector(IReadOnlyList<object?> items, ConsoleViewOptions options) {
            InspectorOptions inspect = new InspectorOptions { MaxDepth = options.MaxDepth };
            foreach (IMemberSource source in options.Sources) {
                inspect.Sources.Add(source);
            }
            List<IWidget> views = new List<IWidget>();
            foreach (object? item in items) {
                if (item != null) {
                    views.Add(new InspectorView(ObjectInspector.Inspect(item, inspect), options.Title));
                }
            }
            return views.Count == 1 ? views[0] : new Rows(views.ToArray()) { Gap = 1 };
        }

        private static void AddNode(TreeNode parent, object item, string? child, ConsoleViewOptions options, int depth) {
            List<InspectMember> members = Members(item, options).ToList();
            string label = Label(item, members, child);
            TreeNode node = parent.Add(Markup.Escape(label));
            if (child == null || depth + 1 >= options.MaxDepth) {
                return;
            }
            InspectMember? children = members.FirstOrDefault(member => string.Equals(member.Name, child, StringComparison.OrdinalIgnoreCase));
            if (children != null && SafeRead(children) is IEnumerable sequence && !(sequence is string)) {
                try {
                    foreach (object? grandchild in sequence) {
                        if (grandchild != null) {
                            AddNode(node, grandchild, child, options, depth + 1);
                        }
                    }
                } catch (Exception ex) when (IsReadFailure(ex)) {
                    node.Add(Markup.Escape(ex.Message));
                }
            }
        }

        // The label of a tree node: a Name-like member when there is one, otherwise the first text member, otherwise the value.
        private static string Label(object item, List<InspectMember> members, string? child) {
            foreach (string preferred in LabelMembers) {
                InspectMember? member = members.FirstOrDefault(m => string.Equals(m.Name, preferred, StringComparison.OrdinalIgnoreCase));
                if (member != null && SafeRead(member) is object value && IsScalar(value)) {
                    return Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty;
                }
            }
            foreach (InspectMember member in members) {
                if (!string.Equals(member.Name, child, StringComparison.OrdinalIgnoreCase) && SafeRead(member) is string text) {
                    return text;
                }
            }
            return Convert.ToString(item, CultureInfo.CurrentCulture) ?? string.Empty;
        }

        private static readonly string[] LabelMembers = { "Name", "Title", "DisplayName", "Label", "Key", "Id" };

        // A member holding a collection whose items have the same type as the object: its children. With containersOnly,
        // an object with a field of its own beyond its label has none: a record (a release with its assets, a property
        // bag whose nested bags share its type name) shows its fields, and its collections as summaries.
        private static string? FindChildProperty(object item, ConsoleViewOptions options, bool containersOnly = false) {
            if (IsScalar(item) || item is IEnumerable || ObjectInspector.TryDescribePending(item, out _)) {
                return null;
            }
            string type = TypeName(item, options);
            string? found = null;
            // Looking for a child collection must not read every member of a remote object: slow getters are skipped once
            // their stalls use up the budget.
            Values.ShapeBudget budget = new Values.ShapeBudget(TimeSpan.FromSeconds(2), int.MaxValue);
            foreach (InspectMember member in Members(item, options)) {
                object? value = budget.Guard(member.Name, () => SafeRead(member));
                try {
                    if (options.MaskSecrets && Values.SecretValues.Hidden(member.Name, value) != null) {
                        // A secret is not read, so it is never the children: it is a field of the object's own.
                        if (containersOnly) { return null; }
                        continue;
                    }
                    if (found == null && IsChildren(value, type, options)) {
                        found = member.Name;
                        if (!containersOnly) {
                            return found;
                        }
                    } else if (containersOnly && !IsEmpty(value) && !LabelMembers.Contains(member.Name, StringComparer.OrdinalIgnoreCase)) {
                        return null;
                    }
                } catch (Exception ex) when (IsReadFailure(ex)) {
                    // A lazy sequence that fails on its first item says nothing about the view; the view reports it.
                }
            }
            return found;
        }

        private static bool IsChildren(object? value, string type, ConsoleViewOptions options) {
            if (value is IEnumerable sequence && !(sequence is string) && !(sequence is IDictionary)) {
                foreach (object? first in sequence) {
                    return first != null && string.Equals(TypeName(first, options), type, StringComparison.Ordinal);
                }
            }
            return false;
        }

        private static bool IsEmpty(object? value) {
            if (value == null || value is string text && text.Length == 0) {
                return true;
            }
            if (value is IEnumerable sequence && !(value is string) && !(value is IDictionary)) {
                IEnumerator items = sequence.GetEnumerator();
                try {
                    return !items.MoveNext();
                } finally {
                    (items as IDisposable)?.Dispose();
                }
            }
            return false;
        }

        /// <summary>An item as text: shaped like a table cell, or the object's own text when it has no fields to shape.</summary>
        internal static string TextOf(object? item, ConsoleViewOptions options) => PreparedTextOf(Values.ValueShaper.Prepare(item), options);

        internal static string PreparedTextOf(object? item, ConsoleViewOptions options) => item != null && HasNoFields(item, options)
            ? Convert.ToString(item, CultureInfo.CurrentCulture) ?? string.Empty : Values.ValueShaper.PreparedText(item, new Values.ShapeOptions());

        // An object nothing can be read from: no public properties, or a trimmed app that dropped them. Its text says more
        // than a table without columns. Empty dictionaries and collections keep their own views.
        private static bool HasNoFields(object item, ConsoleViewOptions options) =>
            !IsScalar(item) && !options.Sources.Any(source => source.CanRead(item)) && !Values.ValueShaper.IsStructural(item)
            && !Values.ValueShaper.TryGetItems(item, out _) && !Members(item, options).Any();

        /// <summary>One record's members as they were when it was read; later changes to the object do not show.</summary>
        internal sealed class Record {
            private readonly Dictionary<string, object?> _values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, object> _unread = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            /// <summary>Reads the record. With <paramref name="keepLazy"/>, lazy sequences among its members are read only
            /// when a cell asks for them: another view may be chosen, and some can be read only once.</summary>
            internal Record(object item, ConsoleViewOptions options, bool keepLazy = false) {
                ItemType = item.GetType();
                // The result of a task that still runs, or a lazy value nobody made yet, would block or be forced: its state shows instead.
                bool pending = ObjectInspector.TryDescribePending(item, out string? state);
                foreach (InspectMember member in Members(item, options)) {
                    // Reading a member runs its code, so members nobody asked for stay alone.
                    if (options.Property != null && !options.Property.Contains(member.Name, StringComparer.OrdinalIgnoreCase)) { continue; }
                    object? value = pending && (member.Name == "Result" || member.Name == "Value") ? state : SafeRead(member);
                    Fields.Add(new KeyValuePair<string, Type?>(member.Name, value?.GetType()));
                    if (keepLazy && value is IEnumerable && !IsScalar(value) && !(value is Text.RichText) && ObjectInspector.TryCount(value) == null) {
                        _unread[member.Name] = value;
                    } else {
                        _values[member.Name] = SafePlain(value);
                    }
                }
            }

            internal Type ItemType { get; }

            internal List<KeyValuePair<string, Type?>> Fields { get; } = new List<KeyValuePair<string, Type?>>();

            internal bool TryGetValue(string name, out object? value) {
                if (_unread.TryGetValue(name, out object? sequence)) {
                    _unread.Remove(name);
                    _values[name] = SafePlain(sequence);
                }
                return _values.TryGetValue(name, out value);
            }
        }

        /// <summary>
        /// The columns some records share and how one record becomes a row: the union of the sampled records' members, with
        /// presenters chosen by member name and type. Tables built at once and tables that grow use the same projection.
        /// </summary>
        internal sealed class RecordColumns {
            private readonly List<string> _names;

            internal RecordColumns(IReadOnlyList<Record> sample, ConsoleViewOptions options) {
                _names = options.Property != null ? new List<string>(options.Property) : new List<string>();
                Dictionary<string, Type?> types = new Dictionary<string, Type?>(StringComparer.OrdinalIgnoreCase);
                foreach (Record record in sample) {
                    foreach (KeyValuePair<string, Type?> field in record.Fields) {
                        if (options.Property == null && !_names.Contains(field.Key, StringComparer.OrdinalIgnoreCase)) {
                            _names.Add(field.Key);
                        }
                        if (!types.TryGetValue(field.Key, out Type? known) || known == null) {
                            types[field.Key] = field.Value;
                        }
                    }
                }
                // A bare Length or Size is a byte count only on files and streams, so the items' type takes part in the choice.
                Type? source = sample.Count > 0 && sample.All(record => CellPresenters.IsFileSource(record.ItemType)) ? sample[0].ItemType : null;
                foreach (string name in _names) {
                    types.TryGetValue(name, out Type? type);
                    Columns.Add(new TableColumn(Markup.Escape(name)) { Presenter = CellPresenters.ForMember(name, type, source) });
                }
            }

            internal List<TableColumn> Columns { get; } = new List<TableColumn>();

            /// <summary>Whether the record has any of the columns, with or without a value.</summary>
            internal bool Matches(Record record) => _names.Any(name => record.TryGetValue(name, out _));

            internal object?[] Values(Record? record) => _names.Select(name => record != null && record.TryGetValue(name, out object? value) ? value : null).ToArray();
        }

        private static IEnumerable<InspectMember> Members(object item, ConsoleViewOptions options) {
            foreach (IMemberSource source in options.Sources) {
                if (source.CanRead(item)) {
                    return source.GetMembers(item);
                }
            }
            return Values.ValueShaper.Fields(item, options.Shape);
        }

        private static string TypeName(object item, ConsoleViewOptions options) {
            foreach (IMemberSource source in options.Sources) {
                if (source.CanRead(item)) {
                    return source.GetTypeName(item);
                }
            }
            return Values.ValueShaper.TypeName(item, options.Shape);
        }


        private static object? SafeRead(InspectMember member) {
            try {
                return member.Value;
            } catch (Exception ex) when (!(ex is OutOfMemoryException)) {
                return null;
            }
        }

        // What a lazy sequence threw while it was read; cancellation still stops the view.
        private static bool IsReadFailure(Exception ex) => !(ex is OutOfMemoryException) && !ObjectInspector.IsCancellation(ex);

        // A lazy sequence runs its code while it is read: when that fails the cell stays empty, as for a member that cannot be read.
        private static object? SafePlain(object? value) {
            try {
                return Plain(value);
            } catch (Exception ex) when (IsReadFailure(ex)) {
                return null;
            }
        }

        // Nested objects in a table cell show as their text (a type name for most objects), not as a nested structure.
        private static object? Plain(object? value) {
            if (value == null || IsScalar(value) || value is Text.RichText) {
                return value;
            }
            if (value is IEnumerable sequence && !(value is string)) {
                List<string> parts = new List<string>();
                foreach (object? item in sequence) {
                    if (parts.Count == 5) {
                        parts.Add(Values.Placeholders.Ellipsis);
                        break;
                    }
                    parts.Add(Convert.ToString(item, CultureInfo.CurrentCulture) ?? string.Empty);
                }
                return Values.Placeholders.Cell("{" + string.Join(", ", parts) + "}");
            }
            return Convert.ToString(value, CultureInfo.CurrentCulture);
        }

        private static bool IsNumber(object value) => value is int || value is long || value is double || value is float || value is decimal
            || value is short || value is byte || value is uint || value is ulong || value is ushort || value is sbyte;

        private static bool IsScalar(object value) => ObjectInspector.IsScalarValue(value);
    }
}
