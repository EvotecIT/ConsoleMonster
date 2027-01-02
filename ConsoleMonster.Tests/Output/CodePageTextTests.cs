using System.Collections.Generic;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Output {
    public sealed class CodePageTextTests {
        [Fact]
        public void RedirectedOutputOnALegacyCodePageKeepsTextThatCodePageCanEncode() {
            string text = Capture(Redirected(852));

            // The parent decodes code page 852, which holds these letters but not the box-drawing rule glyph.
            Assert.Contains("Zażółć", text);
            Assert.Contains("--", text);
            Assert.DoesNotContain("─", text);
        }

        // The tier is for ConsoleMonster's own marks; what somebody wrote stays, also where the font cannot show it.
        [Theory]
        [InlineData("ascii")]
        [InlineData("basic")]
        public void ExplicitTierKeepsTheCallersText(string tier) {
            string text = Capture(Redirected(65001, new Dictionary<string, string> { ["CONSOLEMONSTER_GLYPHS"] = tier }), "Zażółć 東京 🚀 ✅");

            Assert.Contains("Zażółć 東京 🚀 ✅", text);
        }

        [Fact]
        public void StreamedLongTableKeepsTextThatCodePageCanEncode() {
            TerminalProfile profile = Redirected(852);
            Table table = new Table().Column("Name");
            for (int i = 0; i <= Terminal.StreamingRowThreshold; i++) table.Row("Zażółć");
            StringTerminalWriter writer = new StringTerminalWriter();

            using (ITerminalOutput output = Terminal.CreateOutput(profile, writer)) {
                foreach (CellBuffer block in Terminal.RenderChunks(table, profile.Width, Terminal.CreateContext(profile))) output.WriteBlock(block);
            }

            string text = writer.ToString();
            Assert.Contains("Zażółć", text);
            Assert.DoesNotContain("Zazolc", text);
        }

        private static TerminalProfile Redirected(int codePage, Dictionary<string, string>? variables = null) {
#if NET
            // Legacy code pages need the provider on .NET; PowerShell and most console hosts register it.
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
            return new CapabilityDetector(new TerminalEnvironment(variables ?? new Dictionary<string, string>(), isWindows: true,
                isOutputRedirected: true, isConsoleHandle: false).WithOutputCodePage(codePage)).Detect();
        }

        private static string Capture(TerminalProfile profile, string title = "Zażółć") {
            StringTerminalWriter writer = new StringTerminalWriter();
            using (ITerminalOutput output = Terminal.CreateOutput(profile, writer)) {
                output.WriteBlock(Terminal.Render(new Rule(title), profile));
            }
            return writer.ToString();
        }

        [Fact]
        public void RedirectedUnicodeOutputKeepsTextInAnyScriptAndDrawsWithTheBasicGlyphs() {
            StringTerminalWriter writer = new StringTerminalWriter();
            TerminalProfile profile = Redirected(65001);
            using (ITerminalOutput output = Terminal.CreateOutput(profile, writer)) {
                output.WriteBlock(Terminal.Render(new Table().Column("Name").Column("Note").Row("東京", "🦜 ✅ Łódź"), profile));
            }
            string text = writer.ToString();
            Assert.Contains("東京", text);
            Assert.Contains("🦜 ✅", text);
            Assert.DoesNotContain("╭", text);
        }
    }
}
