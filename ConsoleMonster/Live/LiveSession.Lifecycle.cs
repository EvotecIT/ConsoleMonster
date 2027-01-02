using System;
using System.IO;
using System.Text;
using System.Threading;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Layout;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;
using ConsoleMonster.Text;

namespace ConsoleMonster.Live {
    public sealed partial class LiveSession {
        private bool _onConsole;
        private IConsoleDriver? _driver;
        private ITerminalTarget? _target;
        private Sessions.RecordingTeeWriter? _recordingWriter;
        private int _recordedWidth;
        private int _recordedHeight;
        private volatile bool _taskbarUsed;
        private Styling.ITheme? _theme;

        /// <summary>Starts the dedicated background render thread. Repeated calls while running are harmless.</summary>
        public void Start() {
            bool cleanup = false;
            FileStream? recording = null;
            try {
                lock (_lifecycle) {
                    if (_state == 1) { return; }
                    if (_state != 0) { throw new InvalidOperationException("A live session cannot be restarted."); }
                    if (_options.RecordingPath != null && _options.RecordWriter != null) {
                        throw new ArgumentException("Specify RecordingPath or RecordWriter, not both.");
                    }
                    try {
                        // Capability detection can enable Windows VT mode. Save the caller's mode before resolving
                        // the profile or theme, so cancellation and normal shutdown restore the state from entry.
                        _guard = new TerminalGuard(RestoreTerminal, _options.HandleCancelKey);
                        ResolveLogTarget();
                        ITerminalTarget target = _options.Target ?? Terminal.Target;
                        _recordingTarget = target as RecordingTarget;
                        _delayClock = _recordingTarget?.SkipDelays == true && _options.Clock == null;
                        bool console = target is ConsoleTarget;
                        ITerminalWriter? targetWriter = console ? null : target.Writer;
                        _onConsole = _options.Output == null && targetWriter == null;
                        _theme = _options.Theme ?? target.Theme;
                        TerminalProfile profile = _options.Profile != null ? Terminal.ApplyProfilePolicy(_options.Profile) : Terminal.GetTargetProfile(target);
                        profile = AccessibilityPolicy.Resolve(profile, _options.ReducedMotion);
                        if (profile.IsAccessible) {
                            profile = profile.WithMode(profile.Mode == OutputMode.Plain ? OutputMode.Plain : OutputMode.Stream);
                        }
                        if (_options.Output?.Profile.Mode == OutputMode.Plain) {
                            profile = profile.WithMode(OutputMode.Plain);
                        } else if (_options.AppendOnly) {
                            profile = profile.WithMode(profile.ColorDepth == ColorDepth.None || profile.Mode == OutputMode.Plain ? OutputMode.Plain : OutputMode.Stream);
                        }
                        if (_options.Culture != null) {
                            profile = profile.WithCulture(_options.Culture);
                        }
                        _context = Terminal.CreateContext(profile, _theme);
                        _streamTimestamps = _options.StreamTimestamps ?? profile.IsContinuousIntegration;
                        _target = target;
                        _driver = target as IConsoleDriver;
                        ITerminalWriter? outputWriter = targetWriter;
                        if (_options.Recorder != null) {
                            if (_options.Output != null) { throw new ArgumentException("A recorder needs the session to create its own output; remove Output or record the output's writer."); }
                            if (!_options.Recorder.InProcess) { throw new ArgumentException("The session recorder must be started with InProcess = true."); }
                            _recordingWriter = new Sessions.RecordingTeeWriter(targetWriter ?? TerminalWriterFactory.Create(profile), targetWriter == null, _options.Recorder);
                            outputWriter = _recordingWriter;
                        }
                        _output = _options.Output ?? (_options.Mode == LiveMode.Inline ? Terminal.CreateInlineOutput(profile, outputWriter) : Terminal.CreateOutput(profile, outputWriter));
                        _clockStart = _options.Clock?.Invoke() ?? TimeSpan.Zero;
                        _watch.Start();
                        Volatile.Write(ref _state, 1);
                        _guardRegistration = _guard.Cancellation.Register(() => RequestCancellation(_options.StopOnCancellation));
                        _guard.Cancellation.ThrowIfCancellationRequested();
                        if (_options.CaptureConsole) {
                            lock (CurrentGate) {
                                if (_captureOwner != null) {
                                    throw new InvalidOperationException("Another live session is running and captures console output; stop it before starting a new one.");
                                }
                                _captureOwner = this;
                            }
                        }
                        if (_options.RecordWriter != null) { _recorder = new LiveRecorder(_options.RecordWriter); }
                        else if (_options.RecordingPath != null) { recording = OpenRecording(_options.RecordingPath); }
                        if (_options.CaptureConsole) {
                            lock (CurrentGate) { _capture = new ConsoleCapture(CaptureLine); }
                        }
                        // Everything that can fail without touching the screen has been validated above.
                        if (!profile.IsAccessible && !_options.AppendOnly) _output.BeginLive();
                        _began = true;
                        ApplyWidthProbe(profile);
                        if (profile.Kind == TerminalKind.Conhost && _onConsole && _output is VtOutput) {
                            _fontWatcher = new ConsoleFontWatcher();
                            _fontWatcher.CheckChanged(out _, out _);
                        }
                        if (_onConsole) {
                            Terminal.ClaimConsole(this);
                        }
                        if (_options.Discoverable) {
                            lock (CurrentGate) { Running.Add(this); }
                        }
                        // Only a session that got this far replaces earlier recordings.
                        if (recording != null) {
                            _recorder = ReplaceRecording(recording);
                        } else if (_options.RecordWriter == null && _options.AutoRecord > 0) {
                            _recorder = OpenAutoRecording();
                        }
                        _thread = new Thread(RenderLoop) { IsBackground = true, Name = "ConsoleMonster render" };
                        _thread.Start();
                    } catch {
                        cleanup = true;
                        if (_recorder == null) { recording?.Dispose(); }
                        CloseAdmission();
                        Volatile.Write(ref _state, 2);
                        throw;
                    }
                }
            } catch {
                // Cancellation registrations may synchronously wait for callbacks that acquire _lifecycle.
                if (cleanup) { FinishStop(); }
                throw;
            }
            // An owner may have taken the screen after this session resolved its profile and before it claimed the console.
            // A handover that fails stops the session, as any other start failure does.
            try {
                Terminal.GiveScreenToOwner(this);
            } catch {
                Stop();
                throw;
            }
        }

        // Measures emoji, ZWJ, flag and ambiguous widths once per process on the alternate screen (samples are erased and
        // the first frame clears the screen), keeps explicit CONSOLEMONSTER_*_WIDTH settings, and makes the result the
        // process-wide measurement profile. An ambiguous-wide terminal also gets ASCII glyphs, since box drawing and
        // block elements are ambiguous too.
        private void ApplyWidthProbe(TerminalProfile profile) {
            if (!profile.ProbeWidths || !_onConsole || !(_output is VtOutput vt)) {
                return;
            }
            bool measuredOk = vt.TryProbeWidths(TimeSpan.FromMilliseconds(500), out TerminalWidthProfile measured, out string decision);
            WidthDecision = decision;
            if (!measuredOk) {
                return;
            }
            TerminalWidthProfile configured = profile.WidthProfile;
            if (IsExplicitWidth("CONSOLEMONSTER_EMOJI_WIDTH")) {
                measured = measured.WithEmojiWidth(configured.EmojiWidth);
            }
            if (IsExplicitWidth("CONSOLEMONSTER_AMBIGUOUS_WIDTH")) {
                measured = measured.WithAmbiguousWidth(configured.AmbiguousWidth);
            }
            DisplayWidth.Profile = measured;
            if (measured.AmbiguousWidth == 2 && profile.Glyphs != GlyphTier.Ascii) {
                TerminalProfile downgraded = profile.WithGlyphs(GlyphTier.Ascii).WithWidthProfile(measured).WithDecision("glyphs downgraded: the probe measured ambiguous width 2");
                _context = Terminal.CreateContext(downgraded, _theme);
            }
        }

        // Shows whether the file can be written; what it holds stays until ReplaceRecording.
        private static FileStream OpenRecording(string path) {
            try {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
            } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException) {
                throw new IOException("Cannot write the recording to '" + path + "': " + ex.Message, ex);
            }
        }

        private static LiveRecorder ReplaceRecording(FileStream file) {
            if (file.CanSeek && file.Length > 0) { file.SetLength(0); }
            return new LiveRecorder(new StreamWriter(file, new UTF8Encoding(false)), false);
        }

        private static bool IsExplicitWidth(string name) {
            string? value = Environment.GetEnvironmentVariable(name);
            return value == "1" || value == "2";
        }

        /// <summary>
        /// Stops admission, cancels work and joins for up to StopTimeout (two seconds by default).
        /// Accepted events are drained on the stopping caller after joining, before restoration.
        /// If user code blocks the render thread, console capture is restored immediately and final cleanup is deferred
        /// until that callback returns. Dispose, Run and RunAsync wait for that final cleanup before their lifetime ends.
        /// A call from the render thread also defers final cleanup to its loop exit.
        /// </summary>
        public void Stop() {
            Thread? thread;
            lock (_lifecycle) {
                if (_state == 3) { return; }
                if (_state < 2) {
                    _callerStopping = Thread.CurrentThread != _thread;
                    CloseAdmission();
                    Volatile.Write(ref _state, 2);
                }
                thread = _thread;
                _wake.Set();
            }
            CancelWork();
            if (Thread.CurrentThread == thread) { return; }
            if (thread != null && !thread.Join(_options.StopTimeout)) {
                lock (_lifecycle) { _cleanupDeferred = true; }
                Error(new TimeoutException("The render callback has not returned; final cleanup is deferred."));
                RestoreCapture();
                bool finish;
                lock (_lifecycle) {
                    finish = _callerStopping && _renderExited;
                    _callerStopping = false;
                }
                if (finish) { FinishStop(); }
                return;
            }
            FinishStop();
        }

        /// <summary>Signals cooperative cancellation, stopping immediately only when StopOnCancellation is true. Call Stop after the producer has drained.</summary>
        public void Cancel() => RequestCancellation(_options.StopOnCancellation);

        private void RequestCancellation() => RequestCancellation(true);

        private void RequestCancellation(bool stop, bool interrupted = true) {
            lock (_lifecycle) {
                if (_state >= 2) { return; }
                if (interrupted) { _interrupted = true; }
                if (stop) {
                    CloseAdmission();
                    Volatile.Write(ref _state, 2);
                    _wake.Set();
                }
            }
            CancelWork();
        }

        private void CancelWork() {
            try { _cancellation.Cancel(); }
            catch (Exception ex) { Error(ex); }
        }

        private void CaptureLine(string line, string level) {
            // Capture owns its own admission during shutdown, until both partial buffers have been flushed, but its lines
            // are log updates and obey MaxQueuedEvents like any other.
            LiveEvent liveEvent = new LiveEvent("$log", "write", text: line, status: level);
            if (!TryReserve(liveEvent)) { Interlocked.Increment(ref _eventsDropped); return; }
            bool published = false;
            try {
                Publish(Stamp(liveEvent));
                published = true;
            } finally {
                // A clock that throws must hand back the slot reserved for the line, as TryPost does.
                if (!published) { Interlocked.Decrement(ref _queued); }
            }
        }

        private void RestoreCapture() {
            lock (CurrentGate) {
                _capture?.Dispose();
                _capture = null;
                if (ReferenceEquals(_captureOwner, this)) { _captureOwner = null; }
            }
        }

        private void RestoreTerminal() {
            RestoreCapture();
            if (_taskbarUsed) {
                // Ctrl+C, an exception or process exit: the tab and taskbar must not keep showing progress.
                TaskbarProgress.Clear();
            }
            // A normal stopper may finish restoring the screen while an emergency guard is waiting for
            // this lock. Observe that completion without making guard disposal wait on its own output lock.
            while (!Volatile.Read(ref _restored)) {
                if (!Monitor.TryEnter(_outputGate, 50)) { continue; }
                try {
                    if (_restored) { return; }
                    _output?.EndLive();
                    Volatile.Write(ref _restored, true);
                    return;
                } finally { Monitor.Exit(_outputGate); }
            }
        }

        private void FinishStop() {
            lock (_finishGate) {
                if (Volatile.Read(ref _state) == 3 || _finishing) { return; }
                _finishing = true;
                CancelWork();
                // A producer admitted just before Stop must finish publishing before the final drain.
                SpinWait producers = new SpinWait();
                while ((Volatile.Read(ref _admission) & int.MaxValue) > _ownAdmissions.Value) { producers.SpinOnce(); }
                Attempt(RestoreCapture, fatal: true);
                // A failed event must not abandon later accepted events or their flush waiters during shutdown.
                while (TryDequeueOutput(out LiveEvent pending)) { Attempt(() => ApplyOne(pending), fatal: true); }
                _applying = false;
                Attempt(() => RecordSlotSnapshots(true), fatal: RecordingRequired);
                // A start that failed before BeginLive never owned the screen: no final frame, no summary.
                bool drawn = _began && _output != null && _context != null;
                if (drawn && _interrupted) { Attempt(MarkStopped); }
                if (drawn) { Attempt(() => RenderFinal(finalState: true), fatal: true); }
                Attempt(RestoreTerminal, fatal: true);
                if (_taskbarUsed) {
                    Attempt(TaskbarProgress.Clear);
                }
                if (_options.NotifyOnFinish && _onConsole) {
                    Attempt(TaskbarProgress.Bell);
                }
                _guardRegistration.Dispose();
                Attempt(() => _recorder?.Dispose(), fatal: RecordingRequired);
                Attempt(PruneAfterAutoRecording);
                CellBuffer? summaryFrame = null;
                if (drawn && _output != null && _context != null) {
                    IWidget? summary = _options.Summary ?? (_options.PrintFinalState ? _root : null);
                    // User rendering can resolve a profile, write a late block or request Snapshot. Keep it outside the
                    // physical output lock; ownership and the closing queue remain in place until the final flush ends.
                    if (summary != null) {
                        Attempt(() => {
                            RenderContext context = _context.WithClock(FramesRendered, Elapsed).AsFinalFrame();
                            // As in the live frames, one failing widget does not take the rest of the final state with it.
                            WidgetFailures failures = new WidgetFailures();
                            context.Failures = failures;
                            summaryFrame = FrameComposer.RenderBlock(summary, context.Profile.Width, context);
                            CountFailure(failures);
                            // The printed result is incomplete, and nothing draws it again: that is failed output, not a skipped frame.
                            if (failures.Last != null) { Fail(failures.Last); }
                        }, fatal: true);
                    }
                }
                lock (_outputGate) {
                    if (drawn && _output != null && _context != null) {
                        Attempt(() => {
                            FlushLate();
                            if (summaryFrame != null) { _output.WriteBlock(summaryFrame); }
                            // A summary widget or an output callback can itself emit a one-shot write during cleanup.
                            FlushLate();
                        }, fatal: true);
                    }
                    if (_options.Output == null) { Attempt(() => _output?.Dispose(), fatal: true); }
                    Attempt(() => _recordingWriter?.Dispose(), fatal: true);
                    // Final scrollback still needs VT processing. Restore the original native mode after its last write.
                    Attempt(() => _guard?.Dispose(), fatal: true);
                    _outputFinished = true;
                    // A new normal writer may start only after accepted blocks, scrollback and restoration are done.
                    Terminal.ReleaseConsole(this);
                }
                Attempt(() => _stoppedElapsed = Scale(ReadElapsed()));
                _watch.Stop();
                lock (CurrentGate) { Running.Remove(this); }
                lock (_lifecycle) {
                    Volatile.Write(ref _state, 3);
                    _wake.Dispose();
                    _outputStopped.TrySetResult(true);
                }
            }
        }

        // A run stopped part-way must not leave a frame that looks like work in progress: the dashboard header says stopped.
        private void MarkStopped() {
            if (_context == null || !(FindDashboard(_root) is Widgets.Dashboard dashboard)) { return; }
            dashboard.Status = Styling.StatusKind.Warn;
            dashboard.Detail = Markup.Escape(_context.Labels.Stopped);
        }

        private static Widgets.Dashboard? FindDashboard(IWidget widget) {
            if (widget is Widgets.Dashboard dashboard) { return dashboard; }
            if (widget is IContainer container) {
                foreach (IWidget child in container.Children) {
                    if (FindDashboard(child) is Widgets.Dashboard found) { return found; }
                }
            }
            return null;
        }

        private void Attempt(Action action, bool fatal = false) {
            try { action(); }
            catch (Exception ex) {
                if (fatal) { Fail(ex); }
                else { Error(ex); }
            }
        }
    }
}
