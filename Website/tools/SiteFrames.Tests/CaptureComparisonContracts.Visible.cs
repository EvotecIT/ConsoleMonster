using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using SiteFrames.Capture;
using Xunit;

namespace SiteFrames.Tests {
    public sealed partial class CaptureComparisonContracts {
        [Theory]
        // The first pair draws the same cells with other cursor moves.
        [InlineData("sample.ansi", "ok there\r\n", "ok\u001b[4Gthere\r\n", false)]
        [InlineData("sample.ansi", "ok\r\n", "\u001b[31mok\u001b[0m\r\n", true)]
        [InlineData("sample.ansi", "ok\r\n", "no\r\n", true)]
        public void ARefreshReportsOnlyCellsAReaderSeesDifferently(string file, string before, string after, bool visible) {
            Assert.Equal(visible ? new[] { file } : new string[0], Changed(Run("a", "windows", before, file), Run("b", "windows", after, file)));
        }

        [Fact]
        public void ARefreshComparesTheScreensAScriptedRecordingPausesOn() {
            // The keys arrive in one repaint or two; the paused screen (at 1 s) and the last one are what a reader sees.
            string Typed(string first, string second, string last) => "{\"version\":2,\"width\":20,\"height\":5,\"cm_timing\":\"logical-50ms-with-holds\"}\n"
                + "[0,\"o\",\"" + first + "\"]\n[0.05,\"o\",\"" + second + "\"]\n[1.05,\"o\",\"" + last + "\"]\n";
            string before = Run("a", "windows", Typed("fi", "nd", " done"), "demo.cast");
            Assert.Empty(Changed(before, Run("b", "windows", Typed("f", "ind", " done"), "demo.cast")));
            Assert.Equal(new[] { "demo.cast" }, Changed(before, Run("c", "windows", Typed("fi", "ll", "\\rfind done"), "demo.cast")));
            Assert.Equal(new[] { "demo.cast" }, Changed(before, Run("d", "windows", Typed("fi", "nd", " gone"), "demo.cast")));
        }

        [Fact]
        public void ARefreshLeavesOutMeasurementsAndReportsNewAndRemovedCaptures() {
            string before = Run("a", "windows", Cast("ran in 12 ms"), "measured.cast"), after = Run("b", "windows", Cast("ran in 15 ms"), "measured.cast");
            Assert.Equal(new[] { "measured.cast" }, Changed(before, after));
            File.WriteAllText(Path.Combine(after, CaptureClasses.FileName), new JsonObject {
                ["version"] = 1, ["captures"] = new JsonObject { ["measured.cast"] = new CaptureClasses.LiveMeasured("Real durations.", 2, 10, 0.1, 5).Json() }
            }.ToJsonString());
            Assert.Empty(Changed(before, after));
            File.WriteAllText(Path.Combine(before, "old.ansi"), "old");
            File.WriteAllText(Path.Combine(after, "new.ansi"), "new");
            Assert.Equal(new[] { "new.ansi", "old.ansi" }, Changed(before, after));
        }

        private string[] Changed(string before, string after) {
            string report = Path.Combine(_root, "visible.json");
            Assert.Equal(0, CaptureComparison.VisibleChanges(before, after, report));
            return JsonNode.Parse(File.ReadAllText(report))!["changed"]!.AsArray().Select(c => c!["file"]!.GetValue<string>()).ToArray();
        }
    }
}
