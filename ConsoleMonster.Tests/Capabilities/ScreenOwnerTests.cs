using System;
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
