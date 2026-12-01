using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Frames;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Testing;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Live {
    /// <summary>Assessment dashboards: new outcomes, workers, the category × target map and host sections.</summary>
    public sealed class RunDashboardSectionTests {
        private static TimeSpan _now;

        // Two categories on three targets.
        private static RunTracker Tracker() {
            _now = TimeSpan.Zero;
            List<RunItem> items = new List<RunItem>();
            foreach (string category in new[] { "Kerberos", "DNS" }) {
                foreach (string target in new[] { "DC01", "DC02", "DC03" }) {
                    items.Add(new RunItem(category + " check", target, category) { Severity = Severity.High });
                }
            }
            return new RunTracker(items, () => _now);
        }

        [Fact]
        public void FinishItem_NewOutcomes_CountAsDoneAndByKind() {
            RunTracker tracker = Tracker();
            tracker.FinishItem(0, StatusKind.Error, "RPC server unavailable");
            tracker.FinishItem(1, StatusKind.Investigate);
            tracker.FinishItem(2, StatusKind.NotRun);
            RunSnapshot snapshot = tracker.Snapshot();
            Assert.Equal(new[] { 1, 1, 1, 3 }, new[] { snapshot.Errors, snapshot.Investigate, snapshot.NotRun, snapshot.Done });
            // A check that could not run keeps its message with the failures.
            Assert.Equal("RPC server unavailable", Assert.Single(snapshot.Failures).Message);
            Assert.Null(tracker.FinishItem(0, StatusKind.Fail));
            Assert.Throws<ArgumentOutOfRangeException>(() => tracker.FinishItem(3, StatusKind.Running));
            Assert.Contains("1 errored · 1 to investigate · 1 not run", snapshot.ProgressLine());
        }

        [Fact]
        public void Render_Workers_ShowsBusyOfTotalAndIdleSlots() {
            RunTracker tracker = Tracker();
            tracker.StartItem(0, "collecting");
            tracker.StartItem(1, "collecting");
            string text = TestTerminal.RenderText(new RunDashboard(tracker) { Workers = 4 }, 80, 24);
            Assert.Contains("Running now · 2 of 4 workers busy", text);
            Assert.Equal(2, text.Split('\n').Count(line => line.Trim().EndsWith("idle", StringComparison.Ordinal)));
        }

        [Fact]
        public void Render_PhaseChangesAfterStart_UpdatesTheRunningRowInPlace() {
            RunTracker tracker = Tracker();
            RunDashboard dashboard = new RunDashboard(tracker);
            tracker.StartItem(0, "collecting");
            string before = TestTerminal.RenderText(dashboard, 80, 24);
            tracker.StartItem(0, "evaluating");
            string after = TestTerminal.RenderText(dashboard, 80, 24);
            Assert.Contains("Kerberos check · DC01 · collecting", before);
            Assert.Contains("Kerberos check · DC01 · evaluating", after);
            Assert.DoesNotContain("collecting", after);
            Assert.Equal(before.Split('\n').Length, after.Split('\n').Length);
        }

        [Fact]
        public void Render_ShowMap_OneRowPerCategoryWithTheWorstOutcomePerTarget() {
            List<RunItem> items = new List<RunItem> {
                new RunItem("SPN check", "DC01", "Kerberos"), new RunItem("Ticket check", "DC01", "Kerberos"),
                new RunItem("SPN check", "DC02", "Kerberos"), new RunItem("Zone check", "DC01", "DNS")
            };
            RunTracker tracker = new RunTracker(items, () => TimeSpan.Zero);
            tracker.FinishItem(0, StatusKind.Pass);
            tracker.FinishItem(1, StatusKind.Error);
            tracker.FinishItem(2, StatusKind.Pass);
            string text = TestTerminal.RenderText(new RunDashboard(tracker) { ShowMap = true, ShowGroups = false }, 80, 24);
            Assert.Contains("Checks by category · 2 categories, 2 targets", text);
            // The targets head their columns, each row label ends with the category's progress, and the group rows are
            // left out. Kerberos: DC01 has a pass and an error (the error shows), DC02 passed. DNS has no DC02 check.
            Assert.Contains("              DC01 DC02", text);
            Assert.Contains("Kerberos  3/3  ‼    ✓", text);
            Assert.Contains("DNS       0/1  ○    ·", text);
            Assert.DoesNotContain("Groups", text);
        }

        [Fact]
        public void Render_Sections_LowerPriorityShrinksAndDropsFirst() {
            RunTracker tracker = Tracker();
            RunDashboard dashboard = new RunDashboard(tracker) { ShowGroups = false }
                .Section("Score so far", new TextBlock("score line"), 60)
                .Section("Where it hurts", new TextBlock("first\nsecond\nthird"), 40);
            string tall = TestTerminal.RenderText(dashboard, 80, 24);
            Assert.Contains("score line", tall);
            Assert.Contains("third", tall);
            string middle = TestTerminal.RenderText(dashboard, 80, 12);
            Assert.Contains("score line", middle);
            Assert.Contains("first", middle);
            Assert.DoesNotContain("third", middle);
            string short_ = TestTerminal.RenderText(dashboard, 80, 9);
            Assert.Contains("score line", short_);
            Assert.DoesNotContain("Where it hurts", short_);
        }

        [Fact]
        public void Render_BuiltSection_SeesTheFrameSnapshot() {
            RunTracker tracker = Tracker();
            tracker.FinishItem(0, StatusKind.Pass);
            RunDashboard dashboard = new RunDashboard(tracker).Section("Score so far", snapshot => new TextBlock(snapshot.Passed + " passed so far"));
            Assert.Contains("1 passed so far", TestTerminal.RenderText(dashboard, 80, 24));
            tracker.FinishItem(1, StatusKind.Pass);
            Assert.Contains("2 passed so far", TestTerminal.RenderText(dashboard, 80, 24));
        }

        [Fact]
        public void Render_SpareHeight_SeparatesPartsWithBlankRowsThatGoFirstWhenShort() {
            RunTracker tracker = Tracker();
            tracker.FinishItem(0, StatusKind.Warn, "slow");
            RunDashboard dashboard = new RunDashboard(tracker) { ShowGroups = false }.Section("Score so far", new TextBlock("score line"));
            string[] tall = TestTerminal.RenderText(dashboard, 80, 30).Split('\n');
            foreach (string title in new[] { "Running now", "Score so far", "Up next", "Problems so far" }) {
                int row = System.Array.FindIndex(tall, line => line.StartsWith(title, StringComparison.Ordinal));
                Assert.True(row > 0 && tall[row - 1].Trim().Length == 0, title);
            }
            string[] tight = TestTerminal.RenderText(dashboard, 80, 12).Split('\n');
            int score = System.Array.FindIndex(tight, line => line.StartsWith("Score so far", StringComparison.Ordinal));
            Assert.True(score > 0 && tight[score - 1].Trim().Length > 0);
            // One warning reads in the singular, and outcomes that have not happened are left out.
            Assert.Contains("▲ 1 warning", string.Join("\n", tall));
            Assert.DoesNotContain("✗ 0", string.Join("\n", tall));
        }

        [Fact]
        public void Render_QueueLongerThanItsRows_PutsTheRestOnItsOwnLine() {
            string text = TestTerminal.RenderText(new RunDashboard(Tracker()) { ShowGroups = false }, 80, 30);
            Assert.Contains("  Kerberos check · DC01\n", text);
            Assert.Contains("\n  + 3 more\n", text);
        }

        [Fact]
        public void Distribution_WorstFirst_RanksByStateThenCountAndKeepsDetails() {
            Distribution distribution = new Distribution { WorstFirst = true }
                .Add("DNS", 1, HealthState.Warning, "DC03: stale zone")
                .Add("Kerberos", 4, HealthState.Failing, "DC01: SPN conflict")
                .Add("Group Policy", 2, HealthState.Failing, "DC02: link broken")
                .Add("Time", 0);
            string[] lines = TestTerminal.RenderText(distribution, 80).Split('\n');
            Assert.Equal(new[] { "Kerberos", "Group Policy", "DNS", "Time" }, lines.Select(line => line.Split(new[] { "  " }, StringSplitOptions.None)[0]).ToArray());
            Assert.EndsWith("DC01: SPN conflict", lines[0]);
        }
    }
}
