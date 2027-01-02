using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Rendering {
    public sealed partial class BehaviourContractTests {
        [Theory]
        [InlineData("area")]
        [InlineData("area burst")]
        [InlineData("line")]
        public void EditableProjection_UsesDisplayCellsAndPreservesOriginalPositions(string entry) {
            var context = new RenderContext(TerminalProfile.Fixed(20, 6, ColorDepth.TrueColor, GlyphTier.Ascii), Theme.Dark);
            var caret = new CaretSlot();
            if (entry.StartsWith("area", StringComparison.Ordinal)) {
                var editor = new TextAreaEditor("界abc");
                var area = new TextArea(editor, caret) { Height = 3 };
                CellBuffer frame = FrameComposer.Compose(area, 6, 3, context); // Four cells after the leading bar.
                Assert.Contains("界ab", frame.GetRowText(0));
                Assert.Contains("c", frame.GetRowText(1));
                Assert.Equal(new[] { 0, 3 }, editor.Rows[0]);
                Assert.Equal(new[] { 3, 4 }, editor.Rows[1]);
                Assert.Equal(3, caret.Caret!.Value.X);
                Assert.Equal(1, caret.Caret.Value.Y);
                if (entry == "area burst") {
                    // Prompts/dialogs also dispatch straight to the editor between drawn frames.
                    editor.Text = string.Empty;
                    Assert.True(editor.Handle(InputEvent.Paste("界abc")));
                    Assert.True(editor.Handle(InputEvent.Press(ConsoleKey.UpArrow)));
                    Assert.Equal(0, editor.Caret);
                    Assert.True(editor.Handle(InputEvent.Press(ConsoleKey.DownArrow)));
                    Assert.Equal(4, editor.Caret);
                }
                Assert.True(area.HandleInput(InputEvent.Press(ConsoleKey.UpArrow), context));
                Assert.Equal(0, editor.Caret); // Column one cannot split the two cells of 界.
                Assert.True(area.HandleInput(InputEvent.Press(ConsoleKey.DownArrow), context));
                Assert.Equal(4, editor.Caret);
                Assert.True(area.HandleInput(InputEvent.Press(ConsoleKey.Backspace), context));
                Assert.Equal("界ab", editor.Text);
            } else {
                var editor = new LineEditor("界a");
                var input = new TextInput(editor, caret);
                CellBuffer frame = FrameComposer.Compose(input, 6, 1, context);
                Assert.Contains("界a", frame.GetRowText(0));
                Assert.Equal(3, caret.Caret!.Value.X);
                Assert.True(input.HandleInput(InputEvent.Press(ConsoleKey.LeftArrow), context));
                Assert.True(input.HandleInput(InputEvent.Character('X'), context));
                Assert.Equal("界Xa", editor.Text);
            }
        }

        public static IEnumerable<object[]> PrintedUriCases() {
            foreach (string entry in new[] { "markup", "rich", "presenter", "markdown fallback" })
                foreach (bool addressLabel in new[] { false, true })
                    foreach (GlyphTier tier in new[] { GlyphTier.Ascii, GlyphTier.Basic }) {
                        yield return new object[] { entry, addressLabel, tier, "https://example.test/Łódź/東京" };
                        yield return new object[] { entry, addressLabel, tier, "https://例え.テスト/报告" };
                    }
        }

        [Theory]
        [MemberData(nameof(PrintedUriCases))]
        public void PrintedLinks_PreserveTheDestinationInReducedTiers(string entry, bool addressLabel, GlyphTier tier, string address) {
            string label = addressLabel ? address : "Straße";
            var rich = new RichTextBuilder().AppendLink(label, address).Build();
            IWidget widget = entry == "markup" ? TextBlock.FromMarkup("[link=" + address + "]" + label + "[/]")
                : entry == "rich" ? rich
                : entry == "presenter" ? new Table().Column(new TableColumn("Resource") { Presenter = new LinkPresenter(_ => label) }).Values(address)
                : new MarkdownText(rich);
            var profile = TerminalProfile.Fixed(240, 12, ColorDepth.None, tier, tier == GlyphTier.Ascii ? OutputMode.Plain : OutputMode.Stream);
            string output = FrameComposer.RenderBlock(widget, 240, new RenderContext(profile, Theme.Dark)).ToPlainText();
            Assert.Contains(address, output);
            if (!addressLabel) Assert.Contains("Straße", output);
        }

        [Fact]
        public void WideTabLabels_KeepTheirTextAndMouseBoundsAligned() {
            var tabs = new Tabs().Add("界界", new TextBlock("First")).Add("Next", new TextBlock("Second"));
            var context = new RenderContext(TerminalProfile.Fixed(30, 3, ColorDepth.None, GlyphTier.Ascii), Theme.Dark);
            CellBuffer frame = FrameComposer.Compose(tabs, 30, 3, context);
            Assert.StartsWith(" 界界  Next ", frame.GetRowText(0));
            Assert.StartsWith("======------", frame.GetRowText(1));
            Assert.True(((IAppInputContainer)tabs).HandleContainerInput(InputEvent.Mouse(5, 0), null));
            Assert.Equal(0, tabs.SelectedIndex);
            Assert.True(((IAppInputContainer)tabs).HandleContainerInput(InputEvent.Mouse(7, 0), null));
            Assert.Equal(1, tabs.SelectedIndex);
            Assert.StartsWith("------======", FrameComposer.Compose(tabs, 30, 3, context).GetRowText(1));
        }
    }
}
