using System;
using System.Threading;
using ConsoleMonster.Canvas;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;

namespace ConsoleMonster.Live {
    public sealed partial class LiveSession {
        private int _paused;

        /// <summary>Whether drawing is paused for a prompt.</summary>
        public bool IsPaused => Volatile.Read(ref _paused) > 0;

        /// <summary>
        /// Pauses drawing so a prompt can take the screen (for example "Continue on errors?" during a run). Updates keep being
        /// applied while paused, so the dashboard is current when it comes back. Dispose the pause to resume; the next frame
        /// redraws everything.
        /// </summary>
        /// <returns>The pause, with the last frame as the backdrop for an overlay.</returns>
        public LivePause Pause() {
            CellBuffer? backdrop = null;
            lock (_outputGate) {
                Interlocked.Increment(ref _paused);
                if (_frame != null) {
                    backdrop = new CellBuffer(_frame.Width, _frame.Height);
                    backdrop.CopyFrom(_frame);
                }
            }
            return new LivePause(this, backdrop);
        }

        // Input controls change on the app thread; bindings arrive through the dispatcher. Keep drawing paused
        // until the queue reaches the end of that input update, so both become visible in the same frame.
        internal IDisposable UpdateFrame() {
            lock (_outputGate) { Interlocked.Increment(ref _paused); }
            return new FrameUpdate(this, new LivePause(this, null, redraw: false));
        }

        private sealed class FrameUpdate : IDisposable {
            private readonly LiveSession _session;
            private LivePause? _pause;
            internal FrameUpdate(LiveSession session, LivePause pause) { _session = session; _pause = pause; }
            public void Dispose() {
                LivePause? pause = Interlocked.Exchange(ref _pause, null);
                if (pause == null) return;
                if (!_session.TryPost(new LiveEvent("$frame", "resume") { Payload = pause })) pause.Dispose();
            }
        }

        /// <summary>
        /// A copy of the last dashboard frame drawn or captured as a skipped-delay recording checkpoint (for exports
        /// and screenshots), or null before the first frame and for line-based outputs without checkpoints.
        /// Safe to call from any thread.
        /// </summary>
        /// <returns>The frame copy, or null.</returns>
        public CellBuffer? Snapshot() {
            lock (_outputGate) {
                if (_frame == null) {
                    return null;
                }
                CellBuffer copy = new CellBuffer(_frame.Width, _frame.Height);
                copy.CopyFrom(_frame);
                return copy;
            }
        }

        /// <summary>
        /// Takes a one-shot write meant for the console while the session draws on it (see <see cref="Terminal.ClaimConsole"/>):
        /// one prepared block, written above an inline area on the next frame or after the full screen ends.
        /// </summary>
        internal bool TryWriteAbove(ConsoleWriteBlock item) {
            // While another component owns the screen the write goes straight to the console as append-only output.
            return IsRunning && !_screenYielded && TryPost(new LiveEvent("$console", "write-block") { Payload = item });
        }

        internal bool CanOverlay => IsRunning && _output != null && SupportsLiveFrames && !_restored;

        // Append-only recording outputs still have a checkpoint backdrop for an in-memory prompt overlay.
        internal bool CanCaptureOverlay(RecordingTarget target) => IsRunning && !_restored &&
            target.SkipDelays && ReferenceEquals(_recordingTarget, target);

        internal void PresentOverlay(CellBuffer frame) {
            lock (_outputGate) {
                if (_restored || _output == null) {
                    return;
                }
                // Nothing clears the flag for a paused session: a prompt over it asks for a complete frame the same way.
                if (Interlocked.Exchange(ref _invalidate, 0) != 0) { _output.Invalidate(); }
                _output.RenderFrame(frame);
            }
        }

        internal void Resume(bool redraw) {
            // A real overlay may have replaced terminal cells; an app update has not. Preserve that
            // invalidation through nested pauses, and never overwrite a concurrently acquired pause.
            if (redraw) Invalidate();
            Interlocked.Decrement(ref _paused);
        }
    }

    /// <summary>A pause of a live session's drawing; dispose it to resume.</summary>
    public sealed class LivePause : IDisposable {
        private readonly LiveSession _session;
        private readonly bool _redraw;
        private int _disposed;

        internal LivePause(LiveSession session, CellBuffer? backdrop, bool redraw = true) {
            _session = session;
            _redraw = redraw;
            Backdrop = backdrop;
        }

        /// <summary>The last frame drawn before the pause (the backdrop of an overlay), or null.</summary>
        public CellBuffer? Backdrop { get; }

        /// <summary>The session that is paused.</summary>
        public LiveSession Session => _session;

        /// <summary>Draws a frame through the session's output (diffed like any live frame).</summary>
        /// <param name="frame">The frame.</param>
        public void Present(CellBuffer frame) => _session.PresentOverlay(frame ?? throw new ArgumentNullException(nameof(frame)));

        /// <summary>Resumes drawing.</summary>
        public void Dispose() {
            if (Interlocked.Exchange(ref _disposed, 1) == 0) {
                _session.Resume(_redraw);
            }
        }
    }
}
