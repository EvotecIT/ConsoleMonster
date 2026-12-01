using System;
using System.Collections.Generic;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Styling;
using ConsoleMonster.TestRuns;
using Xunit;

namespace ConsoleMonster.Tests {
    /// <summary>Heartbeat lines for append-only output and the Azure Pipelines progress command.</summary>
    public sealed class ProgressHeartbeatTests {
        private TimeSpan _now;

        private ProgressHeartbeat Heartbeat(List<string> lines) => new ProgressHeartbeat("Tests", lines.Add, () => _now) { Glyphs = GlyphTier.Ascii };

        [Fact]
        public void Update_ByTime_WritesOncePerInterval() {
            using IDisposable provider = ContinuousIntegration.UseProvider(ContinuousIntegrationProvider.None);
            List<string> lines = new List<string>();
            ProgressHeartbeat heartbeat = Heartbeat(lines);
            Assert.False(heartbeat.Update(10, 400));
            _now = TimeSpan.FromSeconds(31);
            Assert.True(heartbeat.Update(120, 400, "3 failed"));
            _now = TimeSpan.FromSeconds(50);
            Assert.False(heartbeat.Update(200, 400));
            _now = TimeSpan.FromSeconds(61);
            Assert.True(heartbeat.Update(210, 400));
            Assert.Equal(new[] { "Tests: 120/400 (30%) | 3 failed | 00:00:31", "Tests: 210/400 (52%) | 00:01:01" }, lines);
        }

        [Fact]
        public void Update_ByCount_WritesEveryNItemsWithoutWaiting() {
            using IDisposable provider = ContinuousIntegration.UseProvider(ContinuousIntegrationProvider.None);
            List<string> lines = new List<string>();
            ProgressHeartbeat heartbeat = Heartbeat(lines).Every(50).Interval(TimeSpan.Zero);
            for (int done = 1; done <= 120; done++) {
                heartbeat.Update(done);
            }
            Assert.Equal(new[] { "Tests: 50 | 00:00:00", "Tests: 100 | 00:00:00" }, lines);
            Assert.Equal(2, heartbeat.Beats);
        }

        [Fact]
        public void Beat_Azure_AlsoMovesTheTaskProgress() {
            using IDisposable provider = ContinuousIntegration.UseProvider(ContinuousIntegrationProvider.Azure);
            List<string> lines = new List<string>();
            Heartbeat(lines).Beat(3, 4);
            Assert.Equal(new[] { "Tests: 3/4 (75%) | 00:00:00", "##vso[task.setprogress value=75;]Tests" }, lines);
        }

        [Theory]
        [InlineData(ContinuousIntegrationProvider.GitHub)]
        [InlineData(ContinuousIntegrationProvider.GitLab)]
        [InlineData(ContinuousIntegrationProvider.None)]
        public void ReportProgress_ProvidersWithoutAProgressCommand_WriteNothing(ContinuousIntegrationProvider kind) {
            using IDisposable provider = ContinuousIntegration.UseProvider(kind);
            List<string> lines = new List<string>();
            Assert.False(ContinuousIntegration.ReportProgress(40, "Tests", lines.Add));
            Assert.Empty(lines);
        }

        [Fact]
        public void ReportProgress_Azure_EscapesTheLabel() {
            using IDisposable provider = ContinuousIntegration.UseProvider(ContinuousIntegrationProvider.Azure);
            List<string> lines = new List<string>();
            Assert.True(ContinuousIntegration.ReportProgress(100, "a;b]c", lines.Add));
            Assert.Equal("##vso[task.setprogress value=100;]a%3Bb%5Dc", lines[0]);
            Assert.Throws<ArgumentOutOfRangeException>(() => ContinuousIntegration.ReportProgress(101));
        }

        [Fact]
        public void TestRunHeartbeat_ListsOnlyTheProblemsSoFar() {
            using IDisposable provider = ContinuousIntegration.UseProvider(ContinuousIntegrationProvider.None);
            TestRun run = new TestRun(() => TimeSpan.Zero);
            run.Discovered(8);
            run.TestFinished(new TestRecord("a", "ok", StatusKind.Pass));
            run.TestFinished(new TestRecord("a", "bad", StatusKind.Fail));
            run.TestFinished(new TestRecord("a", "threw", StatusKind.Error));
            List<string> lines = new List<string>();
            ProgressHeartbeat heartbeat = new ProgressHeartbeat("Tests", lines.Add, () => _now).Interval(TimeSpan.Zero).Every(1);
            Assert.True(TestRunText.Heartbeat(heartbeat, run.Snapshot(), GlyphSet.Ascii));
            Assert.Equal("Tests: 3/8 (37%) | 1 failed | 1 errored | 00:00:00", lines[0]);
        }

        // A long test writes nothing, so the timer has to: it writes while nothing finishes and stops when disposed.
        [Fact]
        public void HeartbeatTimer_NothingFinishes_StillWritesAndStopsWhenDisposed() {
            using IDisposable provider = ContinuousIntegration.UseProvider(ContinuousIntegrationProvider.None);
            List<string> lines = new List<string>();
            ProgressHeartbeat heartbeat = new ProgressHeartbeat("Tests", lines.Add) { Glyphs = GlyphTier.Ascii, Interval = TimeSpan.FromMilliseconds(20) };
            HeartbeatTimer timer = new HeartbeatTimer(TimeSpan.FromMilliseconds(10), () => heartbeat.Update(0, 5));
            Assert.True(System.Threading.SpinWait.SpinUntil(() => { int count = 0; timer.Run(() => count = lines.Count); return count >= 2; }, 5000));
            timer.Dispose();
            int written = lines.Count;
            System.Threading.Thread.Sleep(100);
            Assert.Equal(written, lines.Count);
            Assert.StartsWith("Tests: 0/5 (0%)", lines[0]);
            timer.Run(() => lines.Add("after"));
            Assert.DoesNotContain("after", lines);
        }
    }
}
