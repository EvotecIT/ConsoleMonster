using System;
using System.Globalization;
using System.Threading.Tasks;
using ConsoleMonster.Capabilities;
using ConsoleMonster.CLI.Monitoring;
using ConsoleMonster.Tests.FileSystem;
using Xunit;

namespace ConsoleMonster.CLI.Tests.Monitoring {
    public sealed class MonitoringTests {
        [Fact]
        public async Task RedirectedFollowFiltersCompletedHistoryOnceAndWritesLiteralSafeLines() {
            using var temp = new TempFolder();
            string path = temp.File("job log.txt", "timeout old\nok\n[fail]TIMEOUT[/] \u001b[31mretry\u001b[0m\npending timeout");
            var result = await CmonProcess.Run("", "tail", path, "--follow", "--filter", "timeout", "--lines", "2");
            Assert.Equal(0, result.Code);
            Assert.Empty(result.Error);
            Assert.Equal("[fail]TIMEOUT[/] retry\n", result.Output.Replace("\r\n", "\n"));
        }

        [Fact]
        public async Task RedirectedProcessSnapshotCanSelectTheCallingProcessByPid() {
            string pid = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
            var result = await CmonProcess.Run("", "processes", "--filter", pid);
            Assert.Equal(0, result.Code);
            Assert.Empty(result.Error);
            Assert.Contains(pid, result.Output);
            Assert.DoesNotContain('\u001b', result.Output);
        }

        [Fact]
        public void ProcessSelectionFiltersBeforeRankingByCpuAndKeepsNamesLiteral() {
            var rows = new[] {
                new ProcessSnapshot(1, "other", 2048, TimeSpan.FromSeconds(100)),
                new ProcessSnapshot(2, "worker", 4096, TimeSpan.FromSeconds(1)),
                new ProcessSnapshot(3, "[fail]WORKER[/]", null, TimeSpan.FromSeconds(3))
            };
            var table = ProcessesCommand.Render(rows, "worker", "cpu", 1);
            string text = Terminal.RenderText(table, TerminalProfile.Fixed(100, 12));
            Assert.Contains("[fail]WORKER[/]", text);
            Assert.DoesNotContain("worker", text);
            Assert.DoesNotContain("other", text);
        }

        [Fact]
        public async Task RedirectedDashboardReportsOneHostSnapshotWithUnits() {
            var result = await CmonProcess.Run("", "dashboard");
            Assert.Equal(0, result.Code);
            Assert.Empty(result.Error);
            Assert.Equal(2, result.Output.Split("Uptime").Length);
            Assert.Contains("MiB", result.Output);
            Assert.Contains("CPU time (seconds)", result.Output);
            Assert.DoesNotContain('\u001b', result.Output);
        }
    }
}
