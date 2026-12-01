using System;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Output;
using ConsoleMonster.Testing;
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
