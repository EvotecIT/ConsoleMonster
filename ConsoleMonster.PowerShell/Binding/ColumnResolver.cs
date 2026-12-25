using System;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using ConsoleMonster.Data;
using ConsoleMonster.Values;

namespace ConsoleMonster.PowerShell.Binding {
    /// <summary>
    /// Picks the columns for objects when none are given, the same way for every command:
    /// <list type="number">
    /// <item>a view registered for the type (Register-ConsoleView, or ConsoleMonster's own views for files and folders,
    /// processes and services);</item>
    /// <item>for data values (dictionaries, data rows, XML elements, JSON objects), their keys or columns;</item>
    /// <item>PowerShell's table view for the type (format.ps1xml, as Format-Table uses);</item>
    /// <item>the default display property set;</item>
    /// <item>the object's fields without plumbing (provider paths, CIM metadata, collection synchronisation), at most
    /// <see cref="ShapeOptions.MaxFields"/>.</item>
    /// </list>
    /// Values (scalars and collections) get one Value column.
    /// </summary>
    internal static class ColumnResolver {
        private const int SampleSize = 50;

        /// <summary>The columns for a run of objects of one kind.</summary>
        /// <param name="items">The objects.</param>
        /// <param name="cmdlet">The calling cmdlet (for PowerShell's table views), or null.</param>
        /// <param name="options">Shape options.</param>
        /// <param name="view">The registered view that supplied the columns, or null.</param>
        /// <param name="omitted">The names of the fields left out by the field limit.</param>
        /// <returns>Property names and calculated-property hashtables.</returns>
        internal static object[] Resolve(IReadOnlyList<PSObject> items, PSCmdlet? cmdlet, ShapeOptions options, out ConsoleViewRegistration? view, out IReadOnlyList<string> omitted) =>
            Resolve(items, cmdlet, options, options.MaxFields, out view, out omitted);

        /// <summary>The columns for a run of objects, with the field limit for objects listed by their own fields.</summary>
        /// <param name="items">The objects.</param>
        /// <param name="cmdlet">The calling cmdlet, or null.</param>
        /// <param name="options">Shape options.</param>
        /// <param name="maxFields">The most fields taken from the objects themselves.</param>
        /// <param name="view">The registered view that supplied the columns, or null.</param>
        /// <param name="omitted">The names of the fields left out by that limit.</param>
        /// <returns>Property names and calculated-property hashtables.</returns>
        internal static object[] Resolve(IReadOnlyList<PSObject> items, PSCmdlet? cmdlet, ShapeOptions options, int maxFields, out ConsoleViewRegistration? view, out IReadOnlyList<string> omitted) {
            omitted = Array.Empty<string>();
            if (cmdlet != null) { ConsoleModuleViews.Discover(cmdlet); }
            view = null;
            List<PSObject> present = items.Where(item => item != null).ToList();
            if (present.Count == 0) {
                return Array.Empty<object>();
            }
            // Registered scalar views (for example IPAddress) take precedence over the generic Value column.
            view = ConsoleFormatting.Find(present[0]);
            if (view?.Property != null && view.Property.Length > 0) { return view.Property; }
            bool anyValue = present.Any(item => PSShaping.IsValueLike(item, options));
            if (anyValue && present.All(item => PSShaping.IsValueLike(item, options))) {
                return new object[] { "Value" };
            }
            PSObject first = present.First(item => !PSShaping.IsValueLike(item, options));
            List<object> columns = new List<object>();
            if (anyValue) {
                columns.Add("Value");
            }
            view = ConsoleFormatting.Find(first);
            if (view?.Property != null && view.Property.Length > 0) {
                columns.AddRange(view.Property);
                return columns.ToArray();
            }
            object? prepared = ValueShaper.Prepare(first, options);
            if (prepared != null && !(prepared is PSObject) && ValueShaper.IsStructural(prepared)) {
                columns.AddRange(FieldNames(present, options, Math.Max(maxFields, 30), out omitted));
                return columns.ToArray();
            }
            object[]? format = FormatViews.TableColumns(first, cmdlet);
            if (format != null && format.Length > 0) {
                columns.AddRange(format);
                return columns.ToArray();
            }
            PSPropertySet? display = PropertyBinder.GetDefaultDisplayForSource(first);
            if (display != null && display.ReferencedPropertyNames.Count > 0) {
                foreach (string name in display.ReferencedPropertyNames) {
                    if (!columns.OfType<string>().Contains(name, StringComparer.OrdinalIgnoreCase)) {
                        columns.Add(name);
                    }
                }
                return columns.ToArray();
            }
            columns.AddRange(FieldNames(present, options, maxFields, out omitted));
            return columns.ToArray();
        }

        // The union of the fields of up to SampleSize objects, in order of first appearance, plumbing left out.
        private static IEnumerable<string> FieldNames(IReadOnlyList<PSObject> items, ShapeOptions options, int max, out IReadOnlyList<string> omitted) {
            List<string> names = new List<string>();
            int sampled = 0;
            foreach (PSObject item in items) {
                if (sampled++ >= SampleSize) {
                    break;
                }
                object? prepared = ValueShaper.Prepare(item, options);
                if (prepared == null || ValueShaper.IsScalar(prepared)) {
                    continue;
                }
                foreach (InspectMember field in ValueShaper.Fields(prepared, options)) {
                    if (!names.Contains(field.Name, ValueShaper.IsStructural(prepared) ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase)) {
                        names.Add(field.Name);
                    }
                }
            }
            int taken = Math.Min(names.Count, Math.Max(1, max));
            omitted = names.Skip(taken).ToList();
            return names.Take(taken);
        }

        /// <summary>A key that tells runs apart: consecutive objects with the same key share one table (Format-Table splits on type changes too).</summary>
        /// <param name="item">The object.</param>
        /// <param name="options">Shape options.</param>
        /// <returns>The key.</returns>
        internal static string RunKey(PSObject? item, ShapeOptions options) {
            if (item == null) { return "value"; }
            ConsoleViewRegistration? view = ConsoleFormatting.Find(item);
            if (view != null) {
                string key = "view:" + view.Group;
                // A named table can contain its own row groups; a different title starts the next table.
                return view.Title != null && view.GroupBy != null
                    ? key + "\n" + PSFormatting.SharedTitle(new[] { item }, view.Title) : key;
            }
            if (PSShaping.IsValueLike(item, options)) { return "value"; }
            object? prepared = ValueShaper.Prepare(item, options);
            if (prepared is System.Collections.IDictionary) {
                return "dictionary";
            }
            if (prepared != null && !(prepared is PSObject) && ValueShaper.IsStructural(prepared)) {
                return "data:" + ValueShaper.TypeName(prepared, options);
            }
            return item.TypeNames.Count > 0 ? item.TypeNames[0] : item.BaseObject?.GetType().FullName ?? "object";
        }
    }
}
