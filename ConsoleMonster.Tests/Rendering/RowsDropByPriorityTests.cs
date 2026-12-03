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
        public void Render_PrioritizedMinimum_HoldsForAutoAndFractionRowsThatFit() {
            // Each panel's content measures one row; its minimum asks for the whole box.
            Rows rows = new Rows { DropByPriority = true }
                .Add(new Prioritized(new Panel(new TextBlock("auto"), "auto"), 50, 4), LayoutSize.Auto)
                .Add(new Prioritized(new Panel(new TextBlock("first"), "first"), 50, 5), LayoutSize.Fraction(1))
                .Add(new Prioritized(new Panel(new TextBlock("second"), "second"), 50, 1), LayoutSize.Fraction(9));
            string[] lines = Render(rows, 30, 14).Replace("\r\n", "\n").Split('\n');
            int first = System.Array.FindIndex(lines, line => line.Contains("first"));
            int second = System.Array.FindIndex(lines, line => line.Contains("second"));
            Assert.Equal(4, first);
            Assert.Equal(9, second);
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
