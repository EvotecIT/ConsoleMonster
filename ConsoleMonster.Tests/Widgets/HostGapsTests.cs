using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Help;
using ConsoleMonster.Interactive;
using ConsoleMonster.Styling;
using ConsoleMonster.Testing;
using ConsoleMonster.Tests.Interactive;
using ConsoleMonster.Tests.Rendering;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Widgets {
    /// <summary>Command-line help options, nested status rows, the category grid and secure secrets.</summary>
    public sealed class HostGapsTests {
        internal static HelpView CliHelp() {
            HelpTopic topic = new HelpTopic("run") {
                Synopsis = "Runs an assessment against a forest.",
                CommandLine = new CommandLineHelp { Program = "testimox", Usage = "run [options] <forest>\ntestimox run --list-rules" }
            };
            topic.Parameters.Add(new HelpParameter("forest") { Named = false, Description = "The forest to assess.", Required = true });
            topic.Parameters.Add(new HelpParameter("-report") { Type = "path", ValueOptional = true, Group = "Output", Description = "Writes the HTML report; without a path it goes next to the data." });
            topic.Parameters.Add(new HelpParameter("-format") { Type = "html|word|json", Group = "Output", Description = "The report format.", Default = "html" });
            topic.Parameters.Add(new HelpParameter("-rule") { Syntax = "--rule <name>[,<name>...]", Group = "Selection", Description = "Runs only these rules." });
            topic.Parameters.Add(new HelpParameter("-workers") { Type = "count", Group = "Selection", Description = "The most checks that run at once.", Default = "4" });
            topic.Parameters[3].Aliases.Add("-r");
            return new HelpView(topic);
        }

        [Fact]
        public void CommandLineHelp_GroupsOptionalValuesSyntaxAndProgram_MatchGolden() {
            string text = TestTerminal.RenderText(CliHelp(), 90);
            Golden.Match("help/cli-groups.txt", text);
            Assert.Contains("  testimox run [options] <forest>", text);
            Assert.Contains("  testimox run --list-rules", text);
            Assert.Contains("--report [path]", text);
            Assert.Contains("--format <html|word|json>", text);
            Assert.Contains("--rule <name>[,<name>...]", text);
            Assert.DoesNotContain("-r, --rule", text);
            Assert.True(text.IndexOf("Output") < text.IndexOf("--report") && text.IndexOf("Selection") < text.IndexOf("--workers"), text);
        }

        [Fact]
        public void StatusList_Children_AreIndentedUnderTheParentLabel() {
            StatusList list = new StatusList()
                .Add("Group Policy", StatusKind.Warn, "3 issues")
                .Child("Group Policy", "Default Domain Policy is unlinked")
                .Child("Group Policy", "Two GPOs have no owner", StatusKind.Fail)
                .Add("DNS", StatusKind.Pass);
            string[] lines = TestTerminal.RenderText(list, 60).Split('\n');
            Assert.Equal(4, lines.Length);
            Assert.StartsWith("▲ Group Policy", lines[0]);
            Assert.EndsWith("3 issues", lines[0]);
            Assert.StartsWith("  · Default Domain Policy is unlinked", lines[1]);
            Assert.StartsWith("  ✗ Two GPOs have no owner", lines[2]);
            Assert.StartsWith("✓ DNS", lines[3]);
            Assert.Throws<System.ArgumentException>(() => list.Child("missing", "row"));
        }

        [Fact]
        public void CellMap_Cell_LaysOutNamedRowsAndColumnsKeepingEarlierCells() {
            CellMap map = new CellMap { ShowLegend = false }
                .Cell("Kerberos", "DC01", StatusKind.Pass)
                .Cell("DNS", "DC01", StatusKind.Fail)
                .Cell("Kerberos", "DC02", StatusKind.Warn);
            Assert.Equal(new[] { "DC01", "DC02" }, map.ColumnLabels.ToArray());
            Assert.Equal(new[] { "Kerberos", "DNS" }, map.RowLabels.ToArray());
            Assert.Equal(new[] { StatusKind.Pass, StatusKind.Warn, StatusKind.Fail, StatusKind.None }, Enumerable.Range(0, map.Count).Select(i => map[i]).ToArray());
            Assert.Equal("Kerberos ✓ ▲\nDNS      ✗ ·", TestTerminal.RenderText(map, 40));
        }

        [Fact]
        public void CellMap_ColumnLabels_NameTheColumnsOrNumberThemWithAKeyWhenNarrow() {
            CellMap map = new CellMap { ShowLegend = false, ShowColumnLabels = true };
            foreach (string target in new[] { "DC01", "DC02", "DC03" }) { map.Cell("Kerberos", target, StatusKind.Pass); }
            Assert.Equal("         DC01 DC02 DC03\nKerberos  ✓    ✓    ✓", TestTerminal.RenderText(map, 40));
            Assert.Equal("         1 2 3\nKerberos ✓ ✓ ✓\n1 DC01 · 2 DC02\n3 DC03", TestTerminal.RenderText(map, 20));
        }

        [Fact]
        public void SecretPrompt_ShowSecure_ReturnsAReadOnlySecureString() {
            RecordingSurface surface = new RecordingSurface(60, 10, true);
            SecureString secret = new SecretPrompt("Password").ShowSecure(PromptHarness.Options("\"hunter2\" Enter", surface));
            Assert.True(secret.IsReadOnly());
            System.IntPtr pointer = Marshal.SecureStringToGlobalAllocUnicode(secret);
            try {
                Assert.Equal("hunter2", Marshal.PtrToStringUni(pointer));
            } finally {
                Marshal.ZeroFreeGlobalAllocUnicode(pointer);
            }
        }
    }
}
