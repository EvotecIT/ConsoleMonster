using System;
using System.Linq;
using System.Threading;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Live;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;
using ConsoleMonster.Testing;
using ConsoleMonster.Tests.Rendering;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Capabilities {
    /// <summary>A component that owns the console screen turns console live output into append-only lines.</summary>
    [Collection("Live sessions")]
    public sealed class ScreenOwnerTests {
        [Fact]
        public void UseScreenOwner_InteractiveConsole_StreamsUntilReleased() {
            WithConsoleProfile(TerminalProfile.Fixed(80, 24, mode: OutputMode.Interactive), () => {
                Assert.Null(Terminal.ScreenOwner);
                IDisposable outer = Terminal.UseScreenOwner("dashboard");
                IDisposable inner = Terminal.UseScreenOwner("nested host");
                Assert.Equal("nested host", Terminal.ScreenOwner);
                Assert.Equal(OutputMode.Stream, Terminal.GetCurrentProfile().Mode);
                Assert.Equal(OutputMode.Stream, Terminal.Target.Profile.Mode);
                inner.Dispose();
                inner.Dispose();
                Assert.Equal("dashboard", Terminal.ScreenOwner);
                Assert.Equal(OutputMode.Stream, Terminal.GetCurrentProfile().Mode);
                outer.Dispose();
                Assert.Null(Terminal.ScreenOwner);
                Assert.Equal(OutputMode.Interactive, Terminal.GetCurrentProfile().Mode);
            });
        }

        [Fact]
        public void UseScreenOwner_PlainConsoleOrOtherTarget_IsUnchanged() {
            WithConsoleProfile(TerminalProfile.Fixed(80, 24, mode: OutputMode.Plain), () => {
                using (Terminal.UseScreenOwner("dashboard")) {
                    Assert.Equal(OutputMode.Plain, Terminal.GetCurrentProfile().Mode);
                    // A recording or another target is not the screen the owner draws.
                    RecordingTarget target = TestTerminal.Target();
                    TerminalProfile own = target.Profile.WithMode(OutputMode.Interactive);
                    using (Terminal.Use(new RecordingTarget(own))) {
                        Assert.Equal(OutputMode.Interactive, Terminal.GetCurrentProfile().Mode);
                    }
                }
            });
        }

        [Fact]
        public void UseScreenOwner_HostPolicyAsksForInteractive_StillStreams() {
            WithConsoleProfile(TerminalProfile.Fixed(80, 24, mode: OutputMode.Stream), () => {
                using (Terminal.UseProfilePolicy(profile => profile.WithMode(OutputMode.Interactive)))
                using (Terminal.UseScreenOwner("dashboard")) {
                    Assert.Equal(OutputMode.Stream, Terminal.GetCurrentProfile().Mode);
                    Assert.Equal(OutputMode.Stream, Terminal.Target.Profile.Mode);
                }
            });
        }

        // A session already drawing when another component takes the screen: it clears its area and draws nothing while
        // the owner holds the screen, keeps applying updates, and draws the current state again afterwards.
        [Fact]
        public void YieldScreen_RunningInlineSession_DrawsNothingUntilReclaimed() {
            StringTerminalWriter writer = new StringTerminalWriter();
            TerminalProfile profile = TerminalProfile.Fixed(40, 10, ColorDepth.None);
            LiveSessionOptions options = new LiveSessionOptions {
                Mode = LiveMode.Inline,
                Output = new InlineOutput(writer, profile, false),
                Profile = profile,
                HandleCancelKey = false,
                CaptureConsole = false,
                FramesPerSecond = 60,
                WindowSource = () => new[] { 0, 0, 40, 10 }
            };
            using (LiveSession session = new LiveSession(new ProgressBar("Build", "build") { Total = 4 }, options)) {
                session.Start();
                // Its own output exempts it from following an owner; the yield itself is what the console session does.
                Assert.False(session.FollowsScreenOwner);
                session.Post(new LiveEvent("build", "advance", value: 1));
                Assert.True(SpinWait.SpinUntil(() => writer.ToString().Contains("1/4"), 3000));
                Assert.True(session.YieldScreen());
                Assert.False(session.YieldScreen());
                string during = writer.ToString();
                session.Post(new LiveEvent("build", "advance", value: 2));
                Thread.Sleep(250);
                Assert.Equal(during, writer.ToString());
                session.ReclaimScreen();
                Assert.True(SpinWait.SpinUntil(() => writer.ToString().Length > during.Length && writer.ToString().Substring(during.Length).Contains("3/4"), 3000));
                session.Stop();
            }
        }

        // While an owner holds the screen, its console writes reach the console instead of the yielded session's capture;
        // text written before keeps its place in the session log, and capture resumes when the screen comes back.
        [Fact]
        public void YieldScreen_CapturingSession_LetsTheOwnersConsoleOutputThrough() {
            System.IO.TextWriter original = Console.Out;
            using var stdout = new System.IO.StringWriter();
            Console.SetOut(stdout);
            try {
                RecordingTarget target = TestTerminal.Target();
                using (LiveSession session = new LiveSession(new LogRegion(), new LiveSessionOptions {
                    Target = target, CaptureConsole = true, Discoverable = false, HandleCancelKey = false, PrintFinalState = false, StreamHeartbeat = TimeSpan.Zero
                })) {
                    session.Start();
                    Console.Write("before the owner");
                    Assert.True(session.YieldScreen());
                    Console.WriteLine("owner frame");
                    Assert.Contains("owner frame", stdout.ToString());
                    session.ReclaimScreen();
                    Console.WriteLine("after the owner");
                    session.Stop();
                }
                Assert.DoesNotContain("before the owner", stdout.ToString());
                Assert.DoesNotContain("after the owner", stdout.ToString());
                Assert.Contains("before the owner", target.Text);
                Assert.Contains("after the owner", target.Text);
                Assert.DoesNotContain("owner frame", target.Text);
            } finally { Console.SetOut(original); }
        }

        [Fact]
        public void YieldScreen_OneShotWrites_GoStraightToTheConsoleAndQueuedLinesWait() {
            StringTerminalWriter writer = new StringTerminalWriter();
            TerminalProfile profile = TerminalProfile.Fixed(40, 10, ColorDepth.None);
            LiveSessionOptions options = new LiveSessionOptions {
                Mode = LiveMode.Inline, Output = new InlineOutput(writer, profile, false), Profile = profile,
                HandleCancelKey = false, CaptureConsole = false, FramesPerSecond = 60, WindowSource = () => new[] { 0, 0, 40, 10 }
            };
            using (LiveSession session = new LiveSession(new ProgressBar("Build", "build") { Total = 4 }, options)) {
                session.Start();
                Assert.True(SpinWait.SpinUntil(() => writer.ToString().Contains("0/4"), 3000));
                Assert.True(session.YieldScreen());
                var block = new ConsoleWriteBlock(new[] { new global::ConsoleMonster.Canvas.CellBuffer(5, 1) });
                // Terminal.Write falls back to writing the block itself when both routes decline it.
                Assert.False(session.TryWriteAbove(block));
                Assert.False(session.TryWriteFallback(block));
                string during = writer.ToString();
                session.Post(new LiveEvent("$log", "write", text: "queued while yielded", status: "info"));
                Assert.True(session.Flush(TimeSpan.FromSeconds(5)));
                Assert.Equal(during, writer.ToString());
                session.ReclaimScreen();
                Assert.True(SpinWait.SpinUntil(() => writer.ToString().Contains("queued while yielded"), 3000));
                session.Stop();
            }
        }

        // Lines written one by one stay in order when a full-screen session gives up the screen: the waiting ones are
        // printed first, before the writer's next line goes straight to the console.
        [Fact]
        public void YieldScreen_FullScreenSession_PrintsWaitingWritesFirst() {
            var output = new global::ConsoleMonster.Tests.Live.FakeOutput(live: true);
            using (LiveSession session = new LiveSession(new ProgressBar("Build", "build") { Total = 4 }, global::ConsoleMonster.Tests.Live.LiveSessionTests.Options(output))) {
                session.Start();
                Assert.True(session.TryWriteAbove(Line("1")));
                Assert.True(session.TryWriteAbove(Line("2")));
                Assert.True(session.TryWriteAbove(Line("3")));
                Assert.True(session.YieldScreen());
                Assert.Equal(new[] { "1", "2", "3" }, output.Lines);
                Assert.Equal(new[] { "end", "line", "line", "line" }, output.Calls.Where(call => call == "end" || call == "line"));
                Assert.False(session.TryWriteAbove(Line("4")));
                session.ReclaimScreen();
                Assert.True(session.TryWriteAbove(Line("5")));
                session.Stop();
                Assert.Equal(new[] { "1", "2", "3", "5" }, output.Lines);
            }
        }

        private static ConsoleWriteBlock Line(string text) => new ConsoleWriteBlock(new[] { global::ConsoleMonster.Text.StyledLine.From(text) }, true);

        [Fact]
        public void YieldScreen_OutputFailsPartWay_LeavesTheSessionDrawing() {
            int calls = 0;
            var output = new global::ConsoleMonster.Tests.Live.FakeOutput(live: true) { Ending = () => { if (Interlocked.Increment(ref calls) == 1) { throw new System.IO.IOException("console gone"); } } };
            using (LiveSession session = new LiveSession(new ProgressBar("Build", "build") { Total = 4 }, global::ConsoleMonster.Tests.Live.LiveSessionTests.Options(output))) {
                session.Start();
                Assert.Throws<System.IO.IOException>(() => session.YieldScreen());
                Assert.False(session.ScreenYielded);
                Assert.False(session.IsPaused);
                // The failed attempt left nothing behind, so a later owner can still take the screen.
                Assert.True(session.YieldScreen());
                session.ReclaimScreen();
                Assert.False(session.IsPaused);
                session.Stop();
            }
        }

        // A callback that moved the session out of the way before an owner took the screen does not bring it back when it
        // returns; the session draws again only when the owner releases the screen.
        [Fact]
        public void WriteOutside_OwnerTakesTheScreenDuringTheCallback_DrawingWaitsForTheRelease() {
            var output = new global::ConsoleMonster.Tests.Live.FakeOutput(live: true);
            using (LiveSession session = new LiveSession(new ProgressBar("Build", "build") { Total = 4 }, global::ConsoleMonster.Tests.Live.LiveSessionTests.Options(output))) {
                session.Start();
                Assert.True(SpinWait.SpinUntil(() => output.Frames > 0, 3000));
                session.WriteOutside(() => {
                    Thread owner = new Thread(() => session.YieldScreen());
                    owner.Start();
                    Assert.True(owner.Join(TimeSpan.FromSeconds(10)));
                });
                int begins = output.Calls.Count(call => call == "begin");
                int frames = output.Frames;
                Thread.Sleep(200);
                Assert.Equal(frames, output.Frames);
                Assert.Equal(begins, output.Calls.Count(call => call == "begin"));
                session.ReclaimScreen();
                Assert.True(SpinWait.SpinUntil(() => output.Frames > frames, 3000));
                session.Stop();
            }
        }

        [Fact]
        public void WriteOutside_WhileYielded_RunsOneCallbackAtATime() {
            var output = new global::ConsoleMonster.Tests.Live.FakeOutput(live: true);
            using (LiveSession session = new LiveSession(new ProgressBar("Build", "build") { Total = 4 }, global::ConsoleMonster.Tests.Live.LiveSessionTests.Options(output))) {
                session.Start();
                Assert.True(session.YieldScreen());
                int inside = 0;
                int most = 0;
                Thread[] writers = Enumerable.Range(0, 4).Select(_ => new Thread(() => session.WriteOutside(() => {
                    int now = Interlocked.Increment(ref inside);
                    int seen;
                    do { seen = Volatile.Read(ref most); } while (now > seen && Interlocked.CompareExchange(ref most, now, seen) != seen);
                    Thread.Sleep(50);
                    Interlocked.Decrement(ref inside);
                }))).ToArray();
                foreach (Thread writer in writers) { writer.Start(); }
                foreach (Thread writer in writers) { Assert.True(writer.Join(TimeSpan.FromSeconds(10))); }
                Assert.Equal(1, most);
                session.ReclaimScreen();
                session.Stop();
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData(" ")]
        public void UseScreenOwner_NoOwnerName_Throws(string? owner) => Assert.Throws<ArgumentException>(() => Terminal.UseScreenOwner(owner!));

        private static void WithConsoleProfile(TerminalProfile profile, Action test) {
            TerminalProfile previous = Terminal.Profile;
            bool explicitProfile = Terminal.HasExplicitProfile;
            try {
                Terminal.Profile = profile;
                test();
            } finally {
                if (explicitProfile) { Terminal.Profile = previous; } else { Terminal.Refresh(); }
            }
        }
    }
}
