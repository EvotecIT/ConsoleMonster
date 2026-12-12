using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.CLI.Showcase;
using ConsoleMonster.Interactive;
using ConsoleMonster.Live;
using ConsoleMonster.Testing;
using ConsoleMonster.Tests.FileSystem;
using Xunit;

namespace ConsoleMonster.CLI.Tests.Showcase {
    public sealed class ShowcaseTests {
        [Fact]
        public async Task Diff_RedirectedFileOutputReportsChangesAndHonoursWhitespaceAndContext() {
            using var temp = new TempFolder();
            string a = temp.File("old config", "context line\r\nport=443\r\n");
            string b = temp.File("new config", "context line\nport = 443\n");
            var changed = await CmonProcess.Run("", "diff", a, b, "--context", "0");
            Assert.Equal(1, changed.Code);
            Assert.Empty(changed.Error);
            Assert.DoesNotContain("context line", changed.Output);
            Assert.Contains("port=443", changed.Output);
            Assert.Contains("port = 443", changed.Output);
            Assert.DoesNotContain('\u001b', changed.Output);

            var same = await CmonProcess.Run("", "diff", a, b, "--ignore-whitespace");
            Assert.Equal(0, same.Code);
            Assert.Contains("No changes", same.Output);
        }

        [Fact]
        public async Task Diff_ReadsVirtualTextEvenWhenTheReportedLengthIsZero() {
            if (!OperatingSystem.IsLinux() || !File.Exists("/proc/version")) { return; }
            using var temp = new TempFolder();
            string empty = temp.File("empty", "");
            var changed = await CmonProcess.Run("", "diff", "/proc/version", empty);
            Assert.Equal(1, changed.Code);
            Assert.Contains("Linux", changed.Output);
        }

        [Fact]
        public async Task Diff_DirectoriesShowBinaryChangesAndEmptyFoldersInRelativePathOrder() {
            using var temp = new TempFolder();
            string a = temp.Folder("original");
            string b = temp.Folder("updated");
            temp.File("original/identical.dat");
            temp.File("updated/identical.dat");
            temp.File("original/child/a.bin", "\0a");
            temp.File("updated/child/a.bin", "\0b");
            temp.Folder("original/old");
            temp.File("updated/new.txt");
            var result = await CmonProcess.Run("", "diff", a, b);
            Assert.Equal(1, result.Code);
            Assert.Empty(result.Error);
            Assert.Contains("1 added, 1 removed, 1 changed", result.Output);
            Assert.Contains("child/a.bin", result.Output);
            Assert.Contains("old/", result.Output);
            Assert.Contains("new.txt", result.Output);
            Assert.DoesNotContain("identical.dat", result.Output);
            Assert.True(result.Output.IndexOf("child/a.bin", StringComparison.Ordinal) < result.Output.IndexOf("new.txt", StringComparison.Ordinal));
            Assert.True(result.Output.IndexOf("new.txt", StringComparison.Ordinal) < result.Output.IndexOf("old/", StringComparison.Ordinal));
            Assert.Equal("\0a", File.ReadAllText(temp.Combine("original", "child", "a.bin")));
        }

        [Fact]
        public async Task Diff_LinkIsAnEntryAndCannotBeUsedAsAnInputParent() {
            using var temp = new TempFolder();
            string a = temp.Folder("original");
            string b = temp.Folder("updated");
            string target = temp.File("other/outside.txt");
            string link = temp.Combine("original", "alias");
            FileOperationSafetyTests.LinkDirectory(link, temp.Combine("other"));
            try {
                var directory = await CmonProcess.Run("", "diff", a, b);
                Assert.Equal(1, directory.Code);
                Assert.Contains("alias (link)", directory.Output);
                Assert.DoesNotContain("outside.txt", directory.Output);
                var throughLink = await CmonProcess.Run("", "diff", Path.Combine(link, "outside.txt"), target);
                Assert.Equal(2, throughLink.Code);
                Assert.Contains("link", throughLink.Error);
                Assert.Empty(throughLink.Output);
            } finally { Directory.Delete(link); }
        }

        [Fact]
        public async Task Diff_OversizedFileIsAnErrorRatherThanADifference() {
            using var temp = new TempFolder();
            var result = await CmonProcess.Run("", "diff", temp.File("small"), temp.File("large", new string('x', 256 * 1024 + 1)));
            Assert.Equal(2, result.Code);
            Assert.Empty(result.Output);
            Assert.Contains("256 KiB", result.Error);
        }

        [Fact]
        public async Task Demo_RedirectionPrintsAllExamplesWithoutWaitingForInput() {
            var result = await CmonProcess.Run("", "demo");
            Assert.Equal(0, result.Code);
            Assert.Empty(result.Error);
            Assert.DoesNotContain('\u001b', result.Output);
            Assert.Contains("09:20", result.Output);
            Assert.Contains("CPU utilisation", result.Output);
            Assert.Contains("Orders runbook", result.Output);
            Assert.Contains("Proposed configuration", result.Output);
        }

        [Theory]
        [InlineData("Ctrl+PageDown Ctrl+PageDown Escape", "Settings", "Health checks passed")]
        [InlineData("Ctrl+PageDown Ctrl+PageDown Ctrl+PageDown Escape", "Runbook", "Orders runbook")]
        public void Demo_TabNavigationShowsTheSelectedComponent(string keys, string tab, string content) {
            // The live renderer can coalesce intermediate keys. Each run always draws the final selection.
            var capture = new ScreenCapture(100, 26);
            var interactive = TestTerminal.Interactive(keys, capture);
            interactive.Target = TestTerminal.Target();
            var options = new ConsoleAppOptions {
                Interactive = interactive, Live = new LiveSessionOptions { CaptureConsole = false, TaskbarProgress = false }
            };
            var result = DemoCommand.Browse(options, CancellationToken.None);
            Assert.Equal(tab, result["Example"]);
            Assert.Contains(content, capture.LastFrame!.ToPlainText());
        }
    }
}
