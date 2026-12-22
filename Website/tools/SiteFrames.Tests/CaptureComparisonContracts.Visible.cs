using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ConsoleMonster.Styling;
using SiteFrames.Capture;
using SiteFrames.Frames;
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
        public void APausedScreenIsComparedInTheColoursItsPageShows() {
            // The page's own dark foreground, spelled out in one recording and left to the terminal in the other.
            string Held(string style) => "{\"version\":2,\"width\":20,\"height\":5,\"cm_timing\":\"logical-50ms-with-holds\"}\n"
                + "[0,\"o\",\"" + style + "find\"]\n[1,\"o\",\" done\"]\n";
            Color shown = Color.FromHex(Screen.Dark.Foreground);
            shown.ToRgb(out byte r, out byte g, out byte b);
            string before = Run("a", "windows", Held(""), "demo.cast"), after = Run("b", "windows", Held("\\u001b[38;2;" + r + ";" + g + ";" + b + "m"), "demo.cast");
            Assert.Equal(new[] { "demo.cast" }, Changed(before, after));
            foreach (string run in new[] { before, after }) { Change(run, manifest => manifest["files"]!["demo.cast"]!["screen"] = "dark"); }
            Assert.Empty(Changed(before, after));
        }

        [Fact]
        public void AProposalKeepsOnlyWhatLooksDifferentFromTheReleaseAndTheDefaultBranch() {
            string measured = Cast("ran in 12 ms"), remeasured = Cast("ran in 15 ms");
            string released = Captures("released", "3.2.2", "old", "old", "ok there\r\n", measured);
            // The default branch already has the new merged.ansi.
            string current = Captures("current", "3.2.2", "old", "new", "ok there\r\n", measured);
            string captures = Captures("captures", "3.2.3", "new", "new", "ok\u001b[4Gthere\r\n", remeasured);
            Assert.Equal(new[] { "fresh.ansi" }, Proposed(released, current, captures));
            Assert.Equal("new", File.ReadAllText(Path.Combine(captures, "fresh.ansi")));
            foreach (string kept in new[] { "merged.ansi", "encoded.ansi", "measured.cast" }) {
                Assert.Equal(File.ReadAllText(Path.Combine(released, kept)), File.ReadAllText(Path.Combine(captures, kept)));
            }
            JsonNode versions = Json(captures, "versions.json")["captures"]!, receipt = Json(captures, "run.json")["files"]!;
            Assert.Equal(new[] { "encoded.ansi 3.2.2", "fresh.ansi 3.2.3", "measured.cast 3.2.2", "merged.ansi 3.2.2" },
                versions.AsObject().Select(v => v.Key + " " + v.Value!.GetValue<string>()));
            Assert.Equal(CaptureRun.Hash(File.ReadAllBytes(Path.Combine(captures, "encoded.ansi"))), receipt["encoded.ansi"]!["sha256"]!.GetValue<string>());

            // Merged, the same refresh proposes nothing and leaves the released folder; measurements come back on request.
            string merged = Captures("merged", "3.2.3", "new", "new", "ok there\r\n", measured);
            string rerun = Captures("rerun", "3.2.3", "new", "new", "ok\u001b[4Gthere\r\n", remeasured);
            Assert.Empty(Proposed(released, merged, rerun));
            foreach (string file in Directory.GetFiles(released).Select(f => Path.GetFileName(f)!)) {
                Assert.Equal(JsonOrText(released, file), JsonOrText(rerun, file));
            }
            string asked = Captures("asked", "3.2.3", "new", "new", "ok there\r\n", remeasured);
            Assert.Equal(new[] { "measured.cast" }, Proposed(released, merged, asked, true));
        }

        private string Captures(string name, string version, string fresh, string merged, string encoded, string measured) {
            var files = new (string Name, string Text)[] { ("encoded.ansi", encoded), ("fresh.ansi", fresh), ("measured.cast", measured), ("merged.ansi", merged) };
            string root = "";
            JsonObject receipts = new JsonObject(), versions = new JsonObject(), sources = new JsonObject();
            foreach ((string file, string text) in files) {
                root = Run(name, "windows", text, file);
                receipts[file] = Json(root, "run.json")["files"]![file]!.DeepClone();
                versions[file] = version;
                sources[file] = "stamp-" + version;
            }
            Change(root, manifest => manifest["files"] = receipts);
            File.WriteAllText(Path.Combine(root, "versions.json"), new JsonObject { ["captures"] = versions }.ToJsonString());
            File.WriteAllText(Path.Combine(root, "sources.json"), sources.ToJsonString());
            File.WriteAllText(Path.Combine(root, CaptureClasses.FileName), new JsonObject {
                ["version"] = 1, ["captures"] = new JsonObject { ["measured.cast"] = new CaptureClasses.LiveMeasured("Real durations.", 2, 10, 0.1, 5).Json() }
            }.ToJsonString());
            return root;
        }

        private string[] Proposed(string released, string current, string captures, bool measurements = false) {
            string report = Path.Combine(_root, "proposed.json");
            Assert.Equal(0, CaptureComparison.ProposeChanges(released, current, captures, report, measurements));
            return JsonNode.Parse(File.ReadAllText(report))!["proposed"]!.AsArray().Select(c => c!["file"]!.GetValue<string>()).ToArray();
        }

        private static JsonNode Json(string root, string file) => JsonNode.Parse(File.ReadAllText(Path.Combine(root, file)))!;

        private static string JsonOrText(string root, string file) => file.EndsWith(".json") ? Json(root, file).ToJsonString() : File.ReadAllText(Path.Combine(root, file));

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
