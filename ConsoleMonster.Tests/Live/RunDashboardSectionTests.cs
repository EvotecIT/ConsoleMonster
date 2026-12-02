using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Capabilities;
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
        public void Render_QueueAndProblems_CountInTheTitleOnly() {
            // The titles count every queued item and every problem, so no "+ N more" line repeats the count.
            string text = TestTerminal.RenderText(new RunDashboard(Tracker()) { ShowGroups = false }, 80, 30);
            Assert.Contains("  Kerberos check · DC01\n", text);
            Assert.Contains("Up next · ", text);
            Assert.DoesNotContain("more", text);
        }

        // A map that cannot show a row of cells is left out, title and all; with room for one row it counts the rest in rows.
        [Fact]
        public void Render_MapWithoutRoomForARow_IsLeftOutAndCountsHiddenRows() {
            List<RunItem> items = new List<RunItem>();
            foreach (string category in new[] { "Security", "Configuration", "Audit", "Health", "Availability", "Identity" }) {
                foreach (string target in new[] { "corp.example", "corp-dc001.corp.example", "corp-dc002.corp.example", "corp-dc003.corp.example" }) {
                    items.Add(new RunItem(category + " check", target, category));
                }
            }
            RunDashboard dashboard = new RunDashboard(new RunTracker(items, () => TimeSpan.Zero)) { ShowMap = true, ShowGroups = false };
            string tall = TestTerminal.RenderText(dashboard, 120, 40);
            Assert.Contains("Checks by category · 6 categories, 4 targets · .corp.example", tall);
            Assert.Contains("corp.example corp-dc001", tall);
            int shown = 0;
            foreach (int height in new[] { 9, 10, 11, 12, 13, 14, 15, 16 }) {
                string text = TestTerminal.RenderText(dashboard, 120, height);
                string[] lines = text.Split('\n');
                int title = Array.FindIndex(lines, line => line.StartsWith("Checks by category", StringComparison.Ordinal));
                if (title < 0) { continue; }
                shown++;
                // The header is followed by at least one category row, and hidden categories are counted as rows.
                Assert.StartsWith("Security", lines[title + 2]);
                Assert.DoesNotContain(lines, line => line.StartsWith("+", StringComparison.Ordinal) && !line.EndsWith("rows", StringComparison.Ordinal) && !line.EndsWith("row", StringComparison.Ordinal));
            }
            Assert.InRange(shown, 1, 7);
            Assert.DoesNotContain("Checks by category", TestTerminal.RenderText(dashboard, 120, 9));
        }

        [Fact]
        public void Map_CategoryProgress_CountsItemsWithoutATarget() {
            var items = new List<RunItem> { new RunItem("Kerberos check", "DC01", "Kerberos"), new RunItem("Kerberos policy", null, "Kerberos"), new RunItem("DNS check", "DC01", "DNS") };
            var tracker = new RunTracker(items, () => TimeSpan.Zero);
            tracker.FinishItem(0, StatusKind.Pass);
            string text = TestTerminal.RenderText(new RunDashboard(tracker) { ShowMap = true, ShowGroups = false }, 100, 40);
            Assert.Matches(@"Kerberos\s+1/2", text);
        }

        [Fact]
        public void Groups_MapWithoutRoom_ShowInItsPlace() {
            List<RunItem> items = new List<RunItem>();
            foreach (string category in new[] { "Security", "Configuration", "Audit", "Health", "Availability", "Identity" }) {
                foreach (string target in new[] { "DC01", "DC02" }) { items.Add(new RunItem(category + " check", target, category)); }
            }
            var dashboard = new RunDashboard(new RunTracker(items, () => TimeSpan.Zero)) { ShowMap = true, ShowGroups = true };
            bool groupsInsteadOfMap = false;
            for (int height = 7; height <= 30; height++) {
                string text = TestTerminal.RenderText(dashboard, 100, height);
                bool map = text.Contains("Checks by category");
                bool groups = text.Contains("Groups");
                Assert.False(map && groups, "both at height " + height);
                groupsInsteadOfMap |= groups && !map;
            }
            Assert.True(groupsInsteadOfMap);
        }

        [Fact]
        public void Section_WithoutATitle_NeedsNoTitleRow() {
            int Smallest(string title) {
                for (int height = 4; height <= 30; height++) {
                    var dashboard = new RunDashboard(Tracker()) { ShowGroups = false }.Section(title, new TextBlock("SECTION-LINE"));
                    if (TestTerminal.RenderText(dashboard, 100, height).Contains("SECTION-LINE")) { return height; }
                }
                return int.MaxValue;
            }
            Assert.True(Smallest(string.Empty) < Smallest("Score"));
        }

        [Fact]
        public void Counts_NarrowLayout_UseTheRenderLanguage() {
            var tracker = Tracker();
            tracker.FinishItem(0, StatusKind.Fail, "broken");
            var profile = TerminalProfile.Fixed(60, 6, ColorDepth.None).WithLanguage(new System.Globalization.CultureInfo("pl-PL"));
            string text = global::ConsoleMonster.Rendering.FrameComposer.RenderBlock(new RunDashboard(tracker) { ShowGroups = false }, 60, Terminal.CreateContext(profile)).ToPlainText();
            Assert.Contains("nieudane", text);
            Assert.DoesNotContain(" fail", text);
        }

        [Fact]
        public void Render_OneRow_CountsErrorsAndResultsToInvestigate() {
            var tracker = new RunTracker(new[] { new RunItem("threw"), new RunItem("look") }, () => TimeSpan.Zero);
            tracker.FinishItem(0, StatusKind.Error, "timed out");
            tracker.FinishItem(1, StatusKind.Investigate, "report-only");
            string text = TestTerminal.RenderText(new RunDashboard(tracker), 80, 1);
            Assert.Contains("1 errored", text);
            Assert.Contains("1 to investigate", text);
        }

        [Fact]
        public void Render_CountsWiderThanTheRow_WrapOntoTheirOwnLines() {
            var tracker = new RunTracker(new[] { new RunItem("a"), new RunItem("b"), new RunItem("c"), new RunItem("d"), new RunItem("e") }, () => TimeSpan.Zero);
            tracker.FinishItem(0, StatusKind.Pass);
            tracker.FinishItem(1, StatusKind.Fail, "broken");
            tracker.FinishItem(2, StatusKind.Warn, "slow");
            tracker.FinishItem(3, StatusKind.Skip);
            string text = TestTerminal.RenderText(new RunDashboard(tracker) { ShowGroups = false }, 50, 30);
            Assert.Contains("1 skipped", text);
            Assert.Contains("1 failed", text);
        }

        [Fact]
        public void Distribution_ShortRequestedBar_KeepsTheLabelItsOwnWidthAndShowsTheDetail() {
            Distribution distribution = new Distribution { BarWidth = 4 }.Add("DNS", 1, null, "detail");
            string line = TestTerminal.RenderText(distribution, 40);
            Assert.StartsWith("DNS  ", line);
            Assert.EndsWith("detail", line.TrimEnd());
        }

        [Theory]
        [InlineData(36)]
        [InlineData(24)]
        [InlineData(16)]
        public void Distribution_NarrowPanel_KeepsTheWholeCountAndShortensTheLabelThenTheBar(int width) {
            Distribution distribution = new Distribution()
                .Add("ad.evotec.xyz", 26, HealthState.Failing, "20 failed · 6 warned")
                .Add("ad.evotec.pl", 25, HealthState.Failing, "19 failed · 6 warned")
                .Add("AD1", 1, HealthState.Warning, "1 warned");
            string[] lines = TestTerminal.RenderText(distribution, width).Split('\n');
            Assert.All(lines, line => Assert.True(line.Length <= width, line));
            Assert.Matches(@"\s26(\s|$)", lines[0]);
            Assert.Matches(@"\s25(\s|$)", lines[1]);
            // The label gives way first, down to eight cells, before the bar does.
            if (width >= 24) { Assert.StartsWith("ad.evot", lines[0]); }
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
