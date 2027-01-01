using System;
using System.Collections.Generic;
using ConsoleMonster.Widgets;
using ConsoleMonster.Export;
using ConsoleMonster.Live;
using Xunit;

namespace ConsoleMonster.Tests.Widgets {
    public sealed class LiveTableInputTests {
        [Fact]
        public void InputRows_UseStableKeysAndColumnKeysRatherThanDisplayHeaders() {
            var model = new Table().Column(new TableColumn("Display name") { Key = "Name" }).Column(new TableColumn("Count"));
            var table = new LiveTable(model) { KeyProperty = "Id" };
            table.Add(new Dictionary<string, object?> { ["Id"] = "one", ["Name"] = "first", ["Count"] = 2 });
            table.Add(new Dictionary<string, object?> { ["Id"] = "one", ["Name"] = "changed", ["Count"] = 5 });
            Assert.Equal(new[] { "one" }, table.Keys);
            Assert.Throws<ArgumentException>(() => table.Add(new Dictionary<string, object?> { ["Name"] = "no key" }));
            Assert.Equal(new[] { "one" }, table.Keys);
        }

        [Fact]
        public void ChangedSortAndRowLimit_ApplyToRowsAlreadyRead() {
            var table = new LiveTable(new Table().Column("Name").Column("Count"));
            table.Set("c", "c", 3);
            table.Set("a", "a", 1);
            table.Set("b", "b", 2);
            Assert.Equal(new[] { "c", "a", "b" }, table.Keys);
            table.SortColumn = 1;
            Assert.Equal(new[] { "a", "b", "c" }, table.Keys);
            table.SortDescending = true;
            Assert.Equal(new[] { "c", "b", "a" }, table.Keys);
            table.SortColumn = null;
            Assert.Equal(new[] { "c", "a", "b" }, table.Keys);
            table.SortColumn = 1;
            table.MaxRows = 2;
            Assert.Equal(new[] { "b", "a" }, table.Keys);
        }

        [Fact]
        public void GroupedRows_StayInTheirGroupAndNewRowsJoinTheirs() {
            var table = new LiveTable(new Table().Column("Name")) { SortGroups = true };
            LiveTableHandle rows = table.Handle(new ImmediateDispatcher(table));
            rows.AddRow("a", "a1");
            rows.SetGroup("a", "West");
            rows.AddRow("b", "b1");
            rows.SetGroup("b", "East");
            rows.AddRow("c", "c1");
            rows.UpdateRow("a", "a2");
            rows.Update(new WidgetUpdate { Row = new ConsoleTableRow { Key = "d", Values = new object?[] { "d1" }, Group = "east" } });
            Assert.Equal(new[] { "b", "d", "a", "c" }, table.Keys);
            string text = ConsoleExporter.ToText(table, new ExportOptions { Width = 60 });
            int at = 0;
            foreach (string part in new[] { "East", "b1", "d1", "West", "a2", "(none)", "c1" }) {
                int found = text.IndexOf(part, at, StringComparison.Ordinal);
                Assert.True(found >= at, part + " is out of order in:\n" + text);
                at = found;
            }
        }

        [Fact]
        public void GroupOrder_DoesNotDependOnTheCulture() {
            var original = System.Globalization.CultureInfo.CurrentCulture;
            try {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("en-US");
                var table = new LiveTable(new Table().Column("Name")) { SortGroups = true };
                LiveTableHandle rows = table.Handle(new ImmediateDispatcher(table));
                foreach (string group in new[] { "\u00e4", "Z", "b" }) { rows.AddRow(group, group); rows.SetGroup(group, group); }
                Assert.Equal(new[] { "b", "Z", "\u00e4" }, table.Keys);
            } finally { System.Globalization.CultureInfo.CurrentCulture = original; }
        }

        [Fact]
        public void RowsAddedAfterARender_StillSetTheColumnDecimals() {
            var table = new Table().Column("Name").Column("Value");
            table.Values("a", 7.0);
            var options = new ExportOptions { Width = 60, Culture = System.Globalization.CultureInfo.InvariantCulture };
            Assert.DoesNotContain("7.0", ConsoleExporter.ToText(table, options));
            table.Values("b", 11.7);
            Assert.Contains("7.0", ConsoleExporter.ToText(table, options));
            table.ClearRows();
            table.Values("a", 7.0);
            Assert.DoesNotContain("7.0", ConsoleExporter.ToText(table, options));
        }

        [Fact]
        public void KeysThatDifferOnlyInMilliseconds_KeepTheirRows() {
            var table = new LiveTable(new Table().Column("At").Column("Count"));
            var midnight = new DateTime(2026, 1, 1);
            for (int i = 1; i <= 2; i++) { table.Add(new Dictionary<string, object?> { ["At"] = midnight.AddMilliseconds(i), ["Count"] = i }); }
            table.Add(new Dictionary<string, object?> { ["At"] = midnight.AddMilliseconds(2), ["Count"] = 3 });
            Assert.Equal(2, table.Keys.Count);
        }

        [Fact]
        public void TypedCells_SortAndNarrateByTheirValue() {
            var table = new LiveTable(new Table().Column("Name").Column("Count")) { SortColumn = 1 };
            LiveTableHandle rows = table.Handle(new ImmediateDispatcher(table));
            rows.AddRow("a", "a", TableCell.FromValue(42));
            rows.AddRow("b", "b", TableCell.FromValue(3));
            rows.AddRow("c", "c", 7);
            Assert.Equal(new[] { "b", "c", "a" }, table.Keys);
            Assert.Equal("a  42", table.Describe(new LiveEvent("table", "add", "a")));
        }

        [Fact]
        public void FractionalKey_IsTheSameInEveryCulture() {
            System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("pl-PL");
            try {
                var table = new LiveTable(new Table().Column("Id").Column("Name")) { KeyProperty = "Id" };
                table.Add(new Dictionary<string, object?> { ["Id"] = 1.5, ["Name"] = "first" });
                Assert.Equal(new[] { "1.5" }, table.Keys);
                Assert.True(table.Remove("1.5"));
            } finally { System.Globalization.CultureInfo.CurrentCulture = before; }
        }
    }
}
