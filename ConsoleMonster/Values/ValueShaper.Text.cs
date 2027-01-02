using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Data;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Values {
    public static partial class ValueShaper {
        // ---------------------------------------------------------------- text and cells

        /// <summary>
        /// A value as one line of text, as it appears inside a cell, a title or a joined list: scalars in the culture,
        /// collections by <see cref="ShapeOptions.Collections"/>, a dictionary or another record as <c>Name=Value</c> pairs, a
        /// .NET object that has a name as its title, a secure string as <see cref="SecureText"/>, a byte array as its size.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <param name="options">Options, or null.</param>
        /// <param name="budget">The pass budget, or null.</param>
        /// <returns>The text.</returns>
        public static string Text(object? value, ShapeOptions? options = null, ShapeBudget? budget = null) {
            ShapeOptions o = options ?? new ShapeOptions();
            return Placeholders.Resolve(TextAt(Prepare(value, o), o, budget, 0, null), GlyphTier.Full);
        }

        /// <summary>What identifies a value in a group, from the value itself: every digit, the moment of a date, and the items a cell would cut.</summary>
        internal static string KeyText(object value, ShapeOptions options) {
            if (IsScalar(value)) { return ScalarKey(value); }
            ShapeOptions exact = options.Clone();
            exact.Exact = true;
            exact.Culture = CultureInfo.InvariantCulture;
            exact.Collections = CollectionDisplay.Join;
            exact.ItemLimit = Math.Max(options.ItemLimit, 1000);
            return Text(value, exact);
        }

        private static string ScalarKey(object value) => DatePresenter.KeyText(value)
            ?? (value is byte[] bytes ? BitConverter.ToString(bytes) : value is double || value is float ? LiveTable.ExactKey(value) : null) ?? PresenterValues.ToText(value, CultureInfo.InvariantCulture);

        // For drawing code that resolves ConsoleMonster's placeholders for its glyph tier.
        internal static string ShapedText(object? value, ShapeOptions options, ShapeBudget? budget = null) => PreparedText(Prepare(value, options), options, budget);

        // The same for a value that went through Prepare already, so its shaper does not run twice.
        internal static string PreparedText(object? value, ShapeOptions options, ShapeBudget? budget = null) => TextAt(value, options, budget, 0, null);

        private static string TextAt(object? value, ShapeOptions options, ShapeBudget? budget, int depth, HashSet<object>? visiting) {
            string? marker = ValueDisplay.Marker(value);
            if (marker != null || value == null) return marker!.Length == 0 ? marker : Placeholders.Missing;
            switch (value) {
                case FieldError error:
                    return Placeholders.Warning + " " + error.Message;
                case BudgetExceeded _:
                    return Placeholders.Ellipsis;
            }
            if (IsScalar(value)) {
                return options.Exact && !(value is SecureString) ? ScalarKey(value) : ScalarText(value, options);
            }
            visiting ??= new HashSet<object>(ReferenceIdentity.Instance);
            if (!value.GetType().IsValueType && !visiting.Add(value)) {
                return "(cycle)";
            }
            try {
                if (depth > 2) {
                    // Deeply nested values in one cell: their count or type, not another level of items.
                    int? count = FindStructuralAdapter(value) == null && TryGetItems(value, out IEnumerable? deep) ? CountOf(deep!) : null;
                    return count.HasValue ? ItemCount(count.Value, options.ResolvedCulture) : IsData(value) ? "{" + Placeholders.Ellipsis + "}" : TypeName(value, options);
                }
                if (FindStructuralAdapter(value) == null && TryGetItems(value, out IEnumerable? items)) {
                    return CollectionText(items!, options, budget, depth, visiting, options.Collections == CollectionDisplay.Lines && depth == 0 ? "\n" : null);
                }
                // Data shows its parts. A .NET object with a name, such as a process, is known by it.
                bool data = IsData(value);
                if (!data && NameOf(value, options, budget) is string name) { return name; }
                string parts = PartsText(value, options, budget, data ? depth : 2, visiting);
                return parts.Length == 0 ? data ? EmptyText : TypeName(value, options) : depth > 0 ? "{" + parts + "}" : parts;
            } finally {
                visiting.Remove(value);
            }
        }

        private static bool IsData(object value) => value is IDictionary || FindStructuralAdapter(value) != null;

        private static string? NameOf(object value, ShapeOptions options, ShapeBudget? budget) {
            HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
            string title = Title(value, options, budget, true, used);
            return TitleCandidates(used.ToList()).Any() ? title : null;
        }

        private static string PartsText(object record, ShapeOptions options, ShapeBudget? budget, int depth, HashSet<object> visiting) {
            IReadOnlyList<InspectMember> fields = Fields(record, options);
            if (fields.Count == 0) {
                return EmptyText;
            }
            int limit = Math.Max(1, options.ItemLimit);
            List<string> parts = new List<string>();
            for (int i = 0; i < fields.Count && i < limit; i++) {
                object? value = Prepare(Read(fields[i], budget), options);
                string text = options.Hides(fields[i].Name, value) ? SecretValues.Masked((string)value!)
                    // The items of a list have no name of their own here, so a list under a secret name is only counted.
                    : options.MaskSecrets && SecretValues.IsSecretName(fields[i].Name) && value != null && !IsStructural(value) && TryGetItems(value, out IEnumerable? items) && CountOf(items!) is int count
                        ? ItemCount(count, options.ResolvedCulture)
                    : value != null && !IsScalar(value) && !IsData(value) && TryGetItems(value, out _) ? "{" + TextAt(value, options, budget, depth + 1, visiting) + "}" : TextAt(value, options, budget, depth + 1, visiting);
                parts.Add(fields[i].Name + "=" + text);
            }
            string joined = string.Join(options.Separator, parts);
            int more = fields.Count - parts.Count;
            return more > 0 ? joined + " " + Placeholders.Ellipsis + " +" + more.ToString("N0", options.ResolvedCulture) : joined;
        }

        private static string CollectionText(IEnumerable items, ShapeOptions options, ShapeBudget? budget, int depth, HashSet<object> visiting, string? lineSeparator) {
            int limit = Math.Max(1, options.ItemLimit);
            CultureInfo culture = options.ResolvedCulture;
            if (options.Collections == CollectionDisplay.Count) {
                int? known = CountOf(items);
                int count = known ?? Enumerate(items, int.MaxValue, budget, out _).Count;
                return ItemCount(count, culture);
            }
            List<object?> taken = Enumerate(items, depth == 0 || options.Exact ? limit : Math.Min(limit, 3), budget, out bool more);
            if (taken.Count == 0) {
                return EmptyText;
            }
            List<string> parts = new List<string>(taken.Count);
            foreach (object? item in taken) {
                object? prepared = Prepare(item, options);
                string text = TextAt(prepared, options, budget, depth + 1, visiting);
                if (prepared != null && FindStructuralAdapter(prepared) == null && TryGetItems(prepared, out _)) {
                    text = "[" + text + "]";
                }
                parts.Add(text);
            }
            int? total = CountOf(items);
            int remaining = total.HasValue ? Math.Max(0, total.Value - taken.Count) : (more ? -1 : 0);
            string tail = remaining > 0 ? remaining.ToString("N0", culture) : Placeholders.Ellipsis;
            if (lineSeparator != null) {
                string lines = string.Join(lineSeparator, parts);
                return remaining != 0 ? lines + lineSeparator + "+" + tail + " more" : lines;
            }
            string joined = string.Join(options.Separator, parts);
            if (remaining == 0) {
                return joined;
            }
            return options.Collections == CollectionDisplay.FirstN ? joined + " +" + tail + " more" : joined + " " + Placeholders.Ellipsis + " +" + tail;
        }

        private static string EmptyText => string.Empty;

        private static string ItemCount(int count, CultureInfo culture) =>
            count == 1 ? "1 item" : count.ToString("N0", culture) + " items";

        private static List<object?> Enumerate(IEnumerable items, int limit, ShapeBudget? budget, out bool more) {
            List<object?> taken = new List<object?>();
            more = false;
            IEnumerator? iterator = null;
            try {
                iterator = items.GetEnumerator();
                while (iterator.MoveNext()) {
                    if (taken.Count >= limit || (budget != null && !budget.TryTake())) {
                        more = true;
                        break;
                    }
                    taken.Add(iterator.Current);
                }
            } catch (Exception ex) when (!ObjectInspector.IsCancellation(ex)) {
                taken.Add(FieldError.From(ex));
            } finally {
                (iterator as IDisposable)?.Dispose();
            }
            return taken;
        }

        private static int? CountOf(IEnumerable items) {
            try {
                return items is ICollection collection ? collection.Count : (int?)null;
            } catch (Exception ex) when (!ObjectInspector.IsCancellation(ex)) {
                return null;
            }
        }

        /// <summary>A scalar as text: secure strings masked, byte arrays as their size, dates as <c>yyyy-MM-dd HH:mm</c> in their own time (as tables show them), numbers and the rest in the culture.</summary>
        /// <param name="value">The scalar.</param>
        /// <param name="options">Options, or null.</param>
        /// <returns>The text.</returns>
        public static string ScalarText(object? value, ShapeOptions? options = null) {
            CultureInfo culture = (options ?? new ShapeOptions()).ResolvedCulture;
            switch (value) {
                case null:
                case DBNull _:
                    return string.Empty;
                case SecureString _:
                    return SecureText;
                case byte[] bytes:
                    return bytes.Length == 1 ? "1 byte" : bytes.Length.ToString("N0", culture) + " bytes";
                case string text:
                    return text;
                case bool flag:
                    return flag ? "yes" : "no";
                case DateTime _:
                case DateTimeOffset _:
                    // The same text as the date presenter in tables and records.
                    return DatePresenter.Text(value) ?? string.Empty;
                case ConsoleMonster.Text.RichText rich:
                    return ConsoleMonster.Text.Markup.Strip(rich.ToMarkup());
            }
            return PresenterValues.ToText(value, culture).Replace("\r\n", " ").Replace('\n', ' ');
        }

        /// <summary>
        /// The value a table cell holds for <paramref name="value"/>: scalars stay typed (so presenters format numbers, dates and
        /// Booleans), secure strings and byte arrays become their safe text, collections, dictionaries and records become one
        /// line of text (see <see cref="Text"/>), an empty collection a muted dash, a failed getter a warning marker.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <param name="options">Options, or null.</param>
        /// <param name="budget">The pass budget, or null.</param>
        /// <returns>A scalar, a string or a <see cref="TableCell"/>.</returns>
        public static object? Cell(object? value, ShapeOptions? options = null, ShapeBudget? budget = null) {
            ShapeOptions o = options ?? new ShapeOptions();
            object? prepared = Prepare(value, o);
            if (prepared is System.Reflection.Missing) return prepared;
            switch (prepared) {
                case null:
                    return null;
                case FieldError error:
                    return TableCell.ForStatus(StatusKind.Warn, error.Message);
                case BudgetExceeded _:
                    return Placeholders.Cell(Placeholders.Ellipsis, "muted");
                case SecureString _:
                    return SecureText;
                case byte[] _:
                    return ScalarText(prepared, o);
                case TableCell _:
                    return prepared;
            }
            if (prepared is string multiline && multiline.IndexOf('\n') >= 0) {
                // Text with line breaks (descriptions, registry values from a format view) keeps its lines in the cell.
                return new TableCell(ConsoleMonster.Text.Markup.Escape(multiline.Replace("\r\n", "\n").TrimEnd('\n')));
            }
            if (IsScalar(prepared)) {
                // A script block over several lines stays one line in a cell.
                return ObjectInspector.IsScriptBlock(prepared) ? ScalarText(prepared, o) : prepared;
            }
            string text = TextAt(prepared, o, budget, 0, null);
            // Placeholders stay apart from the data until the cell is drawn for its glyph tier.
            if (text == EmptyText) {
                return Placeholders.Cell(EmptyText, "muted");
            }
            if (text.IndexOf('\n') >= 0 && !Placeholders.In(text)) {
                return new TableCell(ConsoleMonster.Text.Markup.Escape(text));
            }
            return Placeholders.Cell(text);
        }
    }
}
