using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Export;
using ConsoleMonster.Layout;
using ConsoleMonster.Prompts;
using ConsoleMonster.Styling;
using ConsoleMonster.Tests.Rendering;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Widgets {
    public sealed class PromptEngineTests {
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 6, 15, 14, 25, 0, TimeSpan.Zero);

        [Fact]
        public void PresetsUseEveryThemeAndGlyphTierForTheSameContext() {
            Theme[] themes = { Theme.Dark, Theme.Light, Theme.ColorBlindSafe };
            var output = new StringBuilder();
            foreach (Theme theme in themes) {
                foreach (GlyphTier tier in Enum.GetValues(typeof(GlyphTier))) {
                    var terminal = TerminalProfile.Fixed(76, 24, ColorDepth.TrueColor, tier).WithCulture(System.Globalization.CultureInfo.InvariantCulture);
                    foreach (string preset in PromptConfiguration.Presets) {
                        using var engine = new PromptEngine(PromptSegments.All.Where(segment => segment.Name != "git").Append(
                            new Provider("git", PromptSegmentKind.Immediate, _ => PromptSegments.GitValue(new[] {
                                "# branch.oid 8de3f60510278d", "# branch.head (detached)", "u AA sample"
                            }, "rebase", true))));
                        var snapshot = new PromptContext("/home/sam/projects/consolemonster", terminal, theme, Now,
                            home: "/home/sam", succeeded: false, exitCode: 7, duration: TimeSpan.FromSeconds(4),
                            user: "sam", host: "devbox", elevated: true, ssh: true);
                        var prompt = new ShellPrompt { Context = snapshot, Configuration = PromptConfiguration.FromPreset(preset), Engine = engine };
                        string text = prompt.ToAnsi(new RenderContext(terminal, theme), terminal.Width);
                        output.AppendLine(theme.Name + " " + tier + " " + preset).AppendLine(text.Replace("\u001b", "<ESC>"));
                    }
                }
            }
            Golden.Match("prompt/segment-presets.ansi.txt", output.ToString());
        }

        [Theory]
        [InlineData(60, true, true)]
        [InlineData(36, true, false)]
        [InlineData(16, true, false)]
        [InlineData(10, false, false)]
        public void WidthShedsRightThenLowPriorityLeftAndMaintainsTheInputBoundary(int width, bool duration, bool clock) {
            var terminal = TerminalProfile.Fixed(width, 24, ColorDepth.None, GlyphTier.Ascii).WithCulture(System.Globalization.CultureInfo.InvariantCulture);
            var prompt = new ShellPrompt {
                Context = new PromptContext("/very/long/development/project", terminal, Theme.Dark, Now,
                    duration: TimeSpan.FromSeconds(3)),
                Configuration = new PromptConfiguration(layout: PromptLayout.TwoLine, left: new[] { "path", "duration" }, right: new[] { "time" },
                    segments: new Dictionary<string, PromptSegmentOptions> {
                        ["time"] = new PromptSegmentOptions(new Dictionary<string, string> { ["Format"] = "'RIGHT CLOCK LONG'" })
                    })
            };
            string raw = prompt.ToAnsi(new RenderContext(terminal, Theme.Dark), width);
            Assert.Equal(duration, raw.Contains("3.0s"));
            Assert.Equal(clock, raw.Contains("RIGHT CLOCK LONG"));
            Assert.All(raw.Split('\n'), line => Assert.True(DisplayWidth.Measure(line) <= width));
            Assert.EndsWith("\n> ", raw);
        }

        [Theory]
        [InlineData(100, "main ?1", true, "")]
        [InlineData(44, "main ?1", true, "")]
        [InlineData(24, "project", false, "")]
        [InlineData(18, "project", false, "")]
        [InlineData(18, "project", false, "/")]
        [InlineData(18, "project", false, "\\")]
        public void LongPathIsShortenedBeforeTheGitSegmentIsDropped(int width, string kept, bool git, string end) {
            var terminal = TerminalProfile.Fixed(width, 24, ColorDepth.None, GlyphTier.Ascii);
            using var engine = new PromptEngine(PromptSegments.All.Where(segment => segment.Name != "git").Append(
                new Provider("git", PromptSegmentKind.Immediate, _ => new PromptSegmentValue("main ?1", ThemeToken.Accent))));
            var prompt = new ShellPrompt {
                Context = new PromptContext("/home/sam/development/customers/reporting/nightly/services/project" + end, terminal, Theme.Dark, Now),
                Configuration = new PromptConfiguration(layout: PromptLayout.Compact, left: new[] { "path", "git" }, right: Array.Empty<string>()),
                Engine = engine
            };
            string text = prompt.ToAnsi(new RenderContext(terminal, Theme.Dark), width);
            Assert.Contains("project", text);
            Assert.Contains(kept, text);
            Assert.Equal(git, text.Contains("main"));
        }

        [Theory]
        [InlineData("git", "", "0123456789", "0123456789\n> ")]
        [InlineData("git", "path", "", "path\n> ")]
        public void TwoLineWidthRetainsAnExactFitRightAreaOrTheLeftPath(string first, string path, string right, string expected) {
            int width = right.Length == 0 ? 4 : right.Length;
            var terminal = TerminalProfile.Fixed(width, 24, ColorDepth.None, GlyphTier.Ascii);
            using var engine = new PromptEngine(new[] {
                new Provider(first, PromptSegmentKind.Immediate, _ => new PromptSegmentValue(first, ThemeToken.Info)),
                new Provider("path", PromptSegmentKind.Immediate, _ => new PromptSegmentValue(path, ThemeToken.Info)),
                new Provider("time", PromptSegmentKind.Immediate, _ => new PromptSegmentValue(right, ThemeToken.Info))
            });
            var prompt = new ShellPrompt {
                Context = new PromptContext("/", terminal, Theme.Dark, Now),
                Configuration = new PromptConfiguration(layout: PromptLayout.TwoLine,
                    left: path.Length == 0 ? Array.Empty<string>() : new[] { first, "path" }, right: new[] { "time" }),
                Engine = engine
            };
            Assert.Equal(expected, prompt.ToAnsi(new RenderContext(terminal, Theme.Dark), width));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        public void CompactPromptReservesTheInputMarkerAtNarrowWidths(int width) {
            var terminal = TerminalProfile.Fixed(width, 24, ColorDepth.None, GlyphTier.Ascii);
            var prompt = new ShellPrompt {
                Context = new PromptContext("/", terminal, Theme.Dark, Now),
                Configuration = new PromptConfiguration(left: new[] { "path" })
            };
            string text = prompt.ToAnsi(new RenderContext(terminal, Theme.Dark), width);
            Assert.InRange(DisplayWidth.Measure(text), 1, width);
            Assert.EndsWith(width == 1 ? ">" : "> ", text);
        }

        [Fact]
        public void CompactPromptMeasuresAWideMarkerInCells() {
            var terminal = TerminalProfile.Fixed(30, 24, ColorDepth.None, GlyphTier.Full);
            var configuration = new PromptConfiguration(PromptStyle.Plain, PromptLayout.Compact, new[] { "path" }, new[] { "time" }, null, false, true,
                new Dictionary<string, PromptSegmentOptions> { ["time"] = new PromptSegmentOptions(new Dictionary<string, string> { ["Format"] = "'RIGHT'" }) }, "界");

            StyledLine line = Assert.Single(PromptRenderer.Build(new PromptContext("/x", terminal, Theme.Dark, Now), configuration, null,
                new RenderContext(terminal, Theme.Dark), 30, false, null, out _, out int rightStart, out _));

            string text = line.PlainText;
            Assert.Equal(30, DisplayWidth.Measure(text));
            Assert.Equal((25, "界 "), (rightStart, text.Substring(text.IndexOf('界'), 2)));
        }

        [Theory]
        [InlineData("5", true)]
        [InlineData("00:00:05", true)]
        [InlineData("7", false)]
        public void DurationThresholdAcceptsSecondsAndTimeSpans(string threshold, bool visible) {
            var terminal = TerminalProfile.Fixed(80, 24, ColorDepth.None, GlyphTier.Ascii);
            var snapshot = new PromptContext("/", terminal, Theme.Dark, Now, duration: TimeSpan.FromSeconds(6));
            var segment = PromptSegments.All.Single(provider => provider.Name == "duration");
            var options = new PromptSegmentOptions(new Dictionary<string, string> { ["Threshold"] = threshold });
            Assert.Equal(visible, segment.Evaluate(snapshot, options) != null);
        }

        [Fact]
        public void CompactPromptWithoutVtLeavesInputAfterAllSegments() {
            var terminal = new TerminalProfile(ColorDepth.None, GlyphTier.Ascii, OutputMode.Interactive, width: 80, isConsoleHandle: true);
            var prompt = new ShellPrompt {
                Context = new PromptContext("project", terminal, Theme.Dark, Now),
                Configuration = new PromptConfiguration(left: new[] { "path" }, right: new[] { "time" },
                    segments: new Dictionary<string, PromptSegmentOptions> {
                        ["time"] = new PromptSegmentOptions(new Dictionary<string, string> { ["Format"] = "'RIGHT CLOCK'" })
                    })
            };
            Assert.Equal("project RIGHT CLOCK > ", prompt.ToAnsi(new RenderContext(terminal, Theme.Dark), terminal.Width));
        }

        [Fact]
        public void StreamPromptKeepsRightContentWithoutCursorMovement() {
            TerminalProfile terminal = TerminalProfile.Fixed(80, 24, ColorDepth.TrueColor, GlyphTier.Basic).WithMode(OutputMode.Stream);
            var prompt = new ShellPrompt {
                Context = new PromptContext("project", terminal, Theme.Dark, Now),
                Configuration = new PromptConfiguration(left: new[] { "path" }, right: new[] { "time" })
            };
            string text = prompt.ToAnsi(new RenderContext(terminal, Theme.Dark), terminal.Width);
            Assert.Contains("> ", text);
            Assert.Contains(Now.ToString("t", terminal.Culture), text);
            Assert.DoesNotContain("\u001b[s", text);
            Assert.DoesNotContain("\u001b[u", text);
        }

        [Fact]
        public void StaticPromptReadsAsyncValuesOnlyAfterTheHostRefreshes() {
            var queue = new Queue<Action>();
            using var engine = new PromptEngine(new[] { new Provider("git", PromptSegmentKind.Async,
                _ => new PromptSegmentValue("observed-branch", ThemeToken.Info)) }, () => Now, queue.Enqueue);
            var terminal = TerminalProfile.Fixed(80, 24, ColorDepth.None, GlyphTier.Ascii);
            var snapshot = new PromptContext("/project", terminal, Theme.Dark, Now);
            var configuration = new PromptConfiguration(left: new[] { "git" });
            var prompt = new ShellPrompt { Context = snapshot, Configuration = configuration, Engine = engine };
            var render = new RenderContext(terminal, Theme.Dark);
            var export = new ExportOptions { Width = 80 };

            prompt.Measure(new Constraints(80), render);
            Assert.Equal("> ", prompt.ToAnsi(render, 80));
            Assert.DoesNotContain("observed-branch", ConsoleExporter.ToSvg(prompt, export));
            Assert.Empty(queue);
            Assert.Empty(engine.Readings);

            engine.Refresh(snapshot, configuration);
            Assert.Single(queue);
            queue.Dequeue()();
            Assert.Contains("observed-branch", prompt.ToAnsi(render, 80));
            Assert.Contains("observed-branch", ConsoleExporter.ToSvg(prompt, export));
            Assert.Empty(queue);
        }

        [Fact]
        public void CacheCoalescesProbesKeepsTheLastValueAndDiscardsAnotherLocation() {
            DateTimeOffset clock = Now;
            var queued = new Queue<Action>();
            int changes = 0;
            using var engine = new PromptEngine(new[] { new Provider("git", PromptSegmentKind.Async,
                snapshot => new PromptSegmentValue(snapshot.Path, ThemeToken.Info)) }, () => clock, queued.Enqueue);
            engine.Changed += _ => changes++;
            var options = new PromptSegmentOptions();
            PromptSegmentReading Read(string path) => engine.Get("git",
                new PromptContext(path, TerminalProfile.Fixed(80, 24), Theme.Dark, clock), options);

            Assert.Null(Read("/work/first").Value);
            Assert.Null(Read("/work/first").Value);
            Assert.Single(queued);
            queued.Dequeue()();
            Assert.Equal(1, changes);
            Assert.Equal("/work/first", Read("/work/first").Value?.Text);
            clock += TimeSpan.FromSeconds(6);
            PromptSegmentReading expired = Read("/work/first");
            Assert.Equal("/work/first", expired.Value?.Text);
            Assert.Single(queued);
            Assert.Null(Read("/work/next").Value);
            queued.Dequeue()(); // The first location was superseded before the refresh could run.
            Assert.Equal(1, changes);
            queued.Dequeue()();
            Assert.Equal("/work/next", Read("/work/next").Value?.Text);
            Assert.Equal(2, changes);
        }

        [Fact]
        public void AnExpiredValueIsStaleOnlyUntilARefreshStarts() {
            DateTimeOffset clock = Now;
            var queue = new Queue<Action>();
            using var engine = new PromptEngine(new[] { new Provider("git", PromptSegmentKind.Async,
                _ => new PromptSegmentValue("main", ThemeToken.Info)) }, () => clock, queue.Enqueue);
            var context = new PromptContext("/repo", TerminalProfile.Fixed(80, 24), Theme.Dark, Now);
            var options = new PromptSegmentOptions();
            int changes = 0;
            engine.Changed += _ => changes++;
            engine.Get("git", context, options);
            queue.Dequeue()();
            clock = clock.AddSeconds(6);
            Assert.True(engine.Observe("git", context, options).IsStale);
            Assert.False(engine.Get("git", context, options).IsStale);
            queue.Dequeue()();
            Assert.False(engine.Get("git", context, options).IsStale);
            Assert.Equal(1, changes);
        }

        [Theory]
        [InlineData("main ~1", 1)]
        [InlineData("main +1", 2)]
        public void ANewHistoryEntryKeepsTheLastValueCurrentAndRepaintsOnlyWhenItChanges(string next, int expectedChanges) {
            var queue = new Queue<Action>();
            using var engine = new PromptEngine(new[] { new Provider("git", PromptSegmentKind.Async,
                context => new PromptSegmentValue(context.HistoryId == 1 ? "main ~1" : next, ThemeToken.Info)) },
                () => Now, queue.Enqueue);
            int changes = 0;
            engine.Changed += _ => changes++;
            var options = new PromptSegmentOptions();
            PromptSegmentReading Read(long id) => engine.Get("git",
                new PromptContext("/repo", TerminalProfile.Fixed(80, 24), Theme.Dark, Now, historyId: id), options);
            Read(1);
            queue.Dequeue()();
            PromptSegmentReading afterCommand = Read(2);
            Assert.Equal("main ~1", afterCommand.Value?.Text);
            Assert.False(afterCommand.IsStale);
            Assert.Single(queue);
            queue.Dequeue()();
            Assert.Equal(next, Read(2).Value?.Text);
            Assert.False(Read(2).IsStale);
            Assert.Equal(expectedChanges, changes);
        }

        [Fact]
        public void ARefreshThatMissesItsBudgetMutesTheKeptValueUntilAnAnswerArrives() {
            var queue = new Queue<Action>();
            var deadlines = new List<Action>();
            bool slow = false;
            using var engine = new PromptEngine(new[] { new Provider("git", PromptSegmentKind.Async, context => {
                if (slow) { deadlines[deadlines.Count - 1](); }
                return new PromptSegmentValue("main", ThemeToken.Info);
            }) }, () => Now, queue.Enqueue, (_, expire) => { deadlines.Add(expire); return new Release(); });
            int changes = 0;
            engine.Changed += _ => changes++;
            var options = new PromptSegmentOptions();
            PromptSegmentReading Read(long id) => engine.Get("git",
                new PromptContext("/repo", TerminalProfile.Fixed(80, 24), Theme.Dark, Now, historyId: id), options);
            Read(1);
            queue.Dequeue()();
            Assert.Equal(1, changes);

            slow = true;
            Assert.False(Read(2).IsStale);
            queue.Dequeue()();
            PromptSegmentReading late = Read(2);
            Assert.True(late.IsStale);
            Assert.Equal("main", late.Value?.Text);
            Assert.Equal(2, changes);

            slow = false;
            Assert.True(Read(3).IsStale);
            queue.Dequeue()();
            Assert.False(Read(3).IsStale);
            Assert.Equal(3, changes);
        }

        [Fact]
        public void ResultsThatArriveTogetherShareOneRepaintAndALaterResultGetsAnother() {
            var queue = new Queue<Action>();
            var scheduled = new List<Action>();
            using var engine = new PromptEngine(new[] {
                new Provider("dotnet", PromptSegmentKind.Async, _ => new PromptSegmentValue("8.0", ThemeToken.Info)),
                new Provider("node", PromptSegmentKind.Async, _ => new PromptSegmentValue("22", ThemeToken.Info))
            }, () => Now, queue.Enqueue);
            var gate = new PromptRepaintGate((_, repaint) => scheduled.Add(repaint));
            int repaints = 0;
            engine.Changed += _ => gate.Request(() => repaints++);
            var context = new PromptContext("/repo", TerminalProfile.Fixed(80, 24), Theme.Dark, Now);
            engine.Refresh(context, new PromptConfiguration(left: new[] { "dotnet", "node" }));
            queue.Dequeue()();
            queue.Dequeue()();
            Assert.Single(scheduled);
            Assert.Equal(0, repaints);
            scheduled[0]();
            Assert.Equal(1, repaints);

            engine.Refresh(new PromptContext("/other", TerminalProfile.Fixed(80, 24), Theme.Dark, Now), new PromptConfiguration(left: new[] { "dotnet" }));
            queue.Dequeue()();
            Assert.Equal(2, scheduled.Count);
        }


        [Fact]
        public void AnUnbornBranchShowsItsNameAndStagedCount() {
            PromptSegmentValue result = Assert.IsType<PromptSegmentValue>(PromptSegments.GitValue(new[] {
                "# branch.oid (initial)", "# branch.head main", "1 A. file"
            }, null, true));
            Assert.Equal("main +1", result.Text);
        }

        [Fact]
        public void PromptStripsDirectionalOverridesAndIsolates() {
            var terminal = TerminalProfile.Fixed(80, 24, ColorDepth.None, GlyphTier.Ascii);
            var prompt = new ShellPrompt {
                Context = new PromptContext("work\u202e\u202c\u2066\u2069tree", terminal, Theme.Dark, Now),
                Configuration = new PromptConfiguration(left: new[] { "path" })
            };
            Assert.Equal("worktree > ", prompt.ToAnsi(new RenderContext(terminal, Theme.Dark), terminal.Width));
        }

        [Fact]
        public void PorcelainGitProvidesCountsAndMarksDetachedConflicts() {
            PromptSegmentValue result = Assert.IsType<PromptSegmentValue>(PromptSegments.GitValue(new[] {
                "# branch.oid 8de3f60510278d", "# branch.head (detached)", "# branch.upstream origin/main", "# branch.ab +4 -3",
                "# stash 2", "1 M. staged", "1 .M edited", "? new", "u AA conflict"
            }, "merge", true));
            Assert.Equal("8de3f605 +4 -3 +1 ~1 ?1 !1 stash:2 merge", result.Text);
            Assert.Equal(ThemeToken.Fail, result.Role);
        }

        [Theory]
        [InlineData(true, null, "0")]
        [InlineData(false, null, "1")]
        [InlineData(false, 37, "37")]
        [InlineData(true, 7, "0")]
        public void ShellIntegrationMarksTheLastOutcomeAndEncodesTheDirectory(bool success, int? native, string expected) {
            var snapshot = new PromptContext("/tmp/project name", TerminalProfile.Fixed(80, 24), Theme.Dark, Now,
                succeeded: success, exitCode: native);
            string start = PromptShellIntegration.Start(snapshot, previousCommand: true);
            Assert.StartsWith("\u001b]133;D;" + expected + "\u001b\\", start);
            Assert.Contains("\u001b]7;file:///tmp/project%20name\u001b\\", start);
            Assert.EndsWith("\u001b]133;A\u001b\\", start);
            Assert.Equal("\u001b]133;B\u001b\\", PromptShellIntegration.Input);
            Assert.Equal("\u001b]133;C\u001b\\", PromptShellIntegration.Output);
        }

        private sealed class Provider : IPromptSegment {
            private readonly Func<PromptContext, PromptSegmentValue?> _value;
            internal Provider(string name, PromptSegmentKind kind, Func<PromptContext, PromptSegmentValue?> value) {
                Name = name; Kind = kind; _value = value;
            }
            public string Name { get; }
            public PromptSegmentKind Kind { get; }
            public PromptSegmentValue? Evaluate(PromptContext context, PromptSegmentOptions options) => _value(context);
        }

        private sealed class Release : IDisposable {
            public void Dispose() { }
        }
    }
}
