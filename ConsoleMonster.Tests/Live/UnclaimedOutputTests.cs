using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Live;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Live {
    [Collection("Live sessions")]
    public sealed class UnclaimedOutputTests {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task UnclaimedInvalidMarkup_IsLiteralAndDoesNotStopLaterEvents(bool live) {
            bool strict = ConsoleMonster.Text.Markup.Strict;
            try {
                ConsoleMonster.Text.Markup.Strict = true;
                FakeOutput output = new FakeOutput(live);
                TaskCompletionSource<bool> applied = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                FakeTarget fence = new FakeTarget { Applying = _ => applied.TrySetResult(true) };
                using (LiveSession session = new LiveSession(fence, LiveSessionTests.Options(output))) {
                    session.Start();
                    session.Post(new LiveEvent("$log", "write", text: "[pass]broken", isMarkup: true));
                    session.Write("later-line");
                    session.Post(new LiveEvent("work", "fence"));
                    await Observed(applied.Task);
                    Assert.True(session.IsRunning);
                    session.Stop();
                    Assert.Equal(new[] { "[pass]broken", "later-line" }, output.Lines);
                    Assert.Equal(1, session.ApplyErrors);
                    Assert.IsType<FormatException>(session.LastError);
                    Assert.Equal(0, session.EventsDropped);
                    Assert.Equal(3, session.EventsApplied);
                }
            } finally { ConsoleMonster.Text.Markup.Strict = strict; }
        }

        [Theory]
        [InlineData(LiveMode.FullScreen)]
        [InlineData(LiveMode.Inline)]
        public async Task StreamWithoutLog_WritesCapturedAndPostedLinesBeforeStopInApplyOrder(LiveMode mode) {
            FakeOutput output = new FakeOutput(false);
            TaskCompletionSource<bool> applied = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            FakeTarget fence = new FakeTarget { Applying = e => applied.TrySetResult(true) };
            LiveSessionOptions options = LiveSessionTests.Options(output);
            options.Mode = mode;
            options.CaptureConsole = true;
            using (LiveSession session = new LiveSession(fence, options)) {
                session.Start();
                Console.WriteLine("console-line");
                session.Write("session-line");
                session.Post(new LiveEvent("$log", "write", text: "[pass]host-line[/]", isMarkup: true));
                session.Post(new LiveEvent("work", "fence"));
                await Observed(applied.Task);
                Assert.True(session.IsRunning);
                Assert.Equal(new[] { "console-line", "session-line", "host-line" }, output.Lines);
                Assert.DoesNotContain("end", output.Calls);
                session.Stop();
                Assert.Equal(0, session.EventsDropped);
                Assert.Equal(session.EventsPosted, session.EventsApplied);
            }
        }

        // A row written while the session closes waits behind the rows it accepted before, which are still queued.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ConsoleWrites_KeepTheirOrderWhileTheSessionStops(bool live) {
            FakeOutput output = new FakeOutput(live);
            using System.Threading.ManualResetEventSlim release = new System.Threading.ManualResetEventSlim();
            TaskCompletionSource<bool> busy = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            FakeTarget target = new FakeTarget { Applying = _ => { busy.TrySetResult(true); release.Wait(TimeSpan.FromSeconds(10)); } };
            LiveSessionOptions options = LiveSessionTests.Options(output);
            options.StopOnCancellation = true;
            using (LiveSession session = new LiveSession(target, options)) {
                session.Start();
                session.Post(new LiveEvent("work", "fence"));
                await Observed(busy.Task);
                Assert.True(session.TryWriteAbove(Line("1")));
                session.Write("log");
                Assert.True(session.TryWriteAbove(Line("2")));
                session.Cancel();
                Assert.False(session.TryWriteAbove(Line("3")));
                Assert.True(session.TryWriteFallback(Line("3")));
                Assert.True(session.TryWriteFallback(Line("4")));
                release.Set();
                session.Stop();
                Assert.Equal(new[] { "1", "log", "2", "3", "4" }, output.Lines);
            }
        }

        // Handing over the screen prints the waiting write early. The event it left in the queue must not take a later one.
        [Fact]
        public async Task ConsoleWrites_KeepTheirPlaceAfterAnEarlierOnePrintedEarly() {
            FakeOutput output = new FakeOutput();
            using System.Threading.ManualResetEventSlim release = new System.Threading.ManualResetEventSlim();
            TaskCompletionSource<bool> busy = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            FakeTarget target = new FakeTarget { Applying = _ => { busy.TrySetResult(true); release.Wait(TimeSpan.FromSeconds(10)); } };
            using (LiveSession session = new LiveSession(target, LiveSessionTests.Options(output))) {
                session.Start();
                session.Post(new LiveEvent("work", "fence"));
                await Observed(busy.Task);
                Assert.True(session.TryWriteAbove(Line("1")));
                Assert.True(session.YieldScreen());
                Assert.Equal(new[] { "1" }, output.Lines);
                session.ReclaimScreen();
                session.Write("2");
                Assert.True(session.TryWriteAbove(Line("3")));
                release.Set();
                session.Stop();
                Assert.Equal(new[] { "1", "2", "3" }, output.Lines);
            }
        }

        // A flush waits only for the lines before it. A line written after the stop still comes after all of them.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Flush_WhileTheSessionStops_KeepsTheLateLineLast(bool live) {
            FakeOutput output = new FakeOutput(live);
            using System.Threading.ManualResetEventSlim release = new System.Threading.ManualResetEventSlim();
            TaskCompletionSource<bool> busy = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            FakeTarget target = new FakeTarget { Applying = _ => { busy.TrySetResult(true); release.Wait(TimeSpan.FromSeconds(10)); } };
            LiveSessionOptions options = LiveSessionTests.Options(output);
            options.StopOnCancellation = true;
            if (live) { options.Mode = LiveMode.Inline; }
            using (LiveSession session = new LiveSession(target, options)) {
                session.Start();
                session.Post(new LiveEvent("work", "fence"));
                await Observed(busy.Task);
                Assert.True(session.TryWriteAbove(Line("1")));
                Assert.False(session.Flush(TimeSpan.Zero));
                Assert.True(session.TryWriteAbove(Line("2")));
                session.Cancel();
                Assert.True(session.TryWriteFallback(Line("3")));
                release.Set();
                session.Stop();
            }
            Assert.Equal(new[] { "1", "2", "3" }, output.Lines);
        }

        // A write behind other output that the session has not got to yet waits with it.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task YieldScreen_WhileOtherOutputWaits_KeepsTheOrder(bool log) {
            FakeOutput output = new FakeOutput();
            using System.Threading.ManualResetEventSlim release = new System.Threading.ManualResetEventSlim();
            TaskCompletionSource<bool> busy = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            FakeTarget target = new FakeTarget { Applying = _ => { busy.TrySetResult(true); release.Wait(TimeSpan.FromSeconds(10)); } };
            using (LiveSession session = new LiveSession(target, LiveSessionTests.Options(output))) {
                session.Start();
                session.Post(new LiveEvent("work", "fence"));
                await Observed(busy.Task);
                Assert.True(session.TryWriteAbove(Line("1")));
                if (log) { session.Write("log"); } else { session.Post(new LiveEvent("work", "write")); }
                Assert.True(session.TryWriteAbove(Line("2")));
                Assert.True(session.YieldScreen());
                Assert.Equal(new[] { "1" }, output.Lines);
                session.ReclaimScreen();
                release.Set();
                session.Stop();
                Assert.Equal(log ? new[] { "1", "log", "2" } : new[] { "1", "2" }, output.Lines);
            }
        }

        [Fact]
        public async Task ConsoleWrites_AfterStop_StayBehindTheOnesThatWait() {
            FakeOutput output = new FakeOutput(live: false);
            using System.Threading.SemaphoreSlim step = new System.Threading.SemaphoreSlim(0);
            using System.Threading.SemaphoreSlim entered = new System.Threading.SemaphoreSlim(0);
            FakeTarget target = new FakeTarget { Applying = _ => { entered.Release(); step.Wait(TimeSpan.FromSeconds(10)); } };
            LiveSessionOptions options = LiveSessionTests.Options(output);
            options.StopOnCancellation = true;
            using (LiveSession session = new LiveSession(target, options)) {
                session.Start();
                session.Post(new LiveEvent("work", "one"));
                Assert.True(await entered.WaitAsync(TimeSpan.FromSeconds(10)));
                session.Post(new LiveEvent("work", "two"));
                session.Cancel();
                Assert.True(session.TryWriteFallback(Line("1")));
                step.Release();
                Assert.True(await entered.WaitAsync(TimeSpan.FromSeconds(10)));
                Assert.True(session.TryWriteFallback(Line("2")));
                step.Release();
                session.Stop();
            }
            Assert.Equal(new[] { "1", "2" }, output.Lines);
        }

        // A line that could not be written while the screen was handed over is still printed later.
        [Fact]
        public void YieldScreen_WhenAWriteFails_KeepsTheLine() {
            FakeOutput output = new FakeOutput();
            bool failed = false;
            output.WritingLine = _ => { if (!failed) { failed = true; throw new System.IO.IOException("busy"); } };
            using (LiveSession session = new LiveSession(new FakeTarget(), LiveSessionTests.Options(output))) {
                session.Start();
                Assert.True(session.TryWriteAbove(Line("kept")));
                Assert.Throws<System.IO.IOException>(() => session.YieldScreen());
                Assert.True(session.YieldScreen());
                Assert.Equal(new[] { "kept", "kept" }, output.Lines);
                session.ReclaimScreen();
                session.Stop();
                Assert.Null(session.Failure);
            }
        }

        // The line that failed is printed later; the ones before it are not printed again.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void YieldScreen_WhenAWriteFailsPartWay_ContinuesWithTheLineThatFailed(bool again) {
            FakeOutput output = new FakeOutput();
            List<string> written = new List<string>();
            bool failed = false;
            output.WritingLine = line => {
                if (line.PlainText == "second" && !failed) { failed = true; throw new System.IO.IOException("busy"); }
                written.Add(line.PlainText);
            };
            using (LiveSession session = new LiveSession(new FakeTarget(), LiveSessionTests.Options(output))) {
                session.Start();
                Assert.True(session.TryWriteAbove(new ConsoleWriteBlock(new[] { StyledLine.From("first"), StyledLine.From("second"), StyledLine.From("third") }, true)));
                Assert.Throws<System.IO.IOException>(() => session.YieldScreen());
                if (again) {
                    Assert.True(session.YieldScreen());
                    session.ReclaimScreen();
                }
                session.Stop();
            }
            Assert.Equal(new[] { "first", "second", "third" }, written);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        [InlineData(false, true)]
        public void YieldScreen_WhenTheWriterFails_PrintsTheLineOnce(bool inline, bool whileFlushing) {
            FailingWriter writer = new FailingWriter { WhileFlushing = whileFlushing };
            ConsoleMonster.Capabilities.TerminalProfile profile = ConsoleMonster.Capabilities.TerminalProfile.Fixed(40, 10, ConsoleMonster.Capabilities.ColorDepth.None);
            LiveSessionOptions options = new LiveSessionOptions {
                Mode = inline ? LiveMode.Inline : LiveMode.FullScreen, Profile = profile,
                Output = inline ? new ConsoleMonster.Rendering.InlineOutput(writer, profile, false) : new ConsoleMonster.Rendering.VtOutput(writer, profile, false),
                HandleCancelKey = false, CaptureConsole = false, WindowSource = () => new[] { 0, 0, 40, 10 }
            };
            using System.Threading.ManualResetEventSlim release = new System.Threading.ManualResetEventSlim();
            using System.Threading.ManualResetEventSlim busy = new System.Threading.ManualResetEventSlim();
            FakeTarget target = new FakeTarget { Applying = _ => { busy.Set(); release.Wait(TimeSpan.FromSeconds(10)); } };
            using (LiveSession session = new LiveSession(target, options)) {
                session.Start();
                session.Post(new LiveEvent("work", "fence"));
                Assert.True(busy.Wait(TimeSpan.FromSeconds(5)));
                Assert.True(session.TryWriteAbove(Line("kept")));
                Assert.Throws<System.IO.IOException>(() => session.YieldScreen());
                Assert.True(session.YieldScreen());
                Assert.True(writer.Failed);
                Assert.Equal(2, writer.Text.ToString().Split(new[] { "kept" }, StringSplitOptions.None).Length);
                session.ReclaimScreen();
                release.Set();
                session.Stop();
            }
        }

        // A stream output blocked in a callback must not block, or deadlock with, a later console write after Stop gave up on it.
        [Fact]
        public async Task ConsoleWrites_DoNotWaitForABlockedStreamAfterStop() {
            FakeOutput output = new FakeOutput(live: false);
            using System.Threading.ManualResetEventSlim release = new System.Threading.ManualResetEventSlim();
            TaskCompletionSource<bool> busy = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            output.WritingLine = _ => { if (busy.TrySetResult(true)) { release.Wait(TimeSpan.FromSeconds(20)); } };
            LiveSession session = new LiveSession(new FakeTarget(), LiveSessionTests.Options(output));
            try {
                session.Start();
                Assert.True(session.TryWriteAbove(Line("1")));
                await Observed(busy.Task);
                Assert.True(session.TryWriteAbove(Line("2")));
                session.Write("3");
                session.Stop();
                Task<bool> write = Task.Run(() => session.TryWriteFallback(Line("4")));
                Assert.Same(write, await Task.WhenAny(write, Task.Delay(TimeSpan.FromSeconds(5))));
                Assert.True(await write);
            } finally {
                release.Set();
                session.Dispose();
            }
            Assert.True(await Observed(session.OutputStopped));
            Assert.Equal(new[] { "1", "2", "3", "4" }, output.Lines);
        }

        // The alternate screen is thrown away when it closes: a flush in between must not print waiting lines there.
        [Fact]
        public void Flush_DuringFullScreen_KeepsWaitingLinesForTheScrollback() {
            FakeOutput output = new FakeOutput();
            using (LiveSession session = new LiveSession(new FakeTarget(), LiveSessionTests.Options(output))) {
                session.Start();
                Assert.True(session.TryWriteAbove(Line("kept")));
                Assert.True(session.Flush(TimeSpan.FromSeconds(5)));
                session.Stop();
                string[] calls = output.Calls.ToArray();
                Assert.Equal(new[] { "kept" }, output.Lines);
                Assert.True(Array.IndexOf(calls, "line") > Array.IndexOf(calls, "end"));
            }
        }

        private static ConsoleWriteBlock Line(string text) => new ConsoleWriteBlock(new[] { ConsoleMonster.Text.StyledLine.From(text) }, true);

        [Fact]
        public async Task NoLog_MultilinePlainAndColouredMessagesKeepTheirLines() {
            foreach (bool live in new[] { false, true }) {
                foreach (string newline in new[] { "\n", "\r\n" }) {
                    FakeOutput output = new FakeOutput(live);
                    TaskCompletionSource<bool> applied = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    TaskCompletionSource<bool> visible = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    FakeTarget fence = new FakeTarget { Applying = _ => applied.TrySetResult(true) };
                    LiveSessionOptions options = LiveSessionTests.Options(output);
                    options.Profile = TerminalProfile.Fixed(60, 18, ColorDepth.None);
                    options.WindowSource = () => new[] { 0, 0, 60, 18 };
                    string[] expected = { "host-first", "host-second", "warning-first", "warning-second", "colour-first", "colour-second" };
                    using (LiveSession session = new LiveSession(fence, options)) {
                        output.Frame = () => {
                            string frame = session.Snapshot()!.ToPlainText();
                            if (expected.All(frame.Contains)) { visible.TrySetResult(true); }
                        };
                        session.Start();
                        session.Post(new LiveEvent("$log", "write", text: "host-first" + newline + "host-second", status: "host"));
                        session.Post(new LiveEvent("$log", "write", text: "warning-first" + newline + "warning-second", status: "warn"));
                        // HostColors emits a balanced styled segment per physical line.
                        session.Post(new LiveEvent("$log", "write", text: "[pass]colour-first[/]" + newline + "[pass]colour-second[/]", isMarkup: true));
                        session.Post(new LiveEvent("work", "fence"));
                        await Observed(applied.Task);
                        if (live) { await Observed(visible.Task); }
                        else { Assert.Equal(expected, output.Lines); }
                        session.Stop();
                        Assert.Equal(expected, output.Lines);
                        Assert.Equal(0, session.EventsDropped);
                        Assert.Equal(session.EventsPosted, session.EventsApplied);
                    }
                }
            }
        }

        [Fact]
        public async Task FullScreenWithoutLog_ShowsABoundedCaptureTailAndRetainsScrollback() {
            FakeOutput output = new FakeOutput();
            TaskCompletionSource<string> visible = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            LiveSessionOptions options = LiveSessionTests.Options(output);
            options.Profile = TerminalProfile.Fixed(50, 12, ColorDepth.None);
            options.WindowSource = () => new[] { 0, 0, 50, 12 };
            options.CaptureConsole = true;
            using (LiveSession session = new LiveSession(new TextBlock("working"), options)) {
                output.Frame = () => {
                    string text = session.Snapshot()!.ToPlainText();
                    if (text.Contains("console-line") && text.Contains("host-line") && text.Contains("warning-line")) { visible.TrySetResult(text); }
                };
                session.Start();
                Console.WriteLine("console-line");
                session.Post(new LiveEvent("$log", "write", text: "[pass]host-line[/]", status: "host", isMarkup: true));
                session.Write("warning-line", "warn");
                await Observed(visible.Task);
                Assert.True(session.IsRunning);
                TaskCompletionSource<string> tail = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                output.Frame = () => {
                    string text = session.Snapshot()!.ToPlainText();
                    if (text.Contains("capture-19")) { tail.TrySetResult(text); }
                };
                for (int i = 0; i < 20; i++) { session.Write("capture-" + i.ToString("D2")); }
                string frame = await Observed(tail.Task);
                Assert.Contains("working", frame);
                Assert.DoesNotContain("capture-00", frame);
                Assert.Equal(4, frame.Split('\n').Count(line => line.Contains("capture-")));
                session.Stop();
                Assert.Equal(new[] { "console-line", "host-line", "warning-line" }.Concat(Enumerable.Range(0, 20).Select(i => "capture-" + i.ToString("D2"))), output.Lines);
                Assert.Equal(0, session.EventsDropped);
                Assert.Equal(23, session.EventsPosted);
                Assert.Equal(session.EventsPosted, session.EventsApplied);
            }
        }

        // Fails once, on the write that has the line.
        private sealed class FailingWriter : ConsoleMonster.Output.ITerminalWriter {
            internal readonly ConsoleMonster.Output.StringTerminalWriter Text = new ConsoleMonster.Output.StringTerminalWriter();
            internal bool Failed;
            internal bool WhileFlushing;
            private bool _failFlush;
            public bool IsConsole => false;
            public void Write(string text) {
                if (!Failed && text.Contains("kept")) {
                    if (!WhileFlushing) { Failed = true; throw new System.IO.IOException("busy"); }
                    _failFlush = true;
                }
                Text.Write(text);
            }
            public void Flush() {
                if (_failFlush && !Failed) { Failed = true; throw new System.IO.IOException("busy"); }
            }
            public void Dispose() { }
        }

        private static async Task<T> Observed<T>(Task<T> task) {
            Assert.Same(task, await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(30))));
            return await task;
        }
    }
}
