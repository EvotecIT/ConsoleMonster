using System;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Widgets {
    public sealed class ColumnBandRegressionTests {
        private static Table Bands(int rows = 3, bool grouped = false) {
            Table table = new Table { KeepAllColumns = true, RecordViewRows = 0, WrapHeaders = true, Title = "Inventory", Caption = "End of inventory" };
            table.Column(new TableColumn("Key") { IsKey = true });
            table.Column("First observation");
            table.Column("Second observation");
            table.Column("Third observation");
            table.GroupHeadersAsRows = grouped;
            for (int i = 0; i < rows; i++) {
                if (grouped && i % 80 == 0) table.Group("Group " + i);
                table.Values("n" + i, "a" + i, "b" + i, "c" + i);
            }
            return table;
        }

        private static RenderContext Context(int width) => Terminal.CreateContext(
            TerminalProfile.Fixed(width, 4000, ColorDepth.None, GlyphTier.Full), Theme.Dark);

        private static string Draw(Table table) => FrameComposer.Compose(table, 60, 40, Context(60)).ToPlainText();

        [Fact]
        public void Subtotal_CoversTheWholeGroupThatMaxRowsCuts() {
            Table table = new Table { ShowTotals = true, ShowSubtotals = true, MaxRows = 2 };
            table.Column("Name");
            table.Column(new TableColumn("Count") { Aggregate = ColumnAggregate.Sum });
            table.Group("A").Values("a", 1);
            table.Group("B").Values("b", 20).Values("c", 300);
            table.Group("C").Values("d", 4000);

            string text = Draw(table);

            Assert.Contains("320", text);
            Assert.DoesNotContain("4000", text);
        }

        [Fact]
        public void TitleAndCaption_ShowEveryLineOfTheirText() {
            Table table = new Table { Title = "one\ntwo", Caption = "three\nfour" };
            table.Column("A");
            table.Values("1");

            string text = Draw(table);

            Assert.Contains("one two", text);
            Assert.Contains("three four", text);
        }

        // Fields left out before the table was built are named once, whichever layout shows the rest.
        [Theory]
        [InlineData("bands")]
        [InlineData("cards")]
        [InlineData("grouped cards")]
        [InlineData("record")]
        [InlineData("grouped record")]
        public void OmittedFields_AreNamedOnceInEveryLayout(string layout) {
            foreach (bool shown in new[] { true, false }) {
                Table table = Bands(1, layout.StartsWith("grouped", StringComparison.Ordinal));
                table.KeepAllColumns = layout == "bands";
                table.AlwaysCards = layout.EndsWith("cards", StringComparison.Ordinal);
                table.RecordViewRows = layout.EndsWith("record", StringComparison.Ordinal) ? 1 : 0;
                table.OmittedColumns = new[] { "c13", "c14" };
                table.ShowHiddenColumns = shown;
                string text = FrameComposer.RenderBlock(table, 34, Context(34)).ToPlainText();
                Assert.Equal(shown ? 2 : 1, text.Split(new[] { "c13, c14" }, StringSplitOptions.None).Length);
            }
        }

        [Theory]
        [InlineData(26)]
        [InlineData(120)]
        public void ColumnBands_CaptionFollowsEveryGrid(int width) {
            string text = FrameComposer.RenderBlock(Bands(), width, Context(width)).ToPlainText();
            Assert.Equal("End of inventory", text.Split('\n').Last().Trim());
            Assert.Equal(1, text.Split(new[] { "End of inventory" }, StringSplitOptions.None).Length - 1);
        }

        [Theory]
        [InlineData(26, 1)]
        [InlineData(120, 1)]
        [InlineData(26, 3)]
        [InlineData(120, 3)]
        public void ColumnBands_ExplicitCardsWinAtEveryWidth(int width, int rows) {
            Table table = Bands(rows);
            table.AlwaysCards = true;
            table.RecordViewRows = 1;
            string text = FrameComposer.RenderBlock(table, width, Context(width)).ToPlainText();
            table.KeepAllColumns = false;
            table.RecordViewRows = 0;
            string cards = FrameComposer.RenderBlock(table, width, Context(width)).ToPlainText();
            Assert.Equal(cards, text);
            Assert.Contains(rows == 1 ? "1 record" : "3 records", text);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ColumnBands_StreamInBoundedBuffersWithIdenticalOutput(bool grouped) {
            const int width = 26;
            const int limit = 8;
            Table table = Bands(240, grouped);
            RenderContext context = Context(width);
            CellBuffer[] chunks = table.RenderChunks(width, context, limit).ToArray();
            Assert.True(chunks.Length > 30);
            Assert.All(chunks, chunk => Assert.InRange(chunk.Height, 1, limit));
            string streamed = string.Join("\n", chunks.Select(chunk => chunk.ToPlainText()));
            Assert.Equal(FrameComposer.RenderBlock(table, width, context).ToPlainText(), streamed);
            Assert.Contains("c239", streamed);
            Assert.EndsWith("End of inventory", streamed);
        }
    }
}
