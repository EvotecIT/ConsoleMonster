using System;
using System.Collections.Generic;
using System.Management.Automation;
using System.Runtime.CompilerServices;
using ConsoleMonster.Live;
using ConsoleMonster.Values;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell.Binding {
    // PowerShell expressions belong to the host layer. Weak column keys keep their lifetime tied to the table,
    // and preserve bindings when a caller wraps an existing table or changes its column order.
    internal static class TableBindings {
        private static readonly ConditionalWeakTable<TableColumn, BoundColumn> Columns = new ConditionalWeakTable<TableColumn, BoundColumn>();

        internal static void Remember(BoundColumn column) => Columns.Add(column.Column, column.WithOptions(column.Options?.Clone() ?? PSShaping.Options()));

        private static readonly ConditionalWeakTable<Table, object> Groupings = new ConditionalWeakTable<Table, object>();

        /// <summary>Keeps what a live table groups by, so rows that arrive later join the right group.</summary>
        internal static void RememberGrouping(Table table, object groupBy) {
            Groupings.Remove(table);
            Groupings.Add(table, groupBy);
        }

        /// <summary>The group of an input row, or null when the table has no groups. A row without a value goes under "(none)".</summary>
        /// <param name="table">The live table.</param>
        /// <param name="source">The input row.</param>
        /// <param name="heading">How the heading is written, in the culture of the cells, when that differs from the group.</param>
        internal static string? GroupOf(LiveTable table, object source, out string? heading) {
            heading = null;
            if (!Groupings.TryGetValue(table.Table, out object? groupBy) || groupBy == null) { return null; }
            return GroupBinder.Title(PSObject.AsPSObject(source), groupBy, ShapeOf(table.Table) ?? PSShaping.Options(), out heading) ?? GroupTitles.None;
        }

        // What the columns were built with, such as the culture, or null for a table without bound columns.
        private static ShapeOptions? ShapeOf(Table table) {
            foreach (TableColumn column in table.Columns) {
                if (Columns.TryGetValue(column, out BoundColumn? binding)) { return binding?.Options?.Clone() ?? PSShaping.Options(); }
            }
            return null;
        }

        internal static ConsoleTableRow Project(LiveTable table, object source, string? keyProperty = null) {
            ConsoleTableRow row = ProjectCells(table, source, keyProperty);
            row.Group = GroupOf(table, source, out string? heading);
            row.GroupHeading = heading;
            return row;
        }

        private static ConsoleTableRow ProjectCells(LiveTable table, object source, string? keyProperty) {
            var columns = new List<BoundColumn>(table.Table.Columns.Count);
            ShapeOptions? shape = ShapeOf(table.Table);
            if (shape == null) { return table.Project(source, keyProperty, PSShaping.Options()); }
            foreach (TableColumn column in table.Table.Columns) {
                if (Columns.TryGetValue(column, out BoundColumn? binding) && binding != null) {
                    columns.Add(binding);
                } else {
                    columns.Add(new BoundColumn(column.Id, column, column.Id));
                }
            }
            for (int i = 0; i < columns.Count; i++) { columns[i] = columns[i].WithOptions(shape); }
            object?[] values = PSFormatting.Values(columns, PSObject.AsPSObject(source), shape, ShapeBudget.For(shape), out object? key);
            string? keyName = keyProperty ?? table.KeyProperty;
            if (keyName != null && (!ValueShaper.TryGetField(source, keyName, out key, shape) || key == null || key is FieldError)) {
                throw new ArgumentException("The row has no '" + keyName + "' value to use as its key.", nameof(source));
            }
            if (key is TableCell cell) { key = cell.HasValue ? cell.Value : Text.Markup.Strip(cell.Markup); }
            if (key == null || key is FieldError || key is BudgetExceeded) {
                throw new ArgumentException("The row needs an unformatted first-column value or an explicit KeyProperty for its stable key.", nameof(source));
            }
            return new ConsoleTableRow { Key = PSWidgets.KeyText(key), Values = values };
        }
    }
}
