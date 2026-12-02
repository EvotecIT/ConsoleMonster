using System;
using System.IO;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Output;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Capabilities {
    /// <summary>Redirected and plain profiles, standard error, unknown widths and one marker set for logs.</summary>
    public sealed class RedirectedOutputTests {
        private static TerminalProfile Redirected(int columns = 0) {
            var variables = new System.Collections.Generic.Dictionary<string, string> { ["WT_SESSION"] = "session" };
            if (columns > 0) { variables["COLUMNS"] = columns.ToString(System.Globalization.CultureInfo.InvariantCulture); }
            return new CapabilityDetector(new TerminalEnvironment(variables, isOutputRedirected: true)).Detect();
        }

        private static string Write(Layout.IWidget widget, TerminalProfile profile) {
            StringTerminalWriter writer = new StringTerminalWriter();
            Terminal.Write(widget, profile, writer);
            return writer.ToString();
        }

        [Fact]
        public void WithRedirectedOutput_InteractiveProfile_MatchesWhatDetectionGivesARedirectedStream() {
            TerminalProfile console = TerminalProfile.Fixed(120, 30, ColorDepth.TrueColor, GlyphTier.Full).WithHyperlinks(true);
            TerminalProfile redirected = console.WithRedirectedOutput();
            TerminalProfile detected = Redirected();
            Assert.Equal((detected.Mode, detected.ColorDepth, detected.Glyphs, detected.IsOutputRedirected, detected.SupportsVirtualTerminal, detected.SupportsHyperlinks, detected.IsWidthKnown),
                (redirected.Mode, redirected.ColorDepth, redirected.Glyphs, redirected.IsOutputRedirected, redirected.SupportsVirtualTerminal, redirected.SupportsHyperlinks, redirected.IsWidthKnown));
            TerminalProfile plain = console.WithPlainOutput();
            Assert.Equal((OutputMode.Plain, ColorDepth.None, GlyphTier.Ascii), (plain.Mode, plain.ColorDepth, plain.Glyphs));
        }

        [Fact]
        public void IsWidthKnown_RedirectedOutput_OnlyWithColumnsOrAChosenSize() {
            Assert.False(Redirected().IsWidthKnown);
            Assert.True(Redirected(132).IsWidthKnown);
            Assert.True(Redirected().WithSize(100, 40).IsWidthKnown);
            Assert.True(TerminalProfile.Fixed(80, 24).IsWidthKnown);
        }

        [Fact]
        public void Write_UnknownWidth_KeepsLineWidgetsWholeButLaysOutTablesAtTheDefault() {
            string label = "Development build, not licensed for production: " + new string('x', 120);
            string status = Write(new StatusList().Add(global::ConsoleMonster.Text.Markup.Escape(label), StatusKind.Warn), Redirected());
            Assert.Equal("▲ " + label, status.TrimEnd('\r', '\n'));
            string cut = Write(new StatusList().Add(global::ConsoleMonster.Text.Markup.Escape(label), StatusKind.Warn), Redirected(80));
            Assert.True(cut.TrimEnd('\r', '\n').Length <= 80, cut);
            Table table = new Table().Column("Name").Row(global::ConsoleMonster.Text.Markup.Escape(label));
            foreach (string line in Write(table, Redirected()).Split('\n')) {
                Assert.True(line.TrimEnd('\r').Length <= TerminalProfile.DefaultWidth, line);
            }
        }

        [Fact]
        public void IsWidthKnown_RedirectedProfileWithAConstructorWidth_KeepsThatWidth() {
            TerminalProfile chosen = new TerminalProfile(ColorDepth.None, GlyphTier.Ascii, OutputMode.Stream, width: 60, isOutputRedirected: true);
            Assert.True(chosen.IsWidthKnown);
            string text = Write(new TextBlock(new string('x', 120)), chosen);
            Assert.All(text.Split('\n'), line => Assert.True(line.TrimEnd('\r').Length <= 60, line));
            Assert.False(chosen.WithRedirectedOutput().IsWidthKnown);
        }

        [Fact]
        public void LineWidth_LongLogWithOneVeryLongLine_StaysWithinTheCellBudget() {
            TerminalProfile profile = Redirected();
            string log = string.Join("\n", System.Linq.Enumerable.Repeat("short line", 10000)) + "\n" + new string('y', 16000);
            TextBlock block = new TextBlock(log);
            int width = Terminal.LineWidth(block, profile, Terminal.CreateContext(profile));
            Assert.True((long)width * 10001 <= Terminal.MaxLineCells, width.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.True(width >= profile.Width);
        }

        [Theory]
        [InlineData(Layout.HorizontalAlignment.Center)]
        [InlineData(Layout.HorizontalAlignment.Right)]
        public void Write_UnknownWidth_AlignsTextWithinTheDefaultWidth(Layout.HorizontalAlignment alignment) {
            string text = Write(new TextBlock("Heading") { Alignment = alignment }, Redirected()).TrimEnd('\r', '\n');
            Assert.EndsWith("Heading", text);
            Assert.True(text.Length <= TerminalProfile.DefaultWidth, text.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.True(text.Length > "Heading".Length);
        }

        [Theory]
        [InlineData(GlyphTier.Basic, "▲")]
        [InlineData(GlyphTier.Ascii, "[WARN]")]
        public void StatusMarkers_OneProfile_StatusListTableAndHelperProfilesAgree(GlyphTier tier, string marker) {
            // Within one profile every status column writes the same marker; markers differ only between tiers, so a host
            // that takes WithRedirectedOutput gets the same marker as the library's own redirected output.
            TerminalProfile profile = Redirected().WithGlyphs(tier);
            string list = Write(new StatusList().Add("Development build", StatusKind.Warn), profile);
            string table = Write(new Table().Column("Result").Row(TableCell.ForStatus(StatusKind.Warn, "Development build")), profile);
            Assert.Equal(marker + " Development build", list.TrimEnd('\r', '\n'));
            Assert.Contains(marker + " Development build", table);
            Assert.Equal(Redirected().Glyphs, TerminalProfile.Fixed(120, 30, ColorDepth.TrueColor, GlyphTier.Full).WithRedirectedOutput().Glyphs);
        }

        [Fact]
        public void ErrorTarget_RedirectedStandardError_IsPlainAndKeepsTheConsoleOtherwise() {
            TerminalProfile console = TerminalProfile.Fixed(100, 30, ColorDepth.TrueColor, GlyphTier.Full);
            StringWriter redirected = new StringWriter();
            using (Terminal.Use(Terminal.ErrorTargetFor(redirected, true, console, Theme.Dark))) {
                Terminal.Write(new StatusList().Add("[warn]Development build[/]", StatusKind.Warn));
            }
            Assert.Equal("▲ Development build", redirected.ToString().TrimEnd('\r', '\n'));
            StringWriter terminal = new StringWriter();
            ITerminalTarget target = Terminal.ErrorTargetFor(terminal, false, console, Theme.Dark);
            Assert.Equal((OutputMode.Stream, ColorDepth.TrueColor), (target.Profile.Mode, target.Profile.ColorDepth));
            using (Terminal.Use(target)) {
                Terminal.Write(new StatusList().Add("Development build", StatusKind.Warn));
            }
            Assert.Contains("\u001b[", terminal.ToString());
            Assert.Contains("▲", terminal.ToString());
            Assert.Contains("Development build", terminal.ToString());
        }
    }
}
