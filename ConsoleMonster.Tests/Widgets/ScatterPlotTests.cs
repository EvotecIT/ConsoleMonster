using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Widgets {
    public sealed class ScatterPlotTests {
        private static string[] Render(ScatterPlot plot, int width, int height, ColorDepth depth, GlyphTier tier) {
            CellBuffer buffer = new CellBuffer(width, height);
            plot.Render(new Region(buffer), new RenderContext(TerminalProfile.Fixed(width, height, depth, tier), Theme.Dark));
            return buffer.ToPlainText().Replace("\r\n", "\n").Split('\n');
        }

        [Fact]
        public void Render_WithoutColour_PlacesStatusPointsByBothValues() {
            ScatterPlot plot = new ScatterPlot { StartLabel = "first", EndLabel = "now" }
                .Add(0, 0, ThemeToken.Pass).Add(10, 10, ThemeToken.Fail);
            string[] lines = Render(plot, 30, 6, ColorDepth.None, GlyphTier.Ascii);
            // The highest y is on the top row at the right end; the lowest is on the last plot row at the left.
            Assert.EndsWith("x", lines[0].TrimEnd());
            Assert.StartsWith("10", lines[0]);
            Assert.Contains("|+", lines[3]);
            Assert.StartsWith("0", lines[3].TrimStart());
            Assert.Contains("first", lines[5]);
            Assert.EndsWith("now", lines[5].TrimEnd());
        }

        [Fact]
        public void Render_WithColour_DrawsProblemPointsOverPassingOnesInTheSameCell() {
            ScatterPlot plot = new ScatterPlot().Add(5, 5, ThemeToken.Fail).Add(5, 5, ThemeToken.Pass);
            CellBuffer buffer = new CellBuffer(20, 5);
            RenderContext context = new RenderContext(TerminalProfile.Fixed(20, 5, ColorDepth.TrueColor, GlyphTier.Full), Theme.Dark);
            plot.Render(new Region(buffer), context);
            Cell[] dots = Enumerable.Range(0, 20).SelectMany(x => Enumerable.Range(0, 5).Select(y => buffer[x, y])).Where(c => c.Glyph.Length > 0 && c.Glyph[0] >= '⠁' && c.Glyph[0] <= '⣿').ToArray();
            Assert.Single(dots);
            Assert.Equal(context.Style(ThemeToken.Fail).Color, dots[0].Style.Color);
        }

        [Fact]
        public void Add_PastCapacity_DropsTheOldestPoints() {
            ScatterPlot plot = new ScatterPlot { Capacity = 3 };
            for (int i = 0; i < 5; i++) { plot.Add(i, i); }
            Assert.Equal(new double[] { 2, 3, 4 }, plot.Points.Select(p => p.X));
        }
    }
}
