using System;
using System.Linq;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Rendering {
    /// <summary>Numbers in a column share the decimals the column needs (at most two), so the separators line up.</summary>
    public sealed class ColumnDecimalsTests {
        private static string[] Render(Table table, string culture = "en-US") {
            return TableShowcaseGoldenTests.WithInvariantCulture(() => {
                table.Presentation = new PresentationOptions { Culture = System.Globalization.CultureInfo.GetCultureInfo(culture) };
                return Terminal.RenderText(table, TerminalProfile.Fixed(60, 30, ColorDepth.None, GlyphTier.Full), Theme.Dark);
            }).Replace("\r\n", "\n").Split('\n');
        }

        private static Table Numbers(params object[] values) {
            Table table = new Table { Border = TableBorder.Rounded, RecordViewRows = 0 };
            table.Column(new TableColumn("Name"));
            table.Column(new TableColumn("Value"));
            for (int i = 0; i < values.Length; i++) {
                table.Values("row" + i, values[i]);
            }
            return table;
        }

        private static string Cell(string[] lines, string row) {
            string line = lines.First(l => l.Contains(row + " "));
            return line.Split('│')[2].Trim();
        }

        [Fact]
        public void Column_OneDecimalNeeded_EveryNumberShowsOne() {
            string[] lines = Render(Numbers(7.0, 11.7, 344.4));
            Assert.Equal("7.0", Cell(lines, "row0"));
            Assert.Equal("11.7", Cell(lines, "row1"));
            Assert.Equal("344.4", Cell(lines, "row2"));
        }

        [Fact]
        public void Column_DecimalsAreCappedAtTwo_AndFollowTheCulture() {
            string[] lines = Render(Numbers(3.14159, 2.0, 1234.5), "pl-PL");
            Assert.Equal("3,14", Cell(lines, "row0"));
            Assert.Equal("2,00", Cell(lines, "row1"));
            Assert.Equal("1 234,50", Cell(lines, "row2"));
        }

        [Fact]
        public void Column_WholeNumbersAndIntegers_ShowNoDecimals() {
            string[] lines = Render(Numbers(12.0, 3, 1500L));
            Assert.Equal("12", Cell(lines, "row0"));
            Assert.Equal("3", Cell(lines, "row1"));
            Assert.Equal("1,500", Cell(lines, "row2"));
        }

        [Fact]
        public void Column_NumbersBeyondDoublePrecision_KeepEveryDigit() {
            string[] lines = Render(Numbers(9007199254740993L, 9007199254740992L, ulong.MaxValue));
            Assert.Equal("9,007,199,254,740,993", Cell(lines, "row0"));
            Assert.Equal("9,007,199,254,740,992", Cell(lines, "row1"));
            Assert.Equal("18,446,744,073,709,551,615", Cell(lines, "row2"));
            Assert.Equal("12,345,678,901,234,567.89", Cell(Render(Numbers(12345678901234567.89m)), "row0"));
        }

        [Fact]
        public void Column_NonZeroNumbersTooSmallForTheDecimals_DoNotShowAsZero() {
            string[] lines = Render(Numbers(0.004, 0.0000001, -0.004m, 0));
            Assert.Equal("0.004", Cell(lines, "row0"));
            Assert.Equal("0.0000001", Cell(lines, "row1"));
            Assert.Equal("-0.004", Cell(lines, "row2"));
            Assert.Matches("^0(\\.0+)?$", Cell(lines, "row3"));
        }

        [Fact]
        public void Totals_LargeIntegers_AddExactly() {
            Table table = new Table { Border = TableBorder.Rounded, ShowTotals = true, RecordViewRows = 0 };
            table.Column(new TableColumn("Name") { IsKey = true });
            table.Column(new TableColumn("Value") { Aggregate = ColumnAggregate.Sum, Presenter = CellPresenters.Number });
            table.Values("a", 9007199254740993L);
            table.Values("b", 2L);
            Assert.Equal("9,007,199,254,740,995", Cell(Render(table), "Total"));
        }

        [Fact]
        public void Totals_AverageBelowADecimalsPrecision_IsNotZero() {
            Table table = new Table { Border = TableBorder.Rounded, ShowTotals = true, RecordViewRows = 0 };
            table.Column(new TableColumn("Name") { IsKey = true });
            table.Column(new TableColumn("Value") { Aggregate = ColumnAggregate.Average, Presenter = new NumberPresenter(decimals: 30) });
            table.Values("a", 0.0000000000000000000000000001m);
            table.Values("b", 0m);
            Assert.Equal("0.000000000000000000000000000050", Cell(Render(table), "Total"));
        }

        [Theory]
        [InlineData(1e-10, 2e-10, 0.0, "3E-10")]
        [InlineData(1e-10, 0.5, -0.5, "1E-10")]
        [InlineData(0.1, 0.2, -0.3, "0")]
        [InlineData(0.7, 0.1, 0.2, "1")]
        public void Totals_KeepSmallValuesAndDropRoundingNoise(double first, double second, double third, string expected) {
            Table table = new Table { Border = TableBorder.Rounded, ShowTotals = true, RecordViewRows = 0 };
            table.Column(new TableColumn("Name") { IsKey = true });
            table.Column(new TableColumn("Value") { Aggregate = ColumnAggregate.Sum });
            foreach (double value in new[] { first, second, third }) { table.Values("row", value); }
            Assert.Equal(expected, System.Text.RegularExpressions.Regex.Replace(Cell(Render(table), "Total"), "\\.0+$", ""));
        }

        [Fact]
        public void Totals_AverageOfTheLargestDecimal_DoesNotOverflow() {
            Table table = new Table { Border = TableBorder.Rounded, ShowTotals = true, RecordViewRows = 0 };
            table.Column(new TableColumn("Name") { IsKey = true });
            table.Column(new TableColumn("Value") { Aggregate = ColumnAggregate.Average, Presenter = new NumberPresenter(decimals: 0) });
            table.Values("a", decimal.MaxValue);
            table.Values("b", 0m);
            Assert.Equal("39614081257132168796771975168", Cell(Render(table), "Total").Replace(",", ""));
        }

        [Fact]
        public void Column_SeparatorsLineUp() {
            string[] lines = Render(Numbers(0.5, 120.25, 9.0));
            int[] positions = new[] { "row0", "row1", "row2" }.Select(row => lines.First(l => l.Contains(row + " ")).IndexOf('.')).ToArray();
            Assert.All(positions, position => Assert.Equal(positions[0], position));
        }

        [Fact]
        public void Column_HugeNumbers_RenderWithoutDecimals() {
            // Larger than a decimal can hold: no crash, and the other values keep the column's decimals.
            Assert.Contains(Render(Numbers(double.MaxValue, float.MaxValue)), line => line.Contains("row1"));
            string[] lines = Render(Numbers(1e20, 2.5));
            Assert.Equal("2.5", Cell(lines, "row1"));
            Assert.EndsWith(".0", Cell(lines, "row0"));
        }

        [Fact]
        public void Column_NumericText_KeepsItsDecimals() {
            Table table = Numbers("1.5", "2.75", "3");
            table.Columns[1].Presenter = new NumberPresenter();
            string[] lines = Render(table);
            Assert.Equal("1.50", Cell(lines, "row0"));
            Assert.Equal("2.75", Cell(lines, "row1"));
            Assert.Equal("3.00", Cell(lines, "row2"));
        }

        [Theory]
        [InlineData(1e30, 0)]
        [InlineData("1.5", 1)]
        [InlineData("2", 0)]
        [InlineData(7.0, 0)]
        [InlineData(11.7, 1)]
        [InlineData(3.14159, 2)]
        [InlineData(2.996, 0)]
        [InlineData(5, 0)]
        public void DecimalsNeeded_RoundsToTwoFirst(object value, int expected) {
            Assert.Equal(expected, PresenterContext.DecimalsNeeded(value));
        }
    }
}
