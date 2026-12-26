using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using ConsoleMonster.Layout;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;
using ConsoleMonster.Text;

using ConsoleMonster.Canvas;

using ConsoleMonster.Capabilities;

using ConsoleMonster.Styling;

namespace ConsoleMonster.Live {
    public sealed partial class LiveSession {
        private void RenderLoop() {
            // Stream lines and summaries built without a context use the session's language.
            using (Localization.WidgetLabels.Scope(_context!.Labels)) {
                RenderLoopCore();
            }
        }

        private void RenderLoopCore() {
            try {
                FrameSchedule frames = new FrameSchedule(_options.FramesPerSecond);
                double period = frames.Period;
                // The very first sample can invoke a caller-supplied clock on this thread.
                TimeSpan heartbeat = Elapsed;
                Stopwatch schedule = Stopwatch.StartNew();
                while (IsRunning) {
                    // Apply everything queued, bounded by time rather than count: a flood must neither starve rendering
                    // nor cap throughput (a fixed per-tick count capped a 15 fps loop near 60k events/s).
                    Drain(int.MaxValue, Math.Max(20, period * 0.6));
                    RecordSlotSnapshots(false);
                    // Capture checkpoints own their render schedule. Background frames would make width history
                    // and animations depend on the producer's speed instead of the selected updates.
                    if (SupportsLiveFrames && _recordingTarget?.SkipDelays != true) {
                        if (Volatile.Read(ref _paused) == 0) {
                            if (_hotReload.Take()) { RedrawAfterHotReload(); }
                            RenderFinal();
                        }
                    } else if (_recordingTarget?.SkipDelays != true && _options.StreamHeartbeat > TimeSpan.Zero && Elapsed - heartbeat >= _options.StreamHeartbeat) {
                        Heartbeat();
                        heartbeat = Elapsed;
                    }
                    if (_wake.WaitOne(frames.Next(schedule.Elapsed.TotalMilliseconds))) {
                        break;
                    }
                }
            } catch (Exception ex) {
                Fail(ex);
            } finally {
                bool finish;
                lock (_lifecycle) {
                    _renderExited = true;
                    finish = !_callerStopping;
                }
                if (finish) { FinishStop(); }
            }
        }

        // Counts the event as output that is still to come, until it turns out to be something else or is applied.
        private bool TryDequeueOutput(out LiveEvent liveEvent) {
            _applying = true;
            return TryDequeue(out liveEvent);
        }

        private void Drain(int maximum, double budgetMilliseconds = double.MaxValue) {
            Stopwatch budget = Stopwatch.StartNew();
            try {
                for (int i = 0; i < maximum && TryDequeueOutput(out LiveEvent liveEvent); i++) {
                    ApplyOne(liveEvent);
                    if ((i & 255) == 255 && budget.Elapsed.TotalMilliseconds > budgetMilliseconds) {
                        break;
                    }
                }
            } finally { _applying = false; }
        }

        private void ApplyOne(LiveEvent liveEvent) {
            if (liveEvent.WidgetId == "$frame" && liveEvent.Operation == "resume" && liveEvent.Payload is LivePause pause) {
                pause.Dispose();
                Interlocked.Increment(ref _eventsApplied);
                return;
            }
            if (liveEvent.WidgetId == "$checkpoint" && liveEvent.Payload is System.Threading.Tasks.TaskCompletionSource<bool> checkpoint) {
                ApplyCheckpoint(checkpoint);
                return;
            }
            if (liveEvent.WidgetId == "$flush" && liveEvent.Payload is System.Threading.Tasks.TaskCompletionSource<bool> flush) {
                try {
                    // While another component owns the screen nothing is written; the lines go out when it is released.
                    lock (_outputGate) { if (!_screenYielded && !KeepsLinesForScrollback) { if (Volatile.Read(ref _admission) >= 0) { FlushLate(); } else { FlushUnrouted(); } } }
                    Interlocked.Increment(ref _eventsApplied);
                    flush.TrySetResult(Failure == null);
                } catch (Exception ex) {
                    // This barrier is no longer in the queue. Publish the cause before releasing its waiter.
                    Fail(ex);
                    flush.TrySetResult(false);
                    throw;
                }
                return;
            }
            if (liveEvent.Payload is AcceptedWrite accepted) {
                RouteAccepted(accepted);
                Interlocked.Increment(ref _eventsApplied);
                return;
            }
            if (liveEvent.WidgetId == MarkerTarget) {
                Interlocked.Increment(ref _eventsApplied);
                Record(liveEvent);
                return;
            }
            if (!TryGetTarget(liveEvent.WidgetId, out ILiveTarget? target)) {
                if (liveEvent.WidgetId == "$log" && liveEvent.Text != null) {
                    RouteUnclaimedLog(liveEvent);
                    Interlocked.Increment(ref _eventsApplied);
                    Record(liveEvent);
                    return;
                }
                Interlocked.Increment(ref _eventsDropped);
                _unknownTargets.AddOrUpdate(liveEvent.WidgetId ?? string.Empty, 1, (name, count) => count + 1);
                return;
            }
            if (liveEvent.Operation != "write") { _applying = false; }
            IWidget? previousContent = target is Widgets.RegionWidget previousSlot ? previousSlot.Content : null;
            try {
                target!.Apply(liveEvent);
            } catch (Exception ex) {
                Interlocked.Increment(ref _applyErrors);
                Error(ex);
                return;
            }
            Interlocked.Increment(ref _eventsApplied);
            bool widgetWrite = target is Widgets.LogRegion && liveEvent.Operation == "write" && liveEvent.Payload is IWidget;
            if (widgetWrite) {
                // Render on the dispatcher so queued block writes use the current width and theme in every output mode.
                int width = _context!.Profile.Width;
                if (SupportsLiveFrames) {
                    if (TryReadWindow(out _, out _, out int currentWidth, out _) && currentWidth > 0) { width = currentWidth; }
                }
                CellBuffer block = FrameComposer.RenderBlock((IWidget)liveEvent.Payload!, width, _context);
                if (!SupportsLiveFrames && liveEvent.Payload is Widgets.RunCompletion completion && _output is LineOutput lines
                    && ContinuousIntegration.Provider != ContinuousIntegrationProvider.None) {
                    lock (_outputGate) {
                        using (ContinuousIntegration.Group(completion.GroupTitle, lines.WriteCommand)) { RouteConsoleWrite(new ConsoleWriteBlock(new[] { block })); }
                    }
                } else { RouteConsoleWrite(new ConsoleWriteBlock(new[] { block })); }
            } else if (target is Widgets.LogRegion scrollback && scrollback.Scrollback && liveEvent.Operation == "write" && SupportsLiveFrames) {
                StyledText text = scrollback.ScrollbackText(liveEvent, _context!);
                _unroutedLines.Enqueue(new ConsoleWriteBlock(text.Lines, true));
            }
            if (target is Widgets.RegionWidget slot && (liveEvent.Operation == "set" || liveEvent.Operation == "clear")) {
                if (previousContent != null) { Detach(previousContent); }
                foreach (IWidget child in slot.Children) { Adopt(child); }
                ResolveLogTarget();
            }
            if (_recorder != null) {
                RecordApplied(target!, liveEvent);
            }
            if (_output != null && !SupportsLiveFrames && !widgetWrite) {
                string? description = null;
                Attempt(() => {
                    // Events left at stop are applied on the stopping thread, so the language is scoped here too.
                    using (Localization.WidgetLabels.Scope(_context?.Labels ?? Localization.WidgetLabels.Current)) {
                        description = target!.Describe(liveEvent);
                    }
                });
                if (description != null) {
                    Attempt(() => {
                        lock (_outputGate) {
                            foreach (StyledLine line in StyledText.FromPlain(description).Lines) {
                                _output.WriteLine(StyledLine.From(Stamp(line.PlainText)));
                            }
                        }
                    }, fatal: true);
                }
            }
        }

        private TimeSpan? _lastMotionFrame;

        // Widgets and their live values stay; the next frame runs the edited code and is written completely.
        private void RedrawAfterHotReload() {
            Attempt(() => HotReload.RefreshTables(_root));
            Invalidate();
        }

        private void RenderFinal(bool finalState = false) {
            if (_output == null || !SupportsLiveFrames || _context == null) {
                return;
            }
            int width = _context.Profile.Width;
            int height = _context.Profile.Height;
            int left = 0;
            int top = 0;
            if (TryReadWindow(out int windowLeft, out int windowTop, out int currentWidth, out int currentHeight) && currentWidth > 0 && currentHeight > 0) {
                width = currentWidth;
                height = currentHeight;
                left = windowLeft;
                top = windowTop;
            }
            CheckFont();
            lock (_outputGate) {
                if (_restored || Volatile.Read(ref _paused) != 0) {
                    return;
                }
                TimeSpan now = _watch.Elapsed;
                if (_context.ReducedMotion && !finalState && _lastMotionFrame.HasValue && now - _lastMotionFrame.Value < TimeSpan.FromSeconds(1)) return;
                bool inline = DrawsInline;
                bool resized = _frame != null && (_frame.Width != (inline ? InlineWidth(width) : width) || (!inline && _frame.Height != height));
                bool moved = !inline && (left != _windowLeft || top != _windowTop);
                if (resized) {
                    // Coalesce drag-resizes: at most one full redraw per 100 ms settle period while the size keeps changing; the
                    // frame after the last change always redraws, so the final size is never missed.
                    if (!_resizeCoalescer.TryRedraw(RealElapsed)) {
                        return;
                    }
                    Interlocked.Increment(ref _resizes);
                    OnResized();
                }
                if (_recordingWriter != null && (width != _recordedWidth || height != _recordedHeight)) {
                    _recordedWidth = width;
                    _recordedHeight = height;
                    _recordingWriter.Resize(width, height);
                }
                if (resized || moved || Interlocked.Exchange(ref _invalidate, 0) != 0) {
                    // Terminals reflow or scroll the old frame on resize; clear and redraw everything.
                    _output.Invalidate();
                }
                _windowLeft = left;
                _windowTop = top;
                RenderContext context = _context.WithClock(FramesRendered, Elapsed);
                if (finalState) { context = context.AsFinalFrame(); }
                // One frame counts once, however many of its widgets failed.
                WidgetFailures failures = new WidgetFailures();
                context.Failures = failures;
                if (inline) {
                    // Inline: output captured during the run goes above the area, and the area is as tall as its content.
                    FlushUnrouted();
                    context = context.InWindow(width, height);
                    width = InlineWidth(width);
                    int limit = InlineLimit(height, _options.InlineHeightFraction);
                    height = Math.Min(limit, InlineHeight(width, limit, context));
                }
                try {
                    _frame = FrameComposer.Compose(RootForFrame(height), width, height, context, _frame);
                } catch (Exception ex) {
                    // A widget that cannot cope with this size must not end the session: show a one-line note instead.
                    failures.Report(ex);
                    _frame = RenderErrorFrame(width, height, context, ex);
                }
                CountFailure(failures);
                _output.RenderFrame(_frame);
                _lastMotionFrame = _watch.Elapsed;
                Interlocked.Increment(ref _framesRendered);
                UpdateTaskbar();
            }
        }

        private void CountFailure(WidgetFailures failures) {
            if (failures.Last != null) {
                Interlocked.Increment(ref _renderErrors);
                Error(failures.Last);
            }
        }

        /// <summary>
        /// The window the session draws into: the test source, the target's driver (the console or a headless terminal), or
        /// the process console for other targets.
        /// </summary>
        internal bool TryReadWindow(out int left, out int top, out int width, out int height) {
            if (_options.WindowSource != null) {
                int[]? window = _options.WindowSource();
                if (window != null && window.Length == 4) {
                    left = window[0]; top = window[1]; width = window[2]; height = window[3];
                    return true;
                }
                left = top = width = height = 0;
                return false;
            }
            return _driver != null ? _driver.TryGetWindow(out left, out top, out width, out height) : TerminalSize.TryGetWindow(out left, out top, out width, out height);
        }

        // The terminal's progress indicator follows the widgets that report progress (see ITaskbarProgressSource).
        private void UpdateTaskbar() {
            if (_context?.ReducedMotion == true || !_options.TaskbarProgress || !_onConsole || _context == null || !TaskbarProgress.IsSupported(_context.Profile)) {
                return;
            }
            List<KeyValuePair<TaskbarState, double>> sources = new List<KeyValuePair<TaskbarState, double>>();
            CollectTaskbar(_root, sources, 0);
            TaskbarState state = TaskbarProgress.Combine(sources, out int percent);
            if (state != TaskbarState.Clear || _taskbarUsed) {
                _taskbarUsed = true;
                Attempt(() => TaskbarProgress.Set(state, percent));
            }
        }

        private static void CollectTaskbar(IWidget widget, List<KeyValuePair<TaskbarState, double>> sources, int depth) {
            if (widget is ITaskbarProgressSource source && source.TryGetTaskbarProgress(out TaskbarState state, out double fraction)) {
                sources.Add(new KeyValuePair<TaskbarState, double>(state, fraction));
            }
            if (widget is IContainer container && depth < 32) {
                foreach (IWidget child in container.Children) {
                    CollectTaskbar(child, sources, depth + 1);
                }
            }
        }

        private bool DrawsInline => _output is InlineOutput || _output is Interactive.AppCaptureOutput capture && capture.Inline;

        // One column narrower than the window: the last column would make the terminal wrap the row.
        internal static int InlineWidth(int window) => Math.Max(1, window - 1);

        internal static int InlineLimit(int window, double fraction) => Math.Max(1, Math.Min(window - 1, (int)(window * fraction)));

        /// <summary>
        /// The window row the inline area starts on, or null when it is unknown. Only a terminal that tells where its cursor
        /// is without a query can say (Windows, a headless terminal); elsewhere pointer reports cannot be placed.
        /// </summary>
        internal int? InlineOrigin() {
            lock (_outputGate) {
                if (!(_output is InlineOutput area) || area.Height == 0) { return null; }
                // Between frames the cursor rests on the area's last row.
                if (_driver is Headless.HeadlessTerminal headless) { return headless.CursorRow - (area.Height - 1); }
                if (!_onConsole || !ConsoleCursor.TryGetPosition(out _, out int row) || !TerminalSize.TryGetWindow(out _, out int top, out _, out _)) { return null; }
                return row - top - (area.Height - 1);
            }
        }

        private int InlineHeight(int width, int limit, RenderContext context) {
            try {
                return Math.Max(1, _root.Measure(new Layout.Constraints(width, limit), context).Height);
            } catch (Exception ex) {
                Error(ex);
                return 1;
            }
        }

        private static CellBuffer RenderErrorFrame(int width, int height, RenderContext context, Exception ex) {
            CellBuffer buffer = new CellBuffer(Math.Max(1, width), Math.Max(1, height));
            WidgetGuard.WriteNote(new Region(buffer), context, ex);
            return buffer;
        }

        // After a size change in Windows Terminal the font may have changed with it (zoom), so widths are measured again.
        private void OnResized() {
            if (_onConsole && _context != null && _context.Profile.Kind == TerminalKind.WindowsTerminal && _output is VtOutput vt) {
                ReprobeWidths(vt);
            }
        }

        // conhost exposes the console font; when the user picks another face or size, glyph tier and widths are re-derived.
        private void CheckFont() {
            if (_fontWatcher == null || _context == null || !(_output is VtOutput vt)) {
                return;
            }
            if (!_fontWatcher.CheckChanged(out string? face, out int _)) {
                return;
            }
            TerminalProfile refreshed = new CapabilityDetector().RefreshFont(_context.Profile, face);
            _context = Terminal.CreateContext(refreshed, _context.Theme);
            ReprobeWidths(vt);
            Interlocked.Exchange(ref _invalidate, 1);
        }

        private void ReprobeWidths(VtOutput vt) {
            if (!_context!.Profile.ProbeWidths) {
                return;
            }
            TerminalWidthProbe.Invalidate();
            lock (_outputGate) {
                if (vt.TryProbeWidths(TimeSpan.FromMilliseconds(300), out TerminalWidthProfile measured, out string decision)) {
                    DisplayWidth.Profile = measured;
                }
                WidthDecision = decision;
            }
        }

        private void Heartbeat() {
            List<string> lines = new List<string>();
            foreach (ILiveTarget target in _targets.Values) {
                if (target is ILiveSummary summary) {
                    Attempt(() => {
                        string? line;
                        using (Localization.WidgetLabels.Scope(_context?.Labels ?? Localization.WidgetLabels.Current)) {
                            line = summary.GetSummaryLine();
                        }
                        if (line != null) { lines.Add(line); }
                    });
                }
            }
            if (lines.Count > 0) {
                lock (_outputGate) {
                    _output!.WriteLine(StyledLine.From(Stamp(string.Join(" | ", lines))));
                }
            }
        }

        private string Stamp(string line) {
            if (!_streamTimestamps) {
                return line;
            }
            return "[" + FormatClock(Elapsed) + "] " + line;
        }

        /// <summary>Formats a session clock value as <c>mm:ss</c>, or <c>h:mm:ss</c> from one hour.</summary>
        internal static string FormatClock(TimeSpan elapsed) {
            if (elapsed < TimeSpan.Zero) {
                elapsed = TimeSpan.Zero;
            }
            int hours = (int)elapsed.TotalHours;
            string minutesSeconds = elapsed.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":" + elapsed.Seconds.ToString("00", CultureInfo.InvariantCulture);
            return hours > 0 ? hours.ToString(CultureInfo.InvariantCulture) + ":" + minutesSeconds : minutesSeconds;
        }
    }
}
