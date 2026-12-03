using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Rendering {
    public sealed class RowsDropByPriorityTests {
        private static string Render(IWidget widget, int width, int height) {
            CellBuffer buffer = new CellBuffer(width, height);
            widget.Render(new Region(buffer), new RenderContext(TerminalProfile.Fixed(width, height, ColorDepth.None, GlyphTier.Ascii), Theme.Dark));
            return buffer.ToPlainText();
        }

        private static Prioritized Box(string title, int rows, int priority) {
            Rows content = new Rows();
            for (int i = 0; i < rows; i++) { content.Add(new TextBlock(title + " " + i)); }
            return new Prioritized(new Panel(content, title), priority, rows + 2);
        }

        [Fact]
        public void Render_TooShort_DropsTheLowestPriorityPanelWhole() {
            Rows rows = new Rows { DropByPriority = true }.Add(Box("low", 3, 10)).Add(Box("high", 3, 90)).Add(new TextBlock("always"));
            string text = Render(rows, 30, 7);
            Assert.DoesNotContain("low", text);
            Assert.Contains("high 2", text);
            Assert.Contains("always", text);
        }

        [Fact]
        public void Render_WithoutTheOption_CutsTheLastRowsAsBefore() {
            Rows rows = new Rows().Add(Box("low", 3, 10)).Add(Box("high", 3, 90));
            string text = Render(rows, 30, 7);
            Assert.Contains("low 2", text);
            Assert.DoesNotContain("high 2", text);
        }

        [Fact]
        public void HeaderBar_NarrowSubtitle_DropsWholeFactsInsteadOfCuttingANumber() {
            HeaderBar bar = new HeaderBar("Nightly checks") { Subtitle = "ad.adatum.com forest assessment · 12 targets · 332 rules" };
            string text = Render(bar, 64, 1);
            Assert.Contains("ad.adatum.com forest assessment * 12 targets", text);
            Assert.DoesNotContain("33", text);
        }
    }
}
