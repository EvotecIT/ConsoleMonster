using System;
using System.Diagnostics;
using System.Threading;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Headless;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Live {
    /// <summary>Resize handling in live sessions: coalesced full redraws, viewport moves, and render errors that do not end the session.</summary>
    [Collection("Live sessions")]
    public sealed class ResizeTests {
        [Fact]
        public void ResizeCoalescer_RapidDrag_RedrawsAtMostEveryHundredMillisecondsAndEndsAtTheFinalSize() {
            // A drag that changes the size on every 60 fps frame for 600 ms, then holds 120 columns. Same decision as
            // RenderFinal: a frame that sees a new size redraws only when the coalescer allows it.
            ResizeCoalescer coalescer = new ResizeCoalescer(TimeSpan.FromMilliseconds(100));
            int frameWidth = 80;
            int redraws = 0;
            for (int frame = 0; frame * 1000.0 / 60 < 1100; frame++) {
                TimeSpan now = TimeSpan.FromMilliseconds(frame * 1000.0 / 60);
                int width = now.TotalMilliseconds < 600 ? 60 + (frame % 40) : 120;
                if (width != frameWidth && coalescer.TryRedraw(now)) {
                    frameWidth = width;
                    redraws++;
                }
            }
            // About 36 size changes; coalescing allows one redraw per 100 ms plus the settled final size.
            Assert.InRange(redraws, 6, 8);
            Assert.Equal(120, frameWidth);
        }

        [Fact]
        public void Resize_RapidDrag_LiveSessionEndsAtTheFinalSize() {
            FakeOutput output = new FakeOutput();
            LiveSessionOptions options = LiveSessionTests.Options(output);
            Stopwatch clock = Stopwatch.StartNew();
            int calls = 0;
            options.WindowSource = () => {
                calls++;
                int width = clock.ElapsedMilliseconds < 300 ? 60 + (calls % 40) : 120;
                return new[] { 0, 0, width, 30 };
            };
            using (LiveSession session = new LiveSession(new FakeTarget(), options)) {
                session.Start();
                // Wall-clock independent: wait for the outcome, not for a frame count.
                Assert.True(SpinWait.SpinUntil(() => clock.ElapsedMilliseconds > 300 && output.LastFrameWidth == 120, TimeSpan.FromSeconds(10)));
                Assert.True(session.Resizes >= 1);
            }
        }
        [Fact]
        public void Resize_ViewportScrolled_FullRedraw() {
            FakeOutput output = new FakeOutput();
            LiveSessionOptions options = LiveSessionTests.Options(output);
            int top = 0;
            options.WindowSource = () => new[] { 0, Volatile.Read(ref top), 80, 24 };
            using (LiveSession session = new LiveSession(new FakeTarget(), options)) {
                session.Start();
                Assert.True(SpinWait.SpinUntil(() => output.Frames >= 2, TimeSpan.FromSeconds(10)));
                int before = Volatile.Read(ref output.Invalidations);
                Volatile.Write(ref top, 40);
                Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref output.Invalidations) > before, TimeSpan.FromSeconds(10)));
            }
        }

        [Fact]
        public void RenderError_OneWidgetThrows_TheRestOfTheDashboardStays() {
            using HeadlessTerminal terminal = new HeadlessTerminal(60, 16);
            FakeTarget broken = new FakeTarget("broken");
            broken.Rendering = context => throw new InvalidOperationException("no data");
            Dashboard dashboard = new Dashboard("Nightly", new Rows(new Panel(broken, "Disks"), new Panel(TextBlock.Plain("all good"), "Services")));
            using (LiveSession session = new LiveSession(dashboard, new LiveSessionOptions { Target = terminal, CaptureConsole = false, TaskbarProgress = false, PrintFinalState = false })) {
                session.Start();
                terminal.WaitForText("InvalidOperationException", TimeSpan.FromSeconds(10));
                string screen = terminal.Snapshot().ToPlainText();
                Assert.Contains("Nightly", screen);
                Assert.Contains("Disks", screen);
                Assert.Contains("all good", screen);
                Assert.Equal("no data", session.LastError?.Message);
                Assert.True(session.RenderErrors > 0);
                Assert.True(session.IsRunning);
            }
        }

        private sealed class Unmeasurable : IWidget {
            public Size Measure(Constraints constraints, RenderContext context) => throw new InvalidOperationException("no size");
            public void Render(Region region, RenderContext context) { }
        }

        [Fact]
        public void RenderError_WidgetFailsToMeasure_ShowsItsNoteBesideTheOthers() {
            RenderContext context = new RenderContext(TerminalProfile.Fixed(80, 4, ColorDepth.None, GlyphTier.Full), Theme.Dark) { Failures = new WidgetFailures() };
            Columns columns = new Columns().Add(new Unmeasurable(), LayoutSize.Auto).Add(TextBlock.Plain("all good"), LayoutSize.Auto);
            string screen = FrameComposer.RenderBlock(columns, 80, context).ToPlainText();
            Assert.Contains("InvalidOperationException", screen);
            Assert.Contains("all good", screen);
        }

        [Fact]
        public void RenderError_SeveralWidgetsThrow_TheLatestIsReportedAndTheSummaryCountsOnce() {
            FakeTarget first = new FakeTarget("first");
            FakeTarget second = new FakeTarget("second");
            first.Rendering = context => throw new InvalidOperationException("first");
            second.Rendering = context => throw new InvalidOperationException("second");
            LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput());
            options.Summary = new Rows(first, second);
            LiveSession session = new LiveSession(new FakeTarget(), options);
            session.Start();
            session.Stop();
            session.Dispose();
            Assert.Equal("second", session.LastError?.Message);
            Assert.Equal(1, session.RenderErrors);
            Assert.True(session.GetCounters().HasProblems);
            // The printed result is incomplete, so the run reports failed output as well.
            Assert.Equal("second", session.Failure?.Message);
        }

        [Fact]
        public void RenderError_WidgetFitsAtAnotherSize_IsDrawn() {
            PickyWidget widget = new PickyWidget();
            RenderContext context = new RenderContext(TerminalProfile.Fixed(60, 4, ColorDepth.None, GlyphTier.Full), Theme.Dark) { Failures = new WidgetFailures() };
            widget.MeasureChild(new Constraints(5, 1), context);
            Assert.Equal(30, widget.MeasureChild(new Constraints(60, 1), context).Width);
            CellBuffer frame = new CellBuffer(60, 1);
            widget.RenderChild(new Region(frame), context);
            Assert.Equal("fits", frame.ToPlainText().Trim());
        }

        private sealed class PickyWidget : IWidget {
            public Size Measure(Constraints constraints, RenderContext context) => constraints.MaxWidth < 30 ? throw new InvalidOperationException("narrow") : new Size(30, 1);
            public void Render(Region region, RenderContext context) => region.Write(0, 0, "fits", Style.Plain);
        }

        [Fact]
        public void RenderError_OverlayThrows_TheLayersBelowStay() {
            Stack stack = new Stack(TextBlock.Plain("status: ok\nservices: 12\n界 disks"), new FailingOverlay());
            RenderContext context = new RenderContext(TerminalProfile.Fixed(60, 4, ColorDepth.None, GlyphTier.Full), Theme.Dark) { Failures = new WidgetFailures() };
            CellBuffer frame = new CellBuffer(60, 3);
            stack.Render(new Region(frame), context);
            string screen = frame.ToPlainText();
            Assert.StartsWith("render error", screen);
            Assert.Contains("services: 12", screen);
            Assert.Contains("界 disks", screen);
            Assert.DoesNotContain("overlay text", screen);
        }

        [Fact]
        public void RenderError_OverlayThrows_WideGlyphsAcrossItsEdgesStay() {
            CellBuffer frame = new CellBuffer(20, 3);
            for (int y = 0; y < 3; y++) { frame.Write(0, y, "ab界cdefghij界kl", Style.Plain); }
            string before = frame.GetRowText(2);
            RenderContext context = new RenderContext(TerminalProfile.Fixed(20, 3, ColorDepth.None, GlyphTier.Full), Theme.Dark) { Failures = new WidgetFailures() };
            // From the second half of the first wide glyph to the first half of the second one.
            new Stack(TextBlock.Plain(string.Empty), new FailingOverlay()).Render(new Region(frame, new Rect(3, 0, 10, 3)), context);
            Assert.Equal(before, frame.GetRowText(1));
            Assert.Equal(before, frame.GetRowText(2));
        }

        // Draws over everything, then throws.
        private sealed class FailingOverlay : IWidget {
            public Size Measure(Constraints constraints, RenderContext context) => new Size(12, 2);
            public void Render(Region region, RenderContext context) {
                region.Write(0, 1, "overlay text", Style.Plain);
                throw new InvalidOperationException("overlay");
            }
        }

        [Fact]
        public void Stop_ClockThrows_StillEndsTheSession() {
            bool broken = false;
            LiveSessionOptions options = LiveSessionTests.Options(new FakeOutput());
            options.Summary = TextBlock.Plain("done");
            options.Clock = () => Volatile.Read(ref broken) ? throw new InvalidOperationException("clock") : TimeSpan.Zero;
            LiveSession session = new LiveSession(new FakeTarget(), options);
            session.Start();
            Volatile.Write(ref broken, true);
            Exception? thrown = null;
            Thread stop = new Thread(() => { try { session.Stop(); session.Dispose(); } catch (Exception ex) { thrown = ex; } }) { IsBackground = true };
            stop.Start();
            Assert.True(stop.Join(TimeSpan.FromSeconds(20)));
            Assert.Null(thrown);
            Assert.False(session.IsRunning);
            Assert.Equal("clock", session.LastError?.Message);
        }

        [Fact]
        public void RenderError_WidgetThrows_SessionKeepsRunning() {
            FakeOutput output = new FakeOutput();
            FakeTarget target = new FakeTarget();
            target.Rendering = context => throw new InvalidOperationException("too small");
            using (LiveSession session = new LiveSession(target, LiveSessionTests.Options(output))) {
                session.Start();
                Assert.True(SpinWait.SpinUntil(() => session.RenderErrors > 0 && output.Frames > 1, TimeSpan.FromSeconds(10)));
                Assert.True(session.IsRunning);
            }
        }
    }
}
