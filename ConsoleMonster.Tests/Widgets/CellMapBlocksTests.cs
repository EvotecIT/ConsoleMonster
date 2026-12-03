using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Widgets {
    public sealed class CellMapBlocksTests {
        private static CellBuffer Render(CellMap map, ColorDepth depth, GlyphTier tier, out RenderContext context) {
            CellBuffer buffer = new CellBuffer(10, 1);
            context = new RenderContext(TerminalProfile.Fixed(10, 1, depth, tier), Theme.Dark);
            map.Render(new Region(buffer), context);
            return buffer;
        }

        [Fact]
        public void Render_BlocksWithColour_DrawsOutcomesAsBarsAndQueuedItemsAsTheTrack() {
            CellMap map = new CellMap { Gap = 0, Blocks = true, ShowLegend = false };
            map.Add(StatusKind.Pass); map.Add(StatusKind.Fail); map.Add(StatusKind.Pending);
            CellBuffer buffer = Render(map, ColorDepth.TrueColor, GlyphTier.Full, out RenderContext context);
            Assert.Equal("▆▆" + context.Glyphs.Get(Glyph.BarTrack), buffer.ToPlainText().TrimEnd());
            Assert.Equal(context.Style(StatusKind.Fail).Color, buffer[1, 0].Style.Color);
            Assert.Equal(context.Style(ThemeToken.Subtle).Color, buffer[2, 0].Style.Color);
        }

        [Fact]
        public void Render_BlocksWithoutColour_KeepsTheStatusSymbols() {
            CellMap map = new CellMap { Gap = 0, Blocks = true, ShowLegend = false };
            map.Add(StatusKind.Pass); map.Add(StatusKind.Fail);
            Assert.Equal("+x", Render(map, ColorDepth.None, GlyphTier.Ascii, out _).ToPlainText().TrimEnd());
        }
    }
}
