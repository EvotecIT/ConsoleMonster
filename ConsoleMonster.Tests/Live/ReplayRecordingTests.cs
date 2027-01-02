using System;
using System.IO;
using System.Linq;
using System.Threading;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Live {
    [Collection("Live sessions")]
    public sealed class ReplayRecordingTests {
        [Fact]
        public void ReplayOnASkippedRecordingTargetUsesLogicalTimeAndCapturesEachTimeGroup() {
            var target = ConsoleMonster.Testing.TestTerminal.Target(40, 8);
            target.SkipDelays = true;
            var times = new System.Collections.Generic.List<TimeSpan>();
            var root = new FakeTarget { Rendering = context => times.Add(context.Elapsed) };
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            LiveSession.Replay(root, new[] {
                new LiveEvent("work", "detail", text: "one", time: 60_000),
                new LiveEvent("work", "detail", text: "same instant", time: 60_000),
                new LiveEvent("work", "detail", text: "two", time: 120_000)
            }, new LiveSessionOptions {
                Target = target, CaptureConsole = false, HandleCancelKey = false, PrintFinalState = false,
                TaskbarProgress = false, StreamHeartbeat = TimeSpan.Zero
            }, speed: 2, ct: cancellation.Token);
            Assert.Equal(3, target.Screens.Frames.Count);
            Assert.Equal(new[] { TimeSpan.Zero, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2) }, times.Take(3));
            Assert.Equal(3, root.Events.Count);
        }

        [Fact]
        public void AppendOnlyReplayKeepsLogicalHeartbeatSummariesWithoutAccumulatingViewportFrames() {
            var profile = ConsoleMonster.Capabilities.TerminalProfile.Fixed(40, 8).WithMode(ConsoleMonster.Capabilities.OutputMode.Stream);
            var target = new ConsoleMonster.Output.RecordingTarget(profile) { SkipDelays = true, CaptureViewport = true };
            var root = new FakeTarget { Summary = "state summary" };
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            LiveSession.Replay(root, new[] {
                new LiveEvent("work", "detail", text: "one", time: 60_000),
                new LiveEvent("work", "detail", text: "two", time: 120_000)
            }, new LiveSessionOptions {
                Target = target, CaptureConsole = false, HandleCancelKey = false, PrintFinalState = false,
                TaskbarProgress = false, StreamHeartbeat = TimeSpan.FromMinutes(1)
            }, speed: 2, ct: cancellation.Token);
            Assert.Empty(target.Screens.Frames);
            Assert.Contains("one", target.Text);
            Assert.Contains("two", target.Text);
            Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(target.Text, "state summary").Count);
            Assert.DoesNotContain("\u001b[?1049h", target.Output);
        }

        [Fact]
        public void Recording_RegionSwap_RecordsAPictureAndLaterLiveChanges() {
            RegionWidget slot = new RegionWidget("main", new TextBlock("starting"));
            StringWriter recording = new StringWriter();
            LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
            options.RecordWriter = recording;
            using (LiveSession session = new LiveSession(slot, options)) {
                session.Start();
                StatusList steps = new StatusList("steps");
                steps.Set("deploy", "Deploy", StatusKind.Running);
                session.Region("main").Set(steps);
                session.Post(new LiveEvent("steps", "set", key: "deploy", status: "fail"));
                session.Mark("Deploy failed");
                session.Stop();
            }
            LiveEvent[] events = LiveRecordingReader.Read(new StringReader(recording.ToString())).ToArray();
            LiveEvent[] pictures = events.Where(e => e.WidgetId == "main" && e.Operation == "set").ToArray();
            Assert.True(pictures.Length >= 2, recording.ToString());
            Assert.All(pictures, e => Assert.True(e.IsMarkup));
            Assert.Contains("Deploy", pictures[0].Text);
            Assert.Equal("snapshot", pictures[pictures.Length - 1].Status);
            Assert.Contains(events, e => e.WidgetId == LiveSession.MarkerTarget && e.Text == "Deploy failed");

            // Played back, the region shows the last picture.
            RegionWidget replayed = new RegionWidget("main", new TextBlock("starting"));
            foreach (LiveEvent e in events.Where(e => e.WidgetId == "main")) {
                replayed.Apply(e);
            }
            string text = ConsoleMonster.Export.ConsoleExporter.ToText(ConsoleMonster.Rendering.FrameComposer.Compose(replayed, 40, 3, Terminal.CreateContext(ConsoleMonster.Capabilities.TerminalProfile.Fixed(40, 3), ConsoleMonster.Styling.Theme.Dark)));
            Assert.Contains("Deploy", text);
            Assert.DoesNotContain("starting", text);
        }

        [Fact]
        public void AutoRecord_WritesToTheFolderAndKeepsTheNewestRuns() {
            string folder = Path.Combine(Path.GetTempPath(), "cm-autorecord-" + Guid.NewGuid().ToString("N"));
            try {
                Directory.CreateDirectory(folder);
                for (int i = 0; i < 4; i++) {
                    string old = Path.Combine(folder, "nightly-build-2026010" + i + "-120000.jsonl");
                    File.WriteAllText(old, "{}\n");
                    File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddHours(-10 + i));
                }
                File.WriteAllText(Path.Combine(folder, "keep-me.jsonl"), "{}\n");
                File.WriteAllText(Path.Combine(folder, "nightly-build-notes.jsonl"), "{}\n");
                LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
                options.AutoRecord = 3;
                options.AutoRecordFolder = folder;
                options.RecordingName = "nightly build";
                FakeTarget target = new FakeTarget();
                string? path;
                using (LiveSession session = new LiveSession(target, options)) {
                    session.Start();
                    session.Post(new LiveEvent("work", "advance", value: 1));
                    session.Stop();
                    path = session.RecordingPath;
                }
                Assert.NotNull(path);
                Assert.StartsWith("nightly-build-", Path.GetFileName(path));
                Assert.Single(LiveRecordingReader.Read(new StringReader(File.ReadAllText(path!))));
                string[] kept = Directory.GetFiles(folder, "*.jsonl").Select(Path.GetFileName).OrderBy(n => n).ToArray()!;
                Assert.Equal(new[] { "keep-me.jsonl", "nightly-build-20260102-120000.jsonl", "nightly-build-20260103-120000.jsonl", "nightly-build-notes.jsonl", Path.GetFileName(path)! }.OrderBy(n => n, StringComparer.Ordinal).ToArray(), kept.OrderBy(n => n, StringComparer.Ordinal).ToArray());
            } finally {
                Directory.Delete(folder, true);
            }
        }

        // File names may hold ? and * outside Windows; they stand for themselves, not for other recordings.
        [Fact]
        public void AutoRecord_NameWithAWildcard_LeavesOtherRecordingsAlone() {
            string folder = Path.Combine(Path.GetTempPath(), "cm-autorecord-" + Guid.NewGuid().ToString("N"));
            try {
                Directory.CreateDirectory(folder);
                string other = Path.Combine(folder, "run1-20260101-120000.jsonl");
                File.WriteAllText(other, "{}\n");
                LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
                options.AutoRecord = 1;
                options.AutoRecordFolder = folder;
                options.RecordingName = "run?";
                using (LiveSession session = new LiveSession(new FakeTarget(), options)) { session.Start(); }
                Assert.True(File.Exists(other));
            } finally {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void AutoRecord_StopsGrowingAtTheSizeLimit() {
            StringWriter writer = new StringWriter();
            using (LiveRecorder recorder = new LiveRecorder(writer) { Limit = 200 }) {
                for (int i = 0; i < 50; i++) {
                    recorder.Write(new LiveEvent("work", "advance", value: i + 1, time: i + 1));
                }
                Assert.True(recorder.Truncated);
            }
            Assert.True(writer.ToString().Length < 300);
            Assert.NotEmpty(LiveRecordingReader.Read(new StringReader(writer.ToString())));
        }

        [Fact]
        public void AutoRecord_OffByDefaultAndIgnoredWithRecordPath() {
            LiveSessionOptions options = new LiveSessionOptions();
            Assert.Equal(0, options.AutoRecord);
            options.AutoRecord = -3;
            Assert.Equal(0, options.AutoRecord);
            Assert.Throws<ArgumentOutOfRangeException>(() => options.AutoRecordMaxBytes = 10);
            Assert.EndsWith(Path.Combine("ConsoleMonster", "Recordings"), LiveSessionOptions.DefaultRecordingFolder);
        }

        [Fact]
        public void CancelledReplayLeavesAnExistingRecordingAlone() {
            string path = Path.GetTempFileName();
            try {
                File.WriteAllText(path, "earlier");
                LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
                options.RecordingPath = path;
                Assert.ThrowsAny<OperationCanceledException>(() => LiveSession.Replay(new FakeTarget(), new[] { new LiveEvent("work", "advance") }, options, ct: new CancellationToken(true)));
                Assert.Equal("earlier", File.ReadAllText(path));
            } finally { File.Delete(path); }
        }

        [Fact]
        public void AutoRecord_LimitCountsBytesOfAllRecordingsTogether() {
            string folder = Path.Combine(Path.GetTempPath(), "cm-record-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try {
                string old = Path.Combine(folder, "session-20260101-120000.jsonl");
                File.WriteAllText(old, new string('x', 40_000));
                File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-1));
                LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
                options.AutoRecord = 5;
                options.AutoRecordFolder = folder;
                options.AutoRecordMaxBytes = 65_536;
                using (LiveSession session = new LiveSession(new FakeTarget(), options)) {
                    session.Start();
                    for (int i = 0; i < 40; i++) { session.Post(new LiveEvent("work", "detail", text: new string('ł', 1000))); }
                    session.Stop();
                }
                Assert.InRange(new DirectoryInfo(folder).GetFiles().Sum(file => file.Length), 1, 65_536);
            } finally { Directory.Delete(folder, true); }
        }

        [Fact]
        public void PruningKeepsARecordingAnotherSessionIsWriting() {
            string folder = Path.Combine(Path.GetTempPath(), "cm-record-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try {
                string active = Path.Combine(folder, "session-20260101-120000.jsonl"), finished = Path.Combine(folder, "session-20260101-120001.jsonl");
                File.WriteAllText(finished, "{}");
                using (var writer = new StreamWriter(active)) {
                    LiveSession.PruneRecordings(folder, "session", 0, 65_536);
                    Assert.True(File.Exists(active));
                    Assert.False(File.Exists(finished));
                }
            } finally { Directory.Delete(folder, true); }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void FailedStartLeavesEarlierRecordingsAlone(bool automatic, bool screenFails) {
            string folder = Path.Combine(Path.GetTempPath(), "cm-record-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try {
                string earlier = Path.Combine(folder, "session-20260101-120000.jsonl");
                File.WriteAllText(earlier, "earlier");
                LiveSessionOptions running = LiveSessionTests.Options(new FakeOutput(false));
                running.CaptureConsole = !screenFails;
                FakeOutput output = new FakeOutput();
                if (screenFails) { output.Beginning = () => throw new InvalidOperationException("no screen"); }
                LiveSessionOptions options = LiveSessionTests.Options(output);
                options.CaptureConsole = true;
                if (automatic) {
                    options.AutoRecord = 1;
                    options.AutoRecordFolder = folder;
                } else { options.RecordingPath = earlier; }
                using (LiveSession first = new LiveSession(new FakeLogTarget(), running)) {
                    first.Start();
                    using (LiveSession second = new LiveSession(new FakeLogTarget(), options)) {
                        Assert.Throws<InvalidOperationException>(second.Start);
                    }
                }
                Assert.Equal(earlier, Assert.Single(Directory.GetFiles(folder)));
                Assert.Equal("earlier", File.ReadAllText(earlier));
            } finally { Directory.Delete(folder, true); }
        }

        [Fact]
        public void RecordingReplacesALongerEarlierFile() {
            string path = Path.GetTempFileName();
            try {
                File.WriteAllText(path, new string('x', 10_000));
                LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
                options.RecordingPath = path;
                using (LiveSession session = new LiveSession(new FakeTarget(), options)) {
                    session.Start();
                    session.Post(new LiveEvent("work", "detail", text: "new"));
                }
                Assert.Equal("new", Assert.Single(LiveRecordingReader.Read(new StringReader(File.ReadAllText(path)))).Text);
            } finally { File.Delete(path); }
        }

        [Fact]
        public void Recording_NestedRegions_KeepTheLastChange() {
            long now = 0;
            SharedRecording recording = new SharedRecording();
            LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
            options.Clock = () => TimeSpan.FromMilliseconds(Interlocked.Read(ref now));
            options.RecordWriter = recording;
            using (LiveSession session = new LiveSession(new RegionWidget("outer"), options)) {
                session.Start();
                session.Region("outer").Set(new RegionWidget("inner"));
                session.Region("inner").Set(new LogRegion("log") { ShowElapsed = false });
                recording.WaitForPictures("inner", 1);
                Interlocked.Exchange(ref now, 300);
                recording.WaitForPictures("outer", 2);
                Interlocked.Exchange(ref now, 450);
                session.Post(new LiveEvent("log", "write", text: "FIRST"));
                recording.WaitForPictures("inner", 2);
                Interlocked.Exchange(ref now, 600);
                recording.WaitForPictures("outer", 3);
                session.Post(new LiveEvent("log", "write", text: "NEW"));
            }
            Assert.Contains("NEW", recording.Pictures("outer").Last().Text);
        }

        [Theory]
        [InlineData("left")]
        [InlineData("right")]
        public void WidgetShownInAnotherRegionStaysLiveAndRecorded(string cleared) {
            SharedRecording recording = new SharedRecording();
            LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
            options.Clock = () => TimeSpan.Zero;
            options.RecordWriter = recording;
            LogRegion log = new LogRegion("log") { ShowElapsed = false };
            using (LiveSession session = new LiveSession(new Rows(new RegionWidget("left"), new RegionWidget("right")), options)) {
                session.Start();
                session.Region("left").Set(log);
                session.Region("right").Set(log);
                session.Region(cleared).Clear();
                session.Post(new LiveEvent("log", "write", text: "by name"));
                session.Write("by alias");
                session.Stop();
                Assert.Equal(0, session.EventsDropped);
            }
            Assert.Equal(2, log.TotalLines);
            Assert.Contains("by alias", recording.Pictures(cleared == "left" ? "right" : "left").Last().Text);
        }

        [Fact]
        public void ClearingARegionGivesItsNameBackToTheWidgetThatIsStillShown() {
            LogRegion first = new LogRegion("log"), second = new LogRegion("log");
            using (LiveSession session = new LiveSession(new Rows(new RegionWidget("left"), new RegionWidget("right")), LiveSessionTests.Options(new FakeOutput(false)))) {
                session.Start();
                session.Region("left").Set(first);
                session.Region("right").Set(second);
                session.Region("right").Clear();
                session.Post(new LiveEvent("log", "write", text: "hello"));
                session.Write("again");
                session.Stop();
                Assert.Equal(0, session.EventsDropped);
            }
            Assert.Equal(2, first.TotalLines);
        }

        [Fact]
        public void Recording_StatusCellOfARow_KeepsItsStatus() {
            LiveTable Create() => new LiveTable(new Table().Column("Name").Column("State"), "rows");
            StringWriter recording = new StringWriter();
            LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
            options.RecordWriter = recording;
            LiveTable original = Create();
            using (LiveSession session = new LiveSession(original, options)) {
                session.Start();
                session.Post(new LiveEvent("rows", "add", key: "1") { Payload = new object[] { "db", TableCell.ForStatus(Styling.StatusKind.Fail, "down") } });
            }
            LiveTable replayed = Create();
            foreach (LiveEvent item in LiveRecordingReader.Read(new StringReader(recording.ToString()))) { replayed.Apply(item); }
            string Text(LiveTable table) => Terminal.RenderText(table, ConsoleMonster.Capabilities.TerminalProfile.Fixed(40, 5));
            Assert.Equal(Text(original), Text(replayed));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Recording_KeepsTableRowsFromAnyCollection(bool once) {
            System.Collections.Generic.IEnumerable<int> Once() { yield return 10; yield return 20; }
            System.Collections.Generic.IEnumerator<int> reader = Once().GetEnumerator();
            System.Collections.Generic.IEnumerable<int> Rest() { while (reader.MoveNext()) { yield return reader.Current; } }
            LiveTable Create() => new LiveTable(new Table().Column("A").Column("B"), "rows");
            StringWriter recording = new StringWriter();
            LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
            options.RecordWriter = recording;
            LiveTable original = Create();
            using (LiveSession session = new LiveSession(original, options)) {
                session.Start();
                session.Post(new LiveEvent("rows", "add", key: "1") { Payload = once ? (object)Rest() : new System.Collections.Generic.List<int> { 10, 20 } });
            }
            LiveEvent added = Assert.Single(LiveRecordingReader.Read(new StringReader(recording.ToString())));
            Assert.Equal(new object[] { 10, 20 }, added.Payload);
            LiveTable replayed = Create();
            replayed.Apply(added);
            string Text(LiveTable table) => Terminal.RenderText(table, ConsoleMonster.Capabilities.TerminalProfile.Fixed(40, 5));
            Assert.Contains("20", Text(original));
            Assert.Equal(Text(original), Text(replayed));
        }

        // A recording the test can read while the session writes it.
        private sealed class SharedRecording : StringWriter {
            private readonly object _gate = new object();

            public override void WriteLine(string? value) { lock (_gate) { base.WriteLine(value); } }

            internal LiveEvent[] Pictures(string region) {
                string text;
                lock (_gate) { text = ToString(); }
                return LiveRecordingReader.Read(new StringReader(text)).Where(e => e.WidgetId == region && e.Status == "snapshot").ToArray();
            }

            internal void WaitForPictures(string region, int count) =>
                Assert.True(SpinWait.SpinUntil(() => Pictures(region).Length >= count, TimeSpan.FromSeconds(30)), "No picture " + count + " of " + region);
        }
    }
}
