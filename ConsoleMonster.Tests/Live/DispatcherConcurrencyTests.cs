using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Live;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;
using Xunit;
using Xunit.Abstractions;

namespace ConsoleMonster.Tests.Live {
    [Collection("Live sessions")]
    public sealed class DispatcherConcurrencyTests {
        private readonly ITestOutputHelper _output;
        public DispatcherConcurrencyTests(ITestOutputHelper output) { _output = output; }

        [Fact]
        public async Task Stream_ManyProducersWriteWholeLinesInExactApplyOrder() {
            const int producers = 16;
            const int updates = 256;
            StringTerminalWriter writer = new StringTerminalWriter();
            TerminalProfile profile = TerminalProfile.Fixed(80, 20, ColorDepth.None, mode: OutputMode.Stream);
            FakeTarget target = new FakeTarget { Description = e => "event-" + e.Key + ":" + e.Value + " payload end" };
            using (LineOutput output = new LineOutput(writer, profile, false))
            using (LiveSession session = new LiveSession(target, new LiveSessionOptions {
                Output = output, Profile = profile, CaptureConsole = false, HandleCancelKey = false,
                StreamTimestamps = false, PrintFinalState = false
            })) {
                session.Start();
                await Observed(Task.WhenAll(Enumerable.Range(0, producers).Select(producer => Task.Run(() => {
                    string key = producer.ToString();
                    for (int i = 0; i < updates; i++) { session.Post(new LiveEvent("work", "set", key, value: i)); }
                }))));
                session.Stop();
                string[] lines = writer.ToString().Replace("\r\n", "\n").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                string[] expected = target.Events.Select(e => "event-" + e.Key + ":" + e.Value + " payload end").ToArray();
                Assert.Equal(producers * updates, lines.Length);
                Assert.Equal(expected, lines);
                Assert.Equal(producers * updates, session.EventsApplied);
                Assert.Equal(session.EventsPosted, session.EventsApplied);
                Assert.Equal(0, session.EventsDropped);
                Assert.Equal(0, session.ApplyErrors);
                foreach (var producer in target.Events.GroupBy(e => e.Key)) {
                    Assert.Equal(Enumerable.Range(0, updates).Select(i => (double)i), producer.Select(e => e.Value));
                }
            }
        }

        [Fact]
        public async Task Flood_PostingFinishesWhileApplyIsBlocked_ThenEveryAcceptedUpdateDrains() {
            const int producers = 32;
            const int updates = 4096;
            TaskCompletionSource<bool> entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (ManualResetEventSlim release = new ManualResetEventSlim()) {
                int active = 0;
                int overlapping = 0;
                FakeTarget target = new FakeTarget();
                target.Applying = e => {
                    if (Interlocked.Increment(ref active) != 1) { Interlocked.Increment(ref overlapping); }
                    try {
                        if (e.Key == "block") {
                            entered.TrySetResult(true);
                            if (!release.Wait(TimeSpan.FromSeconds(30))) { throw new TimeoutException("Flood producer watchdog expired."); }
                        }
                    } finally { Interlocked.Decrement(ref active); }
                };
                using (LiveSession session = new LiveSession(target, LiveSessionTests.Options(new FakeOutput()))) {
                    session.Start();
                    session.Post(new LiveEvent("work", "set", "block"));
                    try {
                        await Observed(entered.Task);
                        long memoryBefore = GC.GetTotalMemory(true);
                        await Observed(Task.WhenAll(Enumerable.Range(0, producers).Select(producer => Task.Run(() => {
                            string key = producer.ToString();
                            for (int i = 0; i < updates; i++) { session.Post(new LiveEvent("work", "set", key, value: i)); }
                        }))));
                        long memoryAfter = GC.GetTotalMemory(true);
                        _output.WriteLine("FLOOD events={0} blockedBacklog={1} retainedManagedBytesDelta={2} managedBytesBefore={3} managedBytesAfter={4}; full-GC observations, not a fixed budget.",
                            producers * updates, session.EventsPosted - session.EventsApplied, memoryAfter - memoryBefore, memoryBefore, memoryAfter);
                        Assert.Equal(1 + producers * updates, session.EventsPosted);
                        Assert.Equal(0, session.EventsApplied);
                        Assert.Equal(0, session.EventsDropped);
                    } finally { release.Set(); }
                    session.Stop();
                    Assert.Equal(1 + producers * updates, target.Events.Count);
                    Assert.Equal(session.EventsPosted, session.EventsApplied);
                    Assert.Equal(0, session.EventsDropped);
                    Assert.Equal(0, session.ApplyErrors);
                    Assert.Equal(0, overlapping);
                    foreach (var producer in target.Events.Where(e => e.Key != "block").GroupBy(e => e.Key)) {
                        Assert.Equal(Enumerable.Range(0, updates).Select(i => (double)i), producer.Select(e => e.Value));
                    }
                }
            }
        }

        [Theory]
        [InlineData("work")]
        [InlineData("$work")] // A registered widget whose id starts with '$' is not a control event.
        public async Task FullQueue_RejectsAndCountsLaterUpdatesUntilTheRendererCatchesUp(string widgetId) {
            TaskCompletionSource<bool> entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (ManualResetEventSlim release = new ManualResetEventSlim()) {
                FakeTarget target = new FakeTarget(widgetId);
                target.Applying = e => {
                    if (e.Key == "block") {
                        entered.TrySetResult(true);
                        if (!release.Wait(TimeSpan.FromSeconds(30))) { throw new TimeoutException("Blocked apply watchdog expired."); }
                    }
                };
                LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput());
                options.MaxQueuedEvents = 100;
                using (LiveSession session = new LiveSession(target, options)) {
                    session.Start();
                    session.Post(new LiveEvent(widgetId, "set", "block"));
                    try {
                        await Observed(entered.Task);
                        for (int i = 0; i < 150; i++) { session.Post(new LiveEvent(widgetId, "set", "flood", value: i)); }
                        Assert.Equal(1 + 100, session.EventsPosted);
                        Assert.Equal(50, session.EventsDropped);
                    } finally { release.Set(); }
                    session.Stop();
                    Assert.Equal(Enumerable.Range(0, 100).Select(i => (double)i), target.Events.Where(e => e.Key == "flood").Select(e => e.Value));
                    Assert.Equal(session.EventsPosted, session.EventsApplied);
                }
            }
        }

        [Fact]
        public async Task FullQueue_RejectsAndCountsCapturedConsoleLines() {
            TaskCompletionSource<bool> entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (ManualResetEventSlim release = new ManualResetEventSlim()) {
                FakeLogTarget log = new FakeLogTarget();
                log.Applying = e => {
                    if (e.Text == "block") {
                        entered.TrySetResult(true);
                        if (!release.Wait(TimeSpan.FromSeconds(30))) { throw new TimeoutException("Blocked apply watchdog expired."); }
                    }
                };
                LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
                options.CaptureConsole = true;
                options.MaxQueuedEvents = 100;
                using (LiveSession session = new LiveSession(log, options)) {
                    session.Start();
                    try {
                        Console.WriteLine("block");
                        await Observed(entered.Task);
                        for (int i = 0; i < 150; i++) { Console.WriteLine("flood-" + i); }
                        Assert.Equal(1 + 100, session.EventsPosted);
                        Assert.Equal(50, session.EventsDropped);
                    } finally { release.Set(); }
                    session.Stop();
                    Assert.Equal(Enumerable.Range(0, 100).Select(i => "flood-" + i), log.Events.Where(e => e.Text != "block").Select(e => e.Text));
                }
            }
        }

        // A captured line whose publishing fails (here: the session clock throws) must not keep its queue slot.
        [Fact]
        public void CapturedLine_ReleasesItsQueueSlotWhenPublishingFails() {
            int caller = Environment.CurrentManagedThreadId;
            bool failClock = false;
            FakeLogTarget log = new FakeLogTarget();
            LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
            options.CaptureConsole = true;
            options.MaxQueuedEvents = 1;
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            options.Clock = () => Volatile.Read(ref failClock) && Environment.CurrentManagedThreadId == caller ? throw new InvalidOperationException("clock") : watch.Elapsed;
            using (LiveSession session = new LiveSession(log, options)) {
                session.Start();
                Volatile.Write(ref failClock, true);
                Assert.Throws<InvalidOperationException>(() => Console.WriteLine("lost"));
                Volatile.Write(ref failClock, false);
                Console.WriteLine("kept");
                session.Stop();
                Assert.Equal(0, session.EventsDropped);
                Assert.Equal(new[] { "kept" }, log.Events.Select(e => e.Text));
            }
        }

        private static async Task Observed(Task task) {
            Assert.Same(task, await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(30))));
            await task;
        }

        [Fact]
        public void FullQueue_ReplayWaitsForRoomInsteadOfLosingEvents() {
            FakeTarget target = new FakeTarget();
            LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
            options.MaxQueuedEvents = 5;
            LiveSession.Replay(target, Enumerable.Range(1, 50).Select(i => new LiveEvent("work", "set", value: i)), options, speed: 0);
            Assert.Equal(Enumerable.Range(1, 50).Select(i => (double)i), target.Events.Select(e => e.Value));
        }

        [Fact]
        public async Task FullQueue_WaitingReplayCanBeCancelled() {
            using (CancellationTokenSource cancellation = new CancellationTokenSource()) {
                CancellationToken token = cancellation.Token;
                // The first event holds the renderer until the replay stops its session, so the queue never gets room.
                FakeTarget target = new FakeTarget { Applying = e => LiveSession.Current?.Cancellation.WaitHandle.WaitOne(TimeSpan.FromSeconds(30)) };
                LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput(false));
                options.MaxQueuedEvents = 1;
                System.Collections.Generic.IEnumerable<LiveEvent> Events() {
                    for (int i = 1; i <= 3; i++) {
                        if (i == 3) { cancellation.CancelAfter(50); }
                        yield return new LiveEvent("work", "set", value: i);
                    }
                }
                Task replay = Task.Run(() => LiveSession.Replay(target, Events(), options, speed: 0, ct: token));
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Observed(replay));
            }
        }
    }
}
