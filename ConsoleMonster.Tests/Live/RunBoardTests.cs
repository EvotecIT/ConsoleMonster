using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Examples;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Tests.Rendering;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Live {
    [Collection("Live sessions")]
    public sealed class RunBoardTests {
        public static IEnumerable<object[]> Sizes() {
            foreach (string scene in RunBoardScene.Scenes)
            foreach (int[] size in new[] { new[] { 160, 50 }, new[] { 140, 45 }, new[] { 120, 40 }, new[] { 100, 30 }, new[] { 80, 24 }, new[] { 72, 20 } }) {
                yield return new object[] { scene, size[0], size[1] };
            }
        }

        [Theory] [MemberData(nameof(Sizes))]
        public void ScenesMatchGoldenFramesAtEachBreakpoint(string scene, int width, int height) {
            CellBuffer frame = RunBoardScene.Frame(scene, width, height, Theme.Dark);
            Golden.Match("run-board/" + scene + "-" + width + "x" + height + ".txt", frame.ToPlainText().Replace("\r\n", "\n").TrimEnd('\n') + "\n");
        }

        [Fact]
        public void FinishedAssessmentMatchesGoldenFrame() {
            CellBuffer frame = RunBoardScene.Frame("assessment", 160, 50, Theme.Dark, final: true);
            Golden.Match("run-board/assessment-final-160x50.txt", frame.ToPlainText().Replace("\r\n", "\n").TrimEnd('\n') + "\n");
        }

        // Every panel drawn is whole: its top border has a matching bottom corner and its title is not shortened.
        [Fact]
        public void PanelsAreNeverCutOrUntitledAtAnySize() {
            foreach (string scene in RunBoardScene.Scenes)
            for (int width = 80; width <= 200; width += 7)
            for (int height = 24; height <= 60; height += 5) {
                string[] lines = Lines(RunBoardScene.Frame(scene, width, height, Theme.Dark, depth: ColorDepth.TrueColor));
                Assert.Equal(height, lines.Length);
                for (int y = 0; y < lines.Length; y++) {
                    for (int x = lines[y].IndexOf('╭'); x >= 0; x = lines[y].IndexOf('╭', x + 1)) {
                        string context = scene + " " + width + "x" + height + " row " + y;
                        int end = lines[y].IndexOf('╮', x);
                        Assert.DoesNotContain("…", lines[y].Substring(x, end - x));
                        // The first corner below in this column must close this panel, not open the next one.
                        int bottom = Enumerable.Range(y + 1, lines.Length - y - 1).FirstOrDefault(below => x < lines[below].Length && (lines[below][x] == '╰' || lines[below][x] == '╭'));
                        Assert.True(bottom > y && lines[bottom][x] == '╰', "Panel without its bottom border: " + context);
                        Assert.True(end < lines[bottom].Length && lines[bottom][end] == '╯', "Panel without its bottom right corner: " + context);
                    }
                }
            }
        }

        [Fact]
        public void GroupsAndRunningWorkStayWhenTheHeightIsShort() {
            foreach (string scene in RunBoardScene.Scenes)
            for (int width = 80; width <= 200; width += 20)
            for (int height = 24; height <= 40; height += 4) {
                string text = string.Join("\n", Lines(RunBoardScene.Frame(scene, width, height, Theme.Dark)));
                string context = scene + " " + width + "x" + height;
                Assert.True(text.Contains("─ Progress ─"), "Progress panel missing: " + context);
                Assert.True(text.Contains("─ Running · "), "Running panel missing: " + context);
            }
        }

        [Fact]
        public void GroupCountsShareOneColumnPerOutcome() {
            string[] lines = Lines(RunBoardScene.Frame("assessment", 160, 50, Theme.Dark));
            // Lane rows: a status marker, the group name and its bar; the counts follow the bar.
            string[] lanes = lines.Where(l => Regex.IsMatch(l, @"^ │ \S [A-Z][a-z]+.*━.*✓ \d")).ToArray();
            Assert.Equal(3, lanes.Length);
            foreach (string symbol in new[] { "✓", "✗", "▲", "‼", "?", "%" }) {
                Assert.Single(lanes.Select(l => l.IndexOf(symbol, l.IndexOf('━'), StringComparison.Ordinal)).Distinct());
            }
        }

        [Fact]
        public void RunningItemsKeepTheirFullTitles() {
            string text = string.Join("\n", Lines(RunBoardScene.Frame("assessment", 100, 30, Theme.Dark)));
            RunSnapshot snapshot = RunBoardScene.Assessment().Snapshot();
            RunItemSnapshot[] running = snapshot.Items.Where(i => i.Status == StatusKind.Running).OrderByDescending(i => i.Duration).Take(4).ToArray();
            Assert.Equal(4, running.Length);
            foreach (RunItemSnapshot item in running) { Assert.Contains(item.Item.Label + "  " + item.Item.Target, text); }
        }

        [Fact]
        public void LowerPriorityPanelsDropFirstWhenTheRailIsShort() {
            RunTracker tracker = RunBoardScene.Assessment();
            RunBoard board = new RunBoard(tracker) { Parts = RunBoardParts.None };
            board.Panel(new RunBoardPanel("Kept", Rows(12)) { Priority = 90 });
            board.Panel(new RunBoardPanel("Dropped", Rows(12)) { Priority = 10 });
            string text = Render(board, 160, 26);
            Assert.Contains("Kept", text);
            Assert.DoesNotContain("Dropped", text);
            Assert.Contains("row 12", text);
        }

        [Fact]
        public void SmallTerminalsDrawTheDashboard() {
            RunTracker tracker = RunBoardScene.Assessment();
            RunBoard board = new RunBoard(tracker) { Title = "Assessment" };
            string expected = Render(board.Dashboard, 79, 30);
            Assert.Equal(expected, Render(board, 79, 30));
            Assert.Equal(Render(board.Dashboard, 120, 23), Render(board, 120, 23));
            Assert.Contains("Assessment", expected);
        }

        [Fact]
        public void BoardLayoutTakesTheAlternateScreenAndLeavesEveryResultInScrollback() {
            // A CI runner makes the run append-only; this test is about the interactive full screen.
            using IDisposable provider = ContinuousIntegration.UseProvider(ContinuousIntegrationProvider.None);
            StringTerminalWriter writer = new StringTerminalWriter();
            TerminalProfile profile = TerminalProfile.Fixed(140, 40, ColorDepth.None, GlyphTier.Ascii, OutputMode.Interactive);
            LiveRunOptions options = new LiveRunOptions {
                Title = "Checks", Layout = RunLayout.Board, ProgressInterval = TimeSpan.Zero,
                Session = new LiveSessionOptions { CaptureConsole = false, HandleCancelKey = false, Discoverable = false, Profile = profile,
                    Output = new VtOutput(writer, profile, false), WindowSource = () => new[] { 0, 0, 140, 40 } }
            };
            using (LiveRun run = new LiveRun(Enumerable.Range(0, 30).Select(i => new RunItem("check-" + i.ToString("D2"), null, i % 2 == 0 ? "Even" : "Odd")), options)) {
                Assert.NotNull(run.Board);
                for (int i = 0; i < 30; i++) { run.Started(i); run.Finished(i, i == 7 ? StatusKind.Fail : StatusKind.Pass, i == 7 ? "broken" : null); }
                run.Complete();
            }
            string output = writer.ToString();
            Assert.Contains("\u001b[?1049h", output);
            string scrollback = output.Substring(output.LastIndexOf("\u001b[?1049l", StringComparison.Ordinal));
            foreach (int i in Enumerable.Range(0, 30)) { Assert.Contains("check-" + i.ToString("D2"), scrollback); }
        }

        [Fact]
        public void LiveWidgetsAddedAfterTheStartTakeUpdatesByTheirIds() {
            using IDisposable provider = ContinuousIntegration.UseProvider(ContinuousIntegrationProvider.None);
            TerminalProfile profile = TerminalProfile.Fixed(140, 40, ColorDepth.None, GlyphTier.Ascii, OutputMode.Interactive);
            LiveRunOptions options = new LiveRunOptions {
                Title = "Checks", Layout = RunLayout.Board, ProgressInterval = TimeSpan.Zero, ShowSummary = false,
                Session = new LiveSessionOptions { CaptureConsole = false, HandleCancelKey = false, Discoverable = false, Profile = profile,
                    Output = new VtOutput(new StringTerminalWriter(), profile, false), WindowSource = () => new[] { 0, 0, 140, 40 } }
            };
            using (LiveRun run = new LiveRun(new[] { new RunItem("check") }, options)) {
                Phases replaced = new Phases("stages").Set("Collect");
                run.Board!.Stages = replaced;
                Phases stages = new Phases("stages").Set("Collect");
                run.Board.Stages = stages;
                KeyValueList facts = new KeyValueList("facts");
                run.Board.Panel(new RunBoardPanel("Facts", facts));
                stages.Handle(run.Dispatcher).Start("Collect");
                Assert.True(run.Flush(TimeSpan.FromSeconds(10)));
                Assert.Equal(StatusKind.Running, stages.Items[0].Status);
                Assert.Equal(StatusKind.Pending, replaced.Items[0].Status);
                Assert.True(run.Session.TryGetTarget("facts", out ILiveTarget? target));
                Assert.Same(facts, target);
                Assert.Throws<ArgumentException>(() => run.Board.Panel(new RunBoardPanel("Facts again", new KeyValueList("facts"))));
                Assert.Single(run.Board.Panels);
                run.Board.Stages = null;
                Assert.False(run.Session.TryGetTarget("stages", out _));
                Phases shared = new Phases("shared").Set("Collect");
                run.Board.Stages = shared;
                run.Board.Panel(new RunBoardPanel("Shared", shared));
                run.Board.Stages = null;
                Assert.True(run.Session.TryGetTarget("shared", out ILiveTarget? kept));
                Assert.Same(shared, kept);
                ProgressBar mark = new ProgressBar("Sync", "mark");
                run.Board.Wordmark = mark;
                Assert.True(run.Session.TryGetTarget("mark", out ILiveTarget? wordmark));
                Assert.Same(mark, wordmark);
                run.Complete();
            }
        }

        // A stage track the board removes while a region shows its new content stays unregistered: its name is free again.
        [Fact]
        public void StagesRemovedWhileARegionChangesStayRemoved() {
            using IDisposable provider = ContinuousIntegration.UseProvider(ContinuousIntegrationProvider.None);
            TerminalProfile profile = TerminalProfile.Fixed(140, 40, ColorDepth.None, GlyphTier.Ascii, OutputMode.Interactive);
            LiveRunOptions options = new LiveRunOptions {
                Title = "Checks", Layout = RunLayout.Board, ProgressInterval = TimeSpan.Zero, ShowSummary = false,
                Session = new LiveSessionOptions { CaptureConsole = false, HandleCancelKey = false, Discoverable = false, Profile = profile,
                    Output = new VtOutput(new StringTerminalWriter(), profile, false), WindowSource = () => new[] { 0, 0, 140, 40 } }
            };
            using (LiveRun run = new LiveRun(new[] { new RunItem("check") }, options)) {
                run.Board!.Stages = new Phases("stages").Set("Collect");
                System.Threading.Thread? removal = null;
                CallbackContainer old = new CallbackContainer();
                run.Board.Panel(new RunBoardPanel("Slot", new RegionWidget("slot")));
                run.Session.Region("slot").Set(old);
                Assert.True(run.Flush(TimeSpan.FromSeconds(10)));
                // The session reads the old content once more when it takes it out.
                old.OnRead = () => {
                    old.OnRead = null;
                    removal = new System.Threading.Thread(() => run.Board.Stages = null) { IsBackground = true };
                    removal.Start();
                    removal.Join(TimeSpan.FromMilliseconds(500));
                };
                run.Session.Region("slot").Set(new TextBlock("replaced"));
                Assert.True(run.Flush(TimeSpan.FromSeconds(10)));
                Assert.NotNull(removal);
                Assert.True(removal!.Join(TimeSpan.FromSeconds(10)));
                Assert.False(run.Session.TryGetTarget("stages", out _));
                run.Complete();
            }
        }

        private sealed class CallbackContainer : IContainer {
            internal Action? OnRead { get; set; }

            public IReadOnlyList<IWidget> Children {
                get { OnRead?.Invoke(); return Array.Empty<IWidget>(); }
            }

            public Size Measure(Constraints constraints, RenderContext context) => new Size(1, 1);

            public void Render(Region region, RenderContext context) { }
        }

        // A region update that rebuilds the session's update lookup right after a panel registers must find the panel on
        // the board, or the panel's widgets stop taking updates by their ids.
        [Fact]
        public void PanelAddedWhileARegionChangesKeepsTakingUpdates() {
            using IDisposable provider = ContinuousIntegration.UseProvider(ContinuousIntegrationProvider.None);
            TerminalProfile profile = TerminalProfile.Fixed(140, 40, ColorDepth.None, GlyphTier.Ascii, OutputMode.Interactive);
            LiveRunOptions options = new LiveRunOptions {
                Title = "Checks", Layout = RunLayout.Board, ProgressInterval = TimeSpan.Zero, ShowSummary = false,
                Session = new LiveSessionOptions { CaptureConsole = false, HandleCancelKey = false, Discoverable = false, Profile = profile,
                    Output = new VtOutput(new StringTerminalWriter(), profile, false), WindowSource = () => new[] { 0, 0, 140, 40 } }
            };
            using (LiveRun run = new LiveRun(new[] { new RunItem("check") }, options)) {
                run.Board!.Panel(new RunBoardPanel("Slot", new RegionWidget("slot")));
                bool replaced = false;
                run.Board.ContentChanged += (widget, previous, apply) => {
                    if (widget is RegionWidget added && added.WidgetId == "added") { run.Session.Region("slot").Set(new TextBlock("replaced")); replaced = true; }
                };
                run.Board.Panel(new RunBoardPanel("Added", new RegionWidget("added")));
                Assert.True(replaced);
                run.Session.Region("added").Set(new TextBlock("updated"));
                run.Complete();
            }
        }

        // Region content that is queued but not yet drawn already owns its names: a panel cannot take one of them, or the
        // drawn replacement would later receive the panel's typed updates.
        [Fact]
        public void PanelCannotTakeANameFromRegionContentNotYetDrawn() {
            RunBoard board = new RunBoard(RunBoardScene.Assessment());
            board.Panel(new RunBoardPanel("Slot", new RegionWidget("slot")));
            LiveSession session = new LiveSession(board);
            board.ContentChanged += session.Join;
            session.Region("slot").Set(new Rows().Add(new ProgressBar("Sync", "work")));
            Assert.Throws<ArgumentException>(() => board.Panel(new RunBoardPanel("Work", new ProgressBar("Sync", "work"))));
            Assert.Single(board.Panels);
        }

        // Removing a region from the board takes its queued content's names with it, so a panel can reuse them.
        [Fact]
        public void PanelCanReuseANameFromQueuedContentOfARemovedRegion() {
            RunBoard board = new RunBoard(RunBoardScene.Assessment()) { Stages = new RegionWidget("stage") };
            LiveSession session = new LiveSession(board);
            board.ContentChanged += session.Join;
            session.Region("stage").Set(new Rows().Add(new ProgressBar("Sync", "work")));
            board.Stages = null;
            ProgressBar work = new ProgressBar("Sync", "work");
            board.Panel(new RunBoardPanel("Work", work));
            Assert.Same(work, Assert.Single(board.Panels).Content);
        }

        [Fact]
        public void BoardFooterShowsTheRunKeysAndTheirState() {
            RunBoard board = new RunBoard(RunBoardScene.Assessment()) { Title = "Assessment" };
            Assert.DoesNotContain("problems", Footer(board));
            board.Dashboard.ShowKeys = true;
            board.Dashboard.LogPaused = true;
            board.Dashboard.ProblemsOnly = true;
            Assert.Contains("p log paused", Footer(board));
            Assert.Contains("f problems", Footer(board));
            board.Dashboard.ShowHelp = true;
            Assert.Contains("p pause/resume log", Footer(board));
            Assert.Contains("f problems only", Footer(board));
            Assert.DoesNotContain("pause", Footer(board, true));
        }

        private static string Footer(RunBoard board, bool final = false) => Render(board, 160, 50, final).Replace("\r\n", "\n").Split('\n')[49];

        [Fact]
        public void FinishedRunWithOnlyWarningsDoesNotReadAsPassed() {
            RunTracker tracker = new RunTracker(new[] { new RunItem("first"), new RunItem("second") }, () => TimeSpan.Zero);
            tracker.FinishItem(0, StatusKind.Pass);
            tracker.FinishItem(1, StatusKind.Warn, "Configured for some users");
            tracker.Complete();
            RunBoard board = new RunBoard(tracker) { Title = "Checks" };
            string header = Render(board, 120, 40).Split('\n')[0];
            IGlyphSet glyphs = new RenderContext(TerminalProfile.Fixed(120, 40, ColorDepth.None, GlyphTier.Full), Theme.Dark).Glyphs;
            Assert.Contains(glyphs.StatusMarker(StatusKind.Warn), header);
            Assert.DoesNotContain(glyphs.StatusMarker(StatusKind.Pass), header);
        }

        [Fact]
        public void FinalFrameLeavesOutTheStopHint() {
            RunBoard board = new RunBoard(RunBoardScene.Assessment()) { Title = "Assessment" };
            Assert.Contains("ctrl+c", Render(board, 160, 50));
            Assert.DoesNotContain("ctrl+c", Render(board, 160, 50, true));
        }

        private static IWidget Rows(int count) {
            Rows rows = new Rows();
            for (int i = 1; i <= count; i++) { rows.Add(new TextBlock("row " + i)); }
            return rows;
        }

        private static string Render(IWidget widget, int width, int height, bool final = false) {
            TerminalProfile profile = TerminalProfile.Fixed(width, height, ColorDepth.None, GlyphTier.Full);
            CellBuffer buffer = new CellBuffer(width, height);
            RenderContext context = new RenderContext(profile, Theme.Dark, tick: 4);
            widget.Render(new Region(buffer), final ? context.AsFinalFrame() : context);
            return buffer.ToPlainText();
        }

        private static string[] Lines(CellBuffer frame) => frame.ToPlainText().Replace("\r\n", "\n").Split('\n').Take(frame.Height).ToArray();
    }
}
