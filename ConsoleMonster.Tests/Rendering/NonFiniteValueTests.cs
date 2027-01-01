using System;
using System.Linq;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Rendering {
    /// <summary>NaN and infinite values (a rate computed over zero elapsed time) never throw and never print "Infinity" or "NaN".</summary>
    public sealed class NonFiniteValueTests {
        private static string Render(IWidget widget, GlyphTier tier = GlyphTier.Full) {
            return Terminal.RenderText(widget, TerminalProfile.Fixed(60, 20, ColorDepth.TrueColor, tier), Theme.Dark);
        }

        private static void AssertReadable(string text) {
            Assert.DoesNotContain("Infinity", text);
            Assert.DoesNotContain("NaN", text);
            Assert.DoesNotContain("∞", text);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        public void Sparkline_NonFiniteValues_AreSkipped(int height) {
            Sparkline sparkline = new Sparkline { Height = height, Unit = "/s" };
            sparkline.Values(new[] { 1, 2, double.PositiveInfinity, double.NaN, double.NegativeInfinity, 3 });
            AssertReadable(Render(sparkline));
            Assert.Contains("3/s", Render(sparkline));
        }

        [Fact]
        public void Sparkline_NonFiniteMaximumOrNegativeCapacity_DoesNotThrow() {
            Sparkline sparkline = new Sparkline { Maximum = double.NaN, Capacity = -5 };
            sparkline.Values(new[] { 1.0, 2.0, 3.0 });
            AssertReadable(Render(sparkline));
        }

        [Fact]
        public void StackedBar_InfiniteAndNaNSegments_ShowADash() {
            StackedBar bar = new StackedBar();
            bar.Add("passed", 40);
            bar.Add("rate", double.PositiveInfinity);
            bar.Add("unknown", double.NaN);
            string text = Render(bar);
            AssertReadable(text);
            Assert.Contains("—", text);
            Assert.Contains("100%", text);
            string ascii = Render(bar, GlyphTier.Ascii);
            AssertReadable(ascii);
            Assert.DoesNotContain("—", ascii);
        }

        [Fact]
        public void BarChart_InfiniteValue_ShowsADashAndScalesTheRest() {
            BarChart chart = new BarChart();
            chart.Add("dc01", 10);
            chart.Add("dc02", double.PositiveInfinity);
            string text = Render(chart);
            AssertReadable(text);
            Assert.Contains("—", text);
            string ascii = Render(chart, GlyphTier.Ascii);
            AssertReadable(ascii);
            Assert.DoesNotContain("—", ascii);
        }

        [Fact]
        public void LineChart_NonFiniteValuesAndBounds_DoNotThrow() {
            LineChart chart = new LineChart { Height = 6, Maximum = double.NaN, Minimum = double.NegativeInfinity, Unit = "%" };
            chart.Add("cpu", 10);
            chart.Add("cpu", double.PositiveInfinity);
            chart.Add("cpu", double.NaN);
            chart.Add("cpu", 30);
            AssertReadable(Render(chart));

            LineChart extreme = new LineChart { Height = 6 };
            extreme.Add("x", -1e308);
            extreme.Add("x", 1e308);
            AssertReadable(Render(extreme));
        }

        [Fact]
        public void ScatterCharts_RangeWiderThanADouble_KeepsTheMiddleInTheMiddle() {
            LineChart chart = new LineChart { Height = 6, Scatter = true };
            ScatterPlot plot = new ScatterPlot { Height = 6 };
            foreach (double value in new[] { -1e308, 0, 1e308 }) {
                chart.Add("x", value);
                plot.Add(value, value);
            }
            foreach (IWidget widget in new IWidget[] { chart, plot }) {
                string[] rows = Terminal.RenderText(widget, TerminalProfile.Fixed(40, 20, ColorDepth.TrueColor, GlyphTier.Full), Theme.Dark).Replace("\r\n", "\n").Split('\n');
                Assert.Equal(new[] { true, false, true, false, true }, rows.Take(5).Select(row => row.Substring(row.IndexOf('│') + 1).Trim().Length > 0));
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        public void Sparkline_NegativeValues_KeepTheTrend(int height) {
            double[] Heights(params double[] values) {
                Sparkline sparkline = new Sparkline { Height = height, ShowLatest = false }.Values(values);
                string[] rows = Render(sparkline).Replace("\r\n", "\n").Split('\n').Select(row => row.PadRight(60)).ToArray();
                return Enumerable.Range(60 - values.Length, values.Length).Select(x => rows.Sum(row => (double)Math.Max(0, " ▁▂▃▄▅▆▇█".IndexOf(row[x])))).ToArray();
            }
            double[] negative = Heights(-1, -5, -3);
            Assert.True(negative[0] > negative[2] && negative[2] > negative[1] && negative[1] > 0, string.Join(" ", negative));
            double[] mixed = Heights(-5, 0, 5);
            Assert.True(mixed[2] > mixed[1] && mixed[1] > mixed[0] && mixed[0] > 0, string.Join(" ", mixed));
        }

        [Fact]
        public void Histogram_NonFiniteValues_AreSkipped() {
            Histogram histogram = new Histogram(new[] { 0.0, 1, 2, 4 });
            histogram.Add(0.5);
            histogram.Add(double.NaN);
            histogram.Add(double.PositiveInfinity);
            AssertReadable(Render(histogram));
        }

        [Theory]
        [InlineData(0.001, "0.001")]
        [InlineData(-0.004, "-0.004")]
        [InlineData(0.0000015, "1.5e-6")]
        [InlineData(1e-17, "0")]
        [InlineData(1.25, "1.25")]
        [InlineData(950, "950")]
        [InlineData(999.96, "1k")]
        [InlineData(1234, "1.2k")]
        [InlineData(999999, "1M")]
        [InlineData(1e9, "1G")]
        [InlineData(1.5e12, "1.5T")]
        [InlineData(-2.5e6, "-2.5M")]
        public void NumberFormat_Compact_KeepsTheMagnitude(double value, string expected) =>
            Assert.Equal(expected, NumberFormat.Compact(value));

        [Fact]
        public void LineChart_MoreValuesThanColumns_KeepsAShortSpike() {
            LineChart chart = new LineChart { Height = 8 };
            for (int i = 0; i < 500; i++) { chart.Add("cpu", i == 20 ? 100 : 5); }
            string[] rows = Render(chart).Split('\n');
            // The spike is drawn at the top of the plot, near the start: 20 of 500 values in.
            string top = rows[0].Substring(rows[0].IndexOf('│') + 1);
            Assert.InRange(top.TakeWhile(c => c == ' ' || c == '\u2800').Count(), 1, 4);
            Assert.NotEqual(string.Empty, top.Trim(' ', '\u2800', '\r'));
        }

        [Fact]
        public void NumberFormat_NonFinite_NeverPrintsInfinity() {
            Assert.Equal("-", NumberFormat.Compact(double.PositiveInfinity));
            Assert.Equal("-", NumberFormat.Grouped(double.NaN));
            Assert.Equal("-", NumberFormat.Percent(double.NaN));
            Assert.Equal("100%", NumberFormat.Percent(double.PositiveInfinity));
        }
    }
}
