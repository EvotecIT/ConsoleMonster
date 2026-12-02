using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Frames;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Widgets;

public sealed class BarCorrectionTests {
    // A share that is there never reads 0%, and one short of the whole never reads 100%.
    [Fact]
    public void StackedBar_TinyAndNearlyWholeShares_ReadAsUnderOneAndOverNinetyNine() {
        var bar = new StackedBar().Add("Passed", 998, ThemeToken.Pass).Add("Failed", 1, ThemeToken.Fail).Add("Errored", 1, ThemeToken.Fail);
        string legend = TestingText(bar);
        Assert.Matches(@"Errored\s+1\s+<1%", legend);
        Assert.Matches(@"Passed\s+998\s+>99%", legend);
        Assert.DoesNotContain(" 0%", legend);
        Assert.Equal("<1%", NumberFormat.Percent(0.004));
        Assert.Equal("0%", NumberFormat.Percent(0));
        Assert.Equal("100%", NumberFormat.Percent(1));
    }

    private static string TestingText(ConsoleMonster.Layout.IWidget widget) => ConsoleMonster.Testing.TestTerminal.RenderText(widget, 100);

    [Fact]
    public void StackedBar_AdjacentEqualStatusFillsHaveOneCellBetweenThem() {
        foreach (ITheme theme in new[] { Theme.Dark, Theme.Light, Theme.ColorBlindSafe }) {
            RenderContext context = Terminal.CreateContext(TerminalProfile.Fixed(60, 10), theme);
            var bar = new StackedBar().Add("Ready", 7).Add("Awaiting reboot", 2, ThemeToken.Warn)
                .Add("Updates queued", 2, ThemeToken.Warn).Add("Failed", 1, ThemeToken.Fail);
            CellBuffer frame = FrameComposer.RenderBlock(bar, 60, context);
            bool Warning(int x) => frame[x, 0].Glyph == "█" && frame[x, 0].Style.Color.Equals(context.Style(ThemeToken.Warn).Color);
            int gap = Assert.Single(Enumerable.Range(1, 55), x => frame[x, 0].Glyph == " " && Warning(x - 1) && Warning(x + 1));
            Assert.Equal(TextDecoration.None, frame[gap, 0].Style.Decoration);
            Assert.Equal(context.Style(ThemeToken.Fail).Color, frame[55, 0].Style.Color);
        }
    }

    [Theory]
    [InlineData(105, 0, 2)]
    [InlineData(60, 0, 3)]
    [InlineData(105, 2, 3)]
    public void StackedBar_LegendFitsItsActualColumnWidths(int width, int limit, int height) {
        var bar = new StackedBar { MaxLegendColumns = limit };
        bar.Add("Ready", 7).Add("Awaiting reboot", 2, ThemeToken.Warn)
            .Add("Updates queued", 2, ThemeToken.Warn).Add("Failed", 1, ThemeToken.Fail);
        CellBuffer frame = FrameComposer.RenderBlock(bar, width, Context());
        Assert.Equal(height, frame.Height);
        foreach (string label in new[] { "Ready", "Awaiting reboot", "Updates queued", "Failed" })
            Assert.Contains(label, frame.ToPlainText());
    }

    private static RenderContext Context(GlyphTier tier = GlyphTier.Full) =>
        Terminal.CreateContext(TerminalProfile.Fixed(80, 24, ColorDepth.TrueColor, tier), Theme.ColorBlindSafe);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BarChart_ZeroStatusCountsAreMuted(bool showValues) {
        RenderContext context = Context();
        var chart = new BarChart { Role = ThemeToken.Fail, ShowValues = showValues }
            .Add("empty", 0).Add("problem", 1);
        var buffer = FrameComposer.RenderBlock(chart, 40, context);
        int markerX = showValues ? 37 : 0;
        Assert.Equal(context.Style(ThemeToken.Muted).Color, buffer[markerX, 0].Style.Color);
        Assert.Equal(context.Style(ThemeToken.Fail).Color, buffer[markerX, 1].Style.Color);
        if (showValues) Assert.Equal(context.Style(ThemeToken.Muted).Color, buffer[39, 0].Style.Color);
    }

    [Theory]
    [InlineData(GlyphTier.Full, "▆")]
    [InlineData(GlyphTier.Basic, "▄")]
    [InlineData(GlyphTier.Ascii, "#")]
    public void Distribution_UsesComparisonBlocksAndBlankRemainder(GlyphTier tier, string glyph) {
        RenderContext context = Context(tier);
        var buffer = FrameComposer.RenderBlock(new Distribution { BarWidth = 8 }.Add("a", 8).Add("b", 4, HealthState.Failing), 30, context);
        Assert.Equal(glyph, buffer[3, 0].Glyph);
        Assert.Equal(glyph, buffer[6, 1].Glyph);
        Assert.Equal(" ", buffer[7, 1].Glyph);
        Assert.Equal(context.Style(ThemeToken.Fail).Color, buffer[3, 1].Style.Color);
        Assert.Equal(TextDecoration.None, buffer[3, 1].Style.Decoration);
    }

    [Theory]
    [InlineData(StatusKind.Fail, ThemeToken.Fail)]
    [InlineData(StatusKind.Warn, ThemeToken.Warn)]
    [InlineData(StatusKind.Pass, ThemeToken.Muted)]
    public void StackedBar_NeutralRoleUsesStatusColorForFillAndSwatch(StatusKind status, ThemeToken expected) {
        RenderContext context = Context();
        var bar = new StackedBar().Add("jobs", 1);
        bar.Segments[0].Status = status;
        var buffer = FrameComposer.RenderBlock(bar, 40, context);
        foreach (int y in new[] { 0, 1 }) {
            Assert.Equal(context.Style(expected).Color, buffer[0, y].Style.Color);
            Assert.Equal(TextDecoration.None, buffer[0, y].Style.Decoration);
        }
        bar.ShowLegend = false;
        Assert.Equal(context.Glyphs.StatusSymbol(status), bar.GetFillMarker(0, context));
    }

    [Fact]
    public void StackedBar_LaterProblemSegmentsKeepOpaqueStatusFillsInColor() {
        var bar = new StackedBar().Add("Compliant", 7).Add("Pending reboot", 2, ThemeToken.Warn)
            .Add("Missing updates", 2, ThemeToken.Warn).Add("Failed", 1, ThemeToken.Fail);
        RenderContext context = Context();
        Assert.Equal("█", bar.GetFillMarker(3, context));
        CellBuffer frame = FrameComposer.RenderBlock(bar, 60, context);
        Assert.Equal("█", frame[55, 0].Glyph);
        Assert.Equal(context.Style(ThemeToken.Fail).Color, frame[55, 0].Style.Color);
        Assert.Equal(TextDecoration.None, frame[55, 0].Style.Decoration);
    }

    [Theory]
    [InlineData(0.025, "    ")]
    [InlineData(0.125, "╸   ")]
    [InlineData(0.625, "━━╸ ")]
    public void LineFill_RetainsMidpointToEvenRoundingAndHalfCap(double fraction, string expected) {
        var buffer = new CellBuffer(4, 1);
        RenderContext context = Context();
        BarDrawer.Draw(new Region(buffer), 0, 0, 4, fraction, context.Style(ThemeToken.Fail), context, false, BarShape.Line);
        Assert.Equal(expected, buffer.GetRowText(0));
        Assert.Equal(TextDecoration.None, buffer[0, 0].Style.Decoration);
    }

    [Theory]
    [InlineData(GlyphTier.Basic, 0.66, 22, 15)]
    [InlineData(GlyphTier.Ascii, 0.66, 22, 14)]
    [InlineData(GlyphTier.Basic, 0.001, 10, 1)]
    [InlineData(GlyphTier.Ascii, 0.001, 10, 0)]
    [InlineData(GlyphTier.Basic, 0.25, 10, 2)]
    [InlineData(GlyphTier.Ascii, 0.25, 10, 2)]
    [InlineData(GlyphTier.Basic, 0.35, 10, 4)]
    [InlineData(GlyphTier.Ascii, 0.35, 10, 3)]
    public void LineFill_BasicAndAsciiRetainTheirPreviousRounding(GlyphTier tier, double fraction, int width, int filled) {
        RenderContext context = Context(tier);
        var buffer = new CellBuffer(width, 1);
        BarDrawer.Draw(new Region(buffer), 0, 0, width, fraction, context.Style(ThemeToken.Fail), context, true, BarShape.Line);
        char fill = tier == GlyphTier.Basic ? '═' : '#';
        char track = tier == GlyphTier.Basic ? '─' : '-';
        Assert.Equal(new string(fill, filled) + new string(track, width - filled), buffer.ToPlainText());
    }

    [Fact]
    public void MarkupBars_PreserveProblemColorWithoutTextDecorations() {
        RenderContext context = Context();
        StyledLine line = context.Markup(BarDrawer.Markup(4, 0.5, "fail", context, true, BarShape.Line)).Lines[0];
        var buffer = new CellBuffer(4, 1);
        new Region(buffer).Write(0, 0, line);
        Assert.Equal(context.Style(ThemeToken.Fail).Color, buffer[0, 0].Style.Color);
        for (int x = 0; x < 4; x++) Assert.Equal(TextDecoration.None, buffer[x, 0].Style.Decoration);
        StyledLine range = context.Markup(FrameBars.Range(0, 1, 4, HealthState.Failing, null, context)).Lines[0];
        new Region(buffer).Write(0, 0, range);
        Assert.Equal(context.Style(ThemeToken.Fail).Color, buffer[0, 0].Style.Color);
        for (int x = 0; x < 4; x++) Assert.Equal(TextDecoration.None, buffer[x, 0].Style.Decoration);
    }
}
