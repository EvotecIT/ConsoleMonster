using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using Xunit;

namespace ConsoleMonster.Tests.Rendering {
    /// <summary>Contracts of live VT rendering: diffing, synchronized frames, a corner that never scrolls, clean restore.</summary>
    public sealed class VtOutputTests {
        private static readonly TerminalProfile Profile = TerminalProfile.Fixed(20, 5, ColorDepth.TrueColor, GlyphTier.Full);

        [Fact]
        public void UnchangedFrameWritesNoCells() {
            StringTerminalWriter writer = new StringTerminalWriter();
            using (VtOutput output = new VtOutput(writer, Profile, false)) {
                CellBuffer frame = new CellBuffer(20, 5);
                frame.Write(0, 0, "hello", new Style(Color.FromRgb(1, 2, 3)));
                output.BeginLive();
                output.RenderFrame(frame);
                writer.Clear();
                output.RenderFrame(frame);
                Assert.Equal("\u001b[?2026h\u001b[0m\u001b[?2026l", writer.ToString());
            }
        }

        [Fact]
        public void ChangedCellIsRewrittenAtItsPositionOnly() {
            StringTerminalWriter writer = new StringTerminalWriter();
            using (VtOutput output = new VtOutput(writer, Profile.WithColorDepth(ColorDepth.None), false)) {
                CellBuffer frame = new CellBuffer(20, 5);
                frame.Write(0, 2, "count: 1", Style.Plain);
                output.BeginLive();
                output.RenderFrame(frame);
                writer.Clear();
                frame.Write(7, 2, "2", Style.Plain);
                output.RenderFrame(frame);
                Assert.Equal("\u001b[?2026h\u001b[3;8H2\u001b[?2026l", writer.ToString());
            }
        }

        [Theory]
        [InlineData("abcdefghijklmnopqrs╯")]
        [InlineData("──────────────────█╯")]
        public void BottomRightCellIsDrawnWithoutScrolling(string bottom) {
            StringTerminalWriter writer = new StringTerminalWriter();
            using (VtOutput output = new VtOutput(writer, Profile.WithColorDepth(ColorDepth.None), false)) {
                CellBuffer frame = new CellBuffer(20, 5);
                frame.Write(0, 0, "top", Style.Plain);
                frame.Write(0, 4, bottom, Style.Plain);
                FakeVtScreen screen = new FakeVtScreen(20, 5, glyph => 1) { WrapsAtOnce = true };
                output.RenderFrame(frame);
                screen.Feed(writer.ToString());
                Assert.Equal("top", screen.Row(0));
                Assert.Equal(bottom, screen.Row(4));

                writer.Clear();
                frame.Write(19, 4, "x", Style.Plain);
                output.RenderFrame(frame);
                screen.Feed(writer.ToString());
                Assert.Equal("top", screen.Row(0));
                Assert.Equal(bottom.Replace('╯', 'x'), screen.Row(4));
            }
        }

        [Fact]
        public void BottomRightCorner_BothCellsKeepTheirOwnStyles() {
            StringTerminalWriter writer = new StringTerminalWriter();
            using (VtOutput output = new VtOutput(writer, Profile.WithColorDepth(ColorDepth.Ansi16), false)) {
                CellBuffer frame = new CellBuffer(20, 5);
                frame.Write(18, 4, "a", new Style(Color.FromAnsi16(1)));
                frame.Write(19, 4, "b", new Style(Color.FromAnsi16(2), decoration: TextDecoration.Underline));
                output.RenderFrame(frame);
                ConsoleMonster.Sessions.VtScreen screen = new ConsoleMonster.Sessions.VtScreen(20, 5);
                screen.Feed(writer.ToString());
                CellBuffer drawn = screen.Snapshot();
                foreach (int x in new[] { 18, 19 }) {
                    Assert.Equal(frame[x, 4].Glyph, drawn[x, 4].Glyph);
                    Assert.Equal(frame[x, 4].Style, drawn[x, 4].Style);
                }
            }
        }

        // A terminal may draw these wider than measured, which would reach the corner and scroll. The corner is blank instead,
        // and nothing of the glyph that was there before stays behind.
        [Theory]
        [InlineData("abcdefghijklmnopqrs▲", "abcdefghijklmnopqrs")]
        [InlineData("abcdefghijklmnopqr界", "abcdefghijklmnopqr")]
        [InlineData("abcdefghijklmnopq界╯", "abcdefghijklmnopq界")]
        public void BottomRightCellIsBlankWhenItsGlyphMayBeWider(string bottom, string shown) {
            StringTerminalWriter writer = new StringTerminalWriter();
            using (VtOutput output = new VtOutput(writer, Profile.WithColorDepth(ColorDepth.None), false)) {
                CellBuffer frame = new CellBuffer(20, 5);
                frame.Write(0, 0, "top", Style.Plain);
                frame.Write(0, 4, "abcdefghijklmnopqrs╯", Style.Plain);
                FakeVtScreen screen = new FakeVtScreen(20, 5, glyph => glyph == "▲" || glyph == "界" ? 2 : 1) { WrapsAtOnce = true };
                output.RenderFrame(frame);
                frame.Write(0, 4, bottom, Style.Plain);
                output.RenderFrame(frame);
                screen.Feed(writer.ToString());
                Assert.Empty(screen.Scrollback);
                Assert.Equal("top", screen.Row(0));
                Assert.Equal(shown, screen.Row(4));

                writer.Clear();
                frame.Write(0, 4, "abcdefghijklmnopqrs╯", Style.Plain);
                output.RenderFrame(frame);
                screen.Feed(writer.ToString());
                Assert.Equal("abcdefghijklmnopqrs╯", screen.Row(4));
            }
        }

        [Fact]
        public void EndLiveRestoresCursorScreenAndAttributesOnce() {
            StringTerminalWriter writer = new StringTerminalWriter();
            VtOutput output = new VtOutput(writer, Profile, false);
            output.BeginLive();
            writer.Clear();
            output.EndLive();
            output.EndLive();
            output.Dispose();
            Assert.Equal("\u001b[?2026l\u001b[?1049l\u001b[0m\u001b[?25h\r\n", writer.ToString());
        }

        [Fact]
        public void FrameDiffMergesNearbyChangesAndKeepsWideGraphemesWhole() {
            CellBuffer before = new CellBuffer(20, 1);
            CellBuffer after = new CellBuffer(20, 1);
            after.Write(2, 0, "a", Style.Plain);
            after.Write(5, 0, "b", Style.Plain);
            after.Write(15, 0, "日", Style.Plain);
            List<DiffRun> runs = FrameDiff.Compute(before, after, 4);
            Assert.Equal(2, runs.Count);
            Assert.Equal(2, runs[0].Start);
            Assert.Equal(4, runs[0].Length);
            Assert.Equal(15, runs[1].Start);
            Assert.Equal(2, runs[1].Length);
        }
    }
}
