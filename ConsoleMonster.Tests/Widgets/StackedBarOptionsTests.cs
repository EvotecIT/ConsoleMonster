using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Widgets {
    public sealed class StackedBarOptionsTests {
        private static string[] Render(StackedBar bar, ColorDepth depth, out CellBuffer buffer, out RenderContext context) {
            buffer = new CellBuffer(40, 3);
            context = new RenderContext(TerminalProfile.Fixed(40, 3, depth, GlyphTier.Full), Theme.Dark);
            bar.Render(new Region(buffer), context);
            return buffer.ToPlainText().Replace("\r\n", "\n").Split('\n');
        }

        private static StackedBar Results() => new StackedBar { MaxLegendColumns = 1 }
            .Add("passed", 7, ThemeToken.Pass).Add("failed", 3, ThemeToken.Fail);

        [Fact]
        public void Render_WithoutTotal_TheBarTakesTheWholeWidth() {
            StackedBar bar = Results();
            bar.ShowTotal = false;
            string[] lines = Render(bar, ColorDepth.TrueColor, out _, out _);
            Assert.Equal(40, lines[0].TrimEnd().Length);
            Assert.DoesNotContain("10", lines[0]);
        }

        [Fact]
        public void Render_WithoutSwatches_EachStatusRowStartsWithItsSymbol() {
            StackedBar bar = Results();
            bar.ShowSwatches = false;
            string[] lines = Render(bar, ColorDepth.TrueColor, out _, out RenderContext context);
            Assert.StartsWith(context.Glyphs.StatusSymbol(StatusKind.Pass) + " passed", lines[1]);
            Assert.StartsWith(context.Glyphs.StatusSymbol(StatusKind.Fail) + " failed", lines[2]);
        }

        [Fact]
        public void Render_WithoutSwatchesOrColour_KeepsTheSwatchesThatKeyTheBar() {
            StackedBar bar = Results();
            bar.ShowSwatches = false;
            string[] lines = Render(bar, ColorDepth.None, out _, out _);
            Assert.Equal(lines[0][0], lines[1][0]);
        }

        [Fact]
        public void Render_ColorPassing_DrawsThePassingShareInThePassColour() {
            StackedBar bar = Results();
            Render(bar, ColorDepth.TrueColor, out CellBuffer neutral, out RenderContext context);
            bar.ColorPassing = true;
            Render(bar, ColorDepth.TrueColor, out CellBuffer coloured, out _);
            Assert.Equal(context.Style(ThemeToken.Muted).Color, neutral[0, 0].Style.Color);
            Assert.Equal(context.Style(ThemeToken.Pass).Color, coloured[0, 0].Style.Color);
        }

        [Fact]
        public void Render_ValuesThatAddUpToInfinity_KeepTheirShares() {
            StackedBar bar = new StackedBar { MaxLegendColumns = 1, ShowTotal = false }.Add("left", 1e308, ThemeToken.Pass).Add("right", 1e308, ThemeToken.Fail);
            string[] lines = Render(bar, ColorDepth.TrueColor, out CellBuffer buffer, out _);
            Assert.Equal(buffer[0, 0].Style, buffer[19, 0].Style);
            Assert.NotEqual(buffer[19, 0].Style, buffer[20, 0].Style);
            Assert.Contains("50%", lines[1]);
            Assert.Contains("50%", lines[2]);
        }
    }
}
