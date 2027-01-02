using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Export;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Widgets {
    /// <summary>Charts and totals show the numbers they were given, also when space or digits are short.</summary>
    public sealed class ChartAccuracyTests {
        private static string[] Render(IWidget widget, int width) =>
            Terminal.RenderText(widget, TerminalProfile.Fixed(width, 20, ColorDepth.None, GlyphTier.Ascii).WithCulture(CultureInfo.InvariantCulture), Theme.Dark).Replace("\r\n", "\n").Split('\n');

        [Theory]
        [InlineData(2, "##")]
        [InlineData(3, "#=+")]
        public void StackedBar_MoreSegmentsThanCells_GivesTheCellsToTheLargestShares(int width, string expected) {
            StackedBar bar = new StackedBar { ShowTotal = false, ShowLegend = false }.Add("A", 1000).Add("B", 1).Add("C", 1);
            Assert.Equal(expected, Render(bar, width)[0]);
        }

        [Theory]
        [InlineData(12, "# A 12M 100%")]
        [InlineData(11, "# A 12M")]
        [InlineData(6, "# A")]
        public void StackedBar_NarrowLegend_LeavesOutWholeNumbers(int width, string expected) {
            Assert.Equal(expected, Render(new StackedBar().Add("A", 12345678), width)[1].TrimEnd());
        }

        [Fact]
        public void LineChart_AsPlainText_TellsTheSeriesApart() {
            string Text(double[] first, double[] second) {
                LineChart chart = new LineChart();
                foreach (double value in first) { chart.Add("A", value); }
                foreach (double value in second) { chart.Add("B", value); }
                return chart.ToText(new ExportOptions { Width = 38 });
            }
            Assert.NotEqual(Text(new[] { 1.0, 2, 1 }, new[] { 1.0, 0, 1 }), Text(new[] { 1.0, 0, 1 }, new[] { 1.0, 2, 1 }));
        }

        [Theory]
        [InlineData(GlyphTier.Full, '\u2800', '\u28FF')]
        [InlineData(GlyphTier.Basic, '\u2580', '\u259F')]
        public void LineChart_OneSeriesWithoutColour_KeepsTheFineCanvas(GlyphTier tier, char first, char last) {
            LineChart one = new LineChart().Add("A", 1).Add("A", 4).Add("A", 2);
            LineChart two = new LineChart().Add("A", 1).Add("A", 4).Add("B", 3).Add("B", 2);
            string Text(LineChart chart) => Terminal.RenderText(chart, TerminalProfile.Fixed(40, 20, ColorDepth.None, tier), Theme.Dark);
            Assert.Contains(Text(one), symbol => symbol >= first && symbol <= last);
            Assert.DoesNotContain(Text(two), symbol => symbol >= first && symbol <= last);
        }

        [Fact]
        public void LineChart_MaximumBelowTheValues_StaysTheTopOfTheAxis() {
            LineChart line = new LineChart { Maximum = -10 }.Add("A", 1).Add("A", 2);
            ScatterPlot scatter = new ScatterPlot { Maximum = -10 }.Add(1, 1).Add(2, 2);
            Assert.All(new IWidget[] { line, scatter }, chart => Assert.StartsWith("-10", Render(chart, 30)[0]));
        }

        [Fact]
        public void Axes_ValuesThatRoundToTheSameText_ShowTheirDigits() {
            LineChart line = new LineChart { Minimum = 10000, Unit = "s" }.Add("A", 10001).Add("A", 10003);
            string[] rows = Render(line, 42);
            Assert.StartsWith("10003s", rows[0]);
            Assert.Contains(rows, row => row.StartsWith("10000s", StringComparison.Ordinal));

            Histogram histogram = new Histogram(new[] { 10000, 10000.5, 10001 }).Add(10000);
            Assert.Equal(new[] { "10000", "10000.5", "10001" }, Words(Render(histogram, 42)[6]));
            Assert.Equal(new[] { "10k", "20k" }, Words(Render(new Histogram(new[] { 10000.0, 20000 }), 42)[6]));
            Assert.Equal(new[] { "1E+300", "1.0001E+300" }, Words(Render(new Histogram(new[] { 1e300, 1.0001e300 }), 42)[6]));
        }

        private static string[] Words(string row) => row.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        [Theory]
        [InlineData(1, 100)]
        [InlineData(-1, -100)]
        public void Sparkline_MoreLabelledValuesThanColumns_KeepsAShortSpike(double usual, double spike) {
            Sparkline sparkline = new Sparkline { Height = 4 }.Values(new[] { usual, spike, usual, usual, usual });
            foreach (string label in "ABCDE".Select(letter => letter.ToString())) { sparkline.Labels.Add(label); }
            int width = spike > 0 ? 12 : 11;
            string text = Terminal.RenderText(sparkline, TerminalProfile.Fixed(width, 20, ColorDepth.None, GlyphTier.Full), Theme.Dark).Replace("\r\n", "\n");
            // The first of three columns holds the spike: the only full one above zero, the only low one below it.
            int[] heights = Enumerable.Range(0, 3).Select(x => text.Split('\n').Take(4).Count(row => row.Length > x && row[x] != ' ')).ToArray();
            Assert.Equal(spike > 0 ? new[] { 4, 1, 1 } : new[] { 1, 4, 4 }, heights);
        }

        [Theory]
        [InlineData(ChartType.Bar)]
        [InlineData(ChartType.Stacked)]
        public void Chart_TypedItems_KeepTheirStatus(ChartType type) {
            ChartOptions options = new ChartOptions { Type = type };
            options.Items.Add(new ChartItem("db", 5) { Status = StatusKind.Fail });
            IWidget chart = Chart.Create(options);
            Assert.Equal(StatusKind.Fail, (chart is BarChart bars ? bars.Items : ((StackedBar)chart).Segments)[0].Status);
        }

        // The precise labels 10000 and 10000.001 leave no room for a plot here, and the compact ones are both 10k.
        [Theory]
        [InlineData(null)]
        [InlineData(" requests")]
        public void Axis_LabelsThatDoNotFit_LeaveRoomForThePlot(string? unit) {
            LineChart line = new LineChart { Minimum = 10000, Unit = unit }.Add("A", 10000).Add("A", 10000.001);
            ScatterPlot scatter = new ScatterPlot { Minimum = 10000, Unit = unit }.Add(0, 10000).Add(1, 10000.001);
            Assert.All(new IWidget[] { line, scatter }, chart => {
                string[] rows = Render(chart, 8);
                Assert.DoesNotContain("10", string.Concat(rows));
                Assert.Contains("*", string.Concat(rows));
            });
        }

        private static Table Totals(ColumnAggregate aggregate, params double[] values) {
            Table table = new Table { ShowTotals = true }.Column(new TableColumn("K")).Column(new TableColumn("N") { Aggregate = aggregate });
            foreach (double value in values) { table.Values("a", value); }
            return table;
        }

        private static string Total(ColumnAggregate aggregate, int width, params double[] values) =>
            Render(Totals(aggregate, values), width).Last(row => row.Contains("Total")).Trim('|', ' ').Substring("Total".Length).Trim('|', ' ');

        [Fact]
        public void Totals_OfVeryDifferentNumbers_KeepTheSmallOnes() {
            Assert.Equal("1.25", Total(ColumnAggregate.Sum, 80, 1e16, 1.25, -1e16));
        }

        [Fact]
        public void Totals_OfNumbersStoredAsText_SayWhyThereIsNone() {
            Table table = new Table { ShowTotals = true, AutoTotals = true }.Column(new TableColumn("Name")).Column(new TableColumn("Size"));
            table.Values("a", "10").Values("b", "2.5");
            string text = string.Join("\n", Render(table, 80));
            Assert.Contains("Not in the total: Size", text);
            Assert.DoesNotContain("12.5", text);
        }

        [Fact]
        public void Totals_OfPlainRowsWithNumbers_SayWhyThereIsNone() {
            Table table = new Table { ShowTotals = true, AutoTotals = true }.Column(new TableColumn("Name")).Column(new TableColumn("Size"));
            Assert.Contains("Not in the total: Size", string.Join("\n", Render(table.PlainRow("a", "10").PlainRow("b", "2.5"), 80)));
        }

        [Theory]
        [InlineData(TableBorder.None)]
        [InlineData(TableBorder.Rounded)]
        public void Totals_InATableWithItsOwnWidth_KeepTheWholeNote(TableBorder border) {
            Table table = new Table { ShowTotals = true, AutoTotals = true, Border = border }.Column(new TableColumn("Name") { Width = 4 }).Column(new TableColumn("Size") { Width = 4 });
            table.PlainRow("a", "10").PlainRow("b", "2.5");
            Assert.Contains("Not in the total: Size", string.Join("\n", Render(new Align(table, HorizontalAlignment.Left), 80)));
        }

        [Fact]
        public void Export_OfColumnsWithTheirOwnGaps_GrowsForAllOfThem() {
            Table table = new Table { Border = TableBorder.None };
            foreach (string name in new[] { "First", "Second", "Third" }) { table.Column(new TableColumn(name) { Width = 10, Gap = 60 }); }
            Assert.Contains("value 3", table.Values("value 1", "value 2", "value 3").Values("a", "b", "c").ToText());
        }

        [Fact]
        public void Histogram_OfEqualSamples_HasThemInsideItsRange() {
            foreach (double sample in new[] { 1.8, 1, -1.8, 1e17 }) {
                double[] edges = Histogram.EdgesFor(new[] { sample, sample })!;
                Assert.InRange(sample, edges[0], edges[1]);
            }
        }

        [Fact]
        public void Sizes_ReadTheSameInEveryViewOfAChart() {
            string Accessible(IWidget widget) => Terminal.RenderText(widget, TerminalProfile.Fixed(60, 20, ColorDepth.None, GlyphTier.Ascii).WithCulture(CultureInfo.InvariantCulture).WithAccessibility(true, false), Theme.Dark);
            Assert.Contains("2 KB", Accessible(new ScatterPlot { Unit = "B" }.Add(1, 2048)));
            Assert.Contains("2 KB", Accessible(new LineChart { Unit = "B" }.Add("A", 2048)));
            Assert.Contains("2 KB", string.Join("\n", Render(new Histogram(new double[] { 1024, 2048 }) { Unit = "B" }.Add(1500), 40)));
        }

        [Theory]
        [InlineData(5, "1KB")]
        [InlineData(3, "")]
        public void Sparkline_WithALabelThatNeedsTheWholeWidth_KeepsTheTrend(int width, string label) {
            string row = Render(new Sparkline { Unit = "B" }.Add(1024), width)[0].TrimEnd();
            Assert.EndsWith(label, row);
            Assert.NotEqual(label, row.Trim());
        }

        [Fact]
        public void Sparkline_WithAUnitOfSeveralWords_NeverJoinsThem() {
            for (int width = 1; width < 40; width++) {
                string row = string.Join("\n", Render(new Sparkline { Unit = " requests per second" }.Add(5), width));
                Assert.DoesNotContain("requestsper", row);
            }
        }

        [Fact]
        public void Column_AddedAfterRows_LeavesTheirCellsEmpty() {
            string[] rows = Render(new Table().Column("A").Values(1).Column("B").Values(2, 3), 40);
            string[] Cells(string first) => Assert.Single(rows, row => row.Trim('|', ' ').StartsWith(first, StringComparison.Ordinal)).Trim('|').Split('|').Select(cell => cell.Trim()).ToArray();
            Assert.Equal(new[] { "A", "B" }, Cells("A"));
            Assert.Equal(new[] { "1", "-" }, Cells("1"));
            Assert.Equal(new[] { "2", "3" }, Cells("2"));
        }

        [Fact]
        public void AxisLabels_OfNeighbouringLargeNumbers_StayDifferent() {
            string[] labels = NumberFormat.Ticks(new[] { 100000000000000.1, 100000000000000.2 });
            Assert.NotEqual(labels[0], labels[1]);
        }

        [Fact]
        public void Totals_NearTheLargestDouble_DoNotOverflowOnTheWay() {
            Assert.StartsWith("100", Total(ColumnAggregate.Average, 1000, 1e308, 1e308));
            Assert.StartsWith("100", Total(ColumnAggregate.Sum, 1000, 1e308, 1e308, -1e308));
        }

        [Fact]
        public void LiveTable_SortsMixedNumberTypesByValue() {
            string[] Sorted(params object[] values) {
                LiveTable table = new LiveTable(new Table().Column(new TableColumn("K"))) { SortColumn = 0 };
                for (int i = 0; i < values.Length; i++) { table.Set("row" + i, values[i]); }
                return Render(table, 40).Select(row => new string(row.Where(char.IsDigit).ToArray())).Where(row => row.Length > 0).ToArray();
            }
            Assert.Equal(new[] { "2", "3", "10" }, Sorted((ushort)10, 2, (sbyte)3));
            Assert.Equal(new[] { "9007199254740992", "9007199254740993" }, Sorted(9007199254740993L, 9007199254740992m));
            LiveTable rates = new LiveTable(new Table().Column(new TableColumn("K")).Column(new TableColumn("Name"))) { SortColumn = 0 };
            rates.Set("a", double.PositiveInfinity, "most");
            rates.Set("b", 1, "some");
            rates.Set("c", double.NaN, "none");
            rates.Set("d", double.NegativeInfinity, "least");
            Assert.Equal(new[] { "none", "least", "some", "most" }, Render(rates, 40).SelectMany(row => row.Split('|', ' ')).Where(word => word.Length == 4 && word != "Name" || word == "least"));
        }

        [Fact]
        public void NegativeGaps_AreRefused() {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Rows { Gap = -1 });
            Assert.Throws<ArgumentOutOfRangeException>(() => new Columns { Gap = -1 });
            Assert.Throws<ArgumentOutOfRangeException>(() => new LayoutGrid(2) { ColumnGap = -1 });
            Assert.Throws<ArgumentOutOfRangeException>(() => new LayoutGrid(2) { RowGap = -1 });
        }

        private static readonly string[] AllowedEdges = { "10000", "10001", "10002" };

        // A number that lost its end is another number, and two ends with one label say nothing.
        [Fact]
        public void HistogramEdges_AtEveryWidth_AreWholeAndDifferent() {
            for (int width = 1; width <= 40; width++) {
                string[] labels = Words(Render(new Histogram(new[] { 10000.0, 10001, 10002 }) { Height = 3 }.Add(10000).Add(10001), width).ElementAtOrDefault(3) ?? string.Empty);
                Assert.All(labels, label => Assert.Contains(label, AllowedEdges));
                Assert.Equal(labels.Distinct(), labels);
            }
            Assert.Equal(AllowedEdges, Words(Render(new Histogram(new[] { 10000.0, 10001, 10002 }) { Height = 3 }.Add(10000), 40)[3]));
        }

        [Fact]
        public void HistogramCount_ThatDoesNotFit_IsNeverCut() {
            Histogram histogram = new Histogram(new[] { 0.0, 1, 2 }) { Height = 3 };
            for (int i = 0; i < 12345; i++) { histogram.Add(0.5); }
            for (int width = 1; width <= 40; width++) {
                string first = Render(histogram, width)[0];
                string digits = new string(first.TakeWhile(character => char.IsLetterOrDigit(character) || character == '.').ToArray());
                Assert.Contains(digits, new[] { "", "12345", "12k", "12.3k" });
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("s")]
        public void AxisEnds_AtEveryWidth_AreWholeAndDifferent(string? unit) {
            LineChart line = new LineChart { Minimum = 10000, Unit = unit }.Add("A", 10000).Add("A", 10001);
            ScatterPlot scatter = new ScatterPlot { Minimum = 10000, Unit = unit }.Add(0, 10000).Add(1, 10001);
            foreach (IWidget chart in new IWidget[] { line, scatter }) {
                bool labelled = false;
                for (int width = 1; width <= 40; width++) {
                    string[] rows = Render(chart, width);
                    string[] ends = rows.Where(row => row.Contains('|')).Select(row => row.Substring(0, row.IndexOf('|')).Trim()).Where(text => text.Length > 0).ToArray();
                    Assert.All(ends, end => Assert.Contains(end, new[] { "10000", "10001", "10000" + unit, "10001" + unit }));
                    Assert.Equal(ends.Distinct(), ends);
                    labelled |= ends.Length == 2;
                }
                Assert.True(labelled);
            }
        }

        [Fact]
        public void ChartsWithASingleRow_ShowTheTopLabelWhole() {
            LineChart line = new LineChart { Minimum = 10, Maximum = 200 }.Add("A", 10).Add("A", 200);
            ScatterPlot scatter = new ScatterPlot { Minimum = 10, Maximum = 200 }.Add(0, 10).Add(1, 200);
            Histogram histogram = new Histogram(new[] { 0.0, 1, 2 });
            for (int i = 0; i < 200; i++) { histogram.Add(0.5); }
            RenderContext context = Terminal.CreateContext(TerminalProfile.Fixed(30, 2, ColorDepth.None, GlyphTier.Ascii).WithCulture(CultureInfo.InvariantCulture));
            foreach (IWidget chart in new IWidget[] { line, scatter, histogram }) {
                CellBuffer buffer = new CellBuffer(30, 2);
                chart.Render(new Region(buffer), context);
                Assert.Equal("200", string.Concat(Enumerable.Range(0, 3).Select(x => buffer[x, 0].Glyph)));
            }
        }

        [Fact]
        public void ScatterAxis_NumberLabelsThatDoNotFit_AreLeftOut() {
            ScatterPlot scatter = new ScatterPlot { Minimum = 123456788 }.Add(1, 123456788).Add(2, 123456789);
            Assert.Contains(Render(scatter, 40), row => row.Contains("123456789"));
            for (int width = 1; width <= 40; width++) {
                foreach (Match number in Regex.Matches(string.Join("\n", Render(scatter, width)), @"\d+")) {
                    Assert.Contains(number.Value, new[] { "123456788", "123456789" });
                }
            }
        }

        [Fact]
        public void Totals_OfDecimalsBesideAFraction_KeepWhatTheDecimalSumLoses() {
            Table table = new Table { ShowTotals = true }.Column(new TableColumn("K")).Column(new TableColumn("N") { Aggregate = ColumnAggregate.Sum });
            foreach (object value in new object[] { 1e28m, 0.25m, -1e28m, 0.5 }) { table.Values("x", value); }
            Assert.Contains(" 0.75 ", Render(table, 120).Last(row => row.Contains("Total")));
        }

        // The expected sum is exact integer arithmetic over hundredths, done here without the library.
        [Fact]
        public void Totals_OfAnyMixOfNumbers_EqualTheExactSum() {
            string Sum(IEnumerable<object> values) {
                Table table = new Table { ShowTotals = true }.Column(new TableColumn("K")).Column(new TableColumn("N") { Aggregate = ColumnAggregate.Sum });
                foreach (object value in values) { table.Values("x", value); }
                return Render(table, 120).Last(row => row.Contains("Total")).Trim('|', ' ').Substring("Total".Length).Trim('|', ' ');
            }
            Assert.Equal("0.25", Sum(new object[] { decimal.MaxValue, 0.25m, -decimal.MaxValue }));
            Assert.StartsWith("79,228,162,514,264,337,593,543,950,33", Sum(new object[] { decimal.MaxValue, -0.5 }));
            Random random = new Random(20270101);
            for (int round = 0; round < 200; round++) {
                System.Numerics.BigInteger quarters = 0;
                List<object> values = new List<object> { 0.25 };
                quarters += 1;
                for (int i = random.Next(2, 30); i > 0; i--) {
                    long part = (long)(random.NextDouble() * (1L << random.Next(1, 52))) - (1L << 20);
                    switch (random.Next(4)) {
                        case 0: values.Add(part / 4.0); quarters += part; break;
                        case 1: values.Add(part / 4m); quarters += part; break;
                        case 2: values.Add(part); quarters += new System.Numerics.BigInteger(part) * 4; break;
                        default: values.Add(part * 1e11m); quarters += new System.Numerics.BigInteger(part) * 4 * 100000000000; break;
                    }
                }
                decimal shown = decimal.Parse(Sum(values), NumberStyles.Number, CultureInfo.InvariantCulture);
                Assert.Equal((decimal)quarters, shown * 4);
            }
        }

        [Fact]
        public void Totals_OfMixedNumbers_KeepTheSmallParts() {
            Table table = new Table { ShowTotals = true }.Column(new TableColumn("K")).Column(new TableColumn("N") { Aggregate = ColumnAggregate.Sum });
            foreach (object value in new object[] { 9007199254740993L, 0.5, -9007199254740992L }) { table.Values("x", value); }
            Assert.Contains(" 1.5 ", Render(table, 80).Last(row => row.Contains("Total")));
            Assert.Equal(1e-10, double.Parse(Total(ColumnAggregate.Sum, 80, 1000000, 1e-10, -1000000), CultureInfo.InvariantCulture), 12);
            Assert.Equal("0.3", Total(ColumnAggregate.Sum, 80, 0.1, 0.2));
            Assert.Equal("0.0", Total(ColumnAggregate.Sum, 80, 0.1, 0.2, -0.3));
        }

        [Fact]
        public void DataBars_AfterACellIsReplaced_UseTheNewMaximum() {
            Table table = new Table().Column("Name").Column(new TableColumn("N") { Presenter = new Presenters.DataBarPresenter(barWidth: 10) });
            table.Values("a", 10).Values("b", 20);
            int Bar(string name) => Render(table, 60).Single(row => row.Contains(" " + name + " ")).Count(character => character == '#');
            Assert.Equal(5, Bar("a"));
            table.Rows[1][1] = TableCell.FromValue(100);
            Assert.Equal(1, Bar("a"));
            Assert.Equal(10, Bar("b"));
        }

        [Theory]
        [InlineData(false, 0)]
        [InlineData(true, 0)]
        [InlineData(false, 2)]
        public void RowLimitCountAndTotals_ShowInEveryLayout(bool cards, int recordRows) {
            Table table = new Table { ShowTotals = true, MaxRows = 1, AlwaysCards = cards, RecordViewRows = recordRows }
                .Column(new TableColumn("Name")).Column(new TableColumn("Count") { Aggregate = ColumnAggregate.Sum }).Column(new TableColumn("Site"));
            table.Values("first", 3, "West").Values("second", 4, "East");
            string text = string.Join("\n", Render(table, 60));
            Assert.Contains("first", text);
            Assert.DoesNotContain("second", text);
            Assert.Contains("Showing 1 of 2", text);
            Assert.Contains("7", text);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CardsWithATotalInTheKeyColumn_ShowIt(bool showKey) {
            Table table = new Table { ShowTotals = true, AlwaysCards = true, ShowKeyField = showKey }
                .Column(new TableColumn("Count") { Aggregate = ColumnAggregate.Sum }).Column(new TableColumn("Name"));
            table.Values(30, "first").Values(41, "second");
            Assert.Contains("71", string.Join("\n", Render(table, 60)));
        }
    }
}
