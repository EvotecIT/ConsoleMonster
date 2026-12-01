using System;
using System.Threading;
using ConsoleMonster.Rendering;

namespace ConsoleMonster.Live {
    public sealed partial class LiveSession {
        private readonly object _screenOwnerGate = new object();
        private LivePause? _screenOwnerPause;
        private bool _screenOwnerParked;
        private ConsoleCapture? _screenOwnerCapture;

        // A session drawing on the console with the console's own profile gives way to a screen owner
        // (Terminal.UseScreenOwner); one given its own profile or output keeps drawing, as documented there.
        internal bool FollowsScreenOwner => IsRunning && _onConsole && _options.Profile == null && _options.Output == null && SupportsLiveFrames;

        /// <summary>
        /// Stops drawing while another component owns the screen: pending captured lines are written, an inline area is
        /// cleared and a full-screen session leaves the alternate screen. Updates keep being applied. Console output the
        /// session captures goes straight to the console meanwhile, so the owner's own writes reach the screen; lines
        /// captured before are written first.
        /// </summary>
        /// <returns>Whether the session gave way (false when it is not running or already gave way).</returns>
        internal bool YieldScreen() {
            lock (_screenOwnerGate) {
                if (_screenOwnerPause != null || !IsRunning) { return false; }
                _screenOwnerPause = Pause();
                ConsoleCapture? capture;
                lock (CurrentGate) { capture = _capture; }
                if (capture != null) {
                    // Unfinished captured lines go to the log, and the log reaches the output, before anything else is written.
                    capture.Bypass(true);
                    _screenOwnerCapture = capture;
                    if (Thread.CurrentThread != _thread) { QueueFlush().Wait(TimeSpan.FromSeconds(2)); }
                }
                lock (_outputGate) {
                    if (CanOverlay && _output != null) {
                        if (_output is InlineOutput inline) {
                            FlushUnrouted();
                            inline.Park();
                        } else {
                            _output.EndLive();
                        }
                        _screenOwnerParked = true;
                    }
                }
                return true;
            }
        }

        /// <summary>Draws again after <see cref="YieldScreen"/>; the next frame shows the current state below anything written meanwhile.</summary>
        internal void ReclaimScreen() {
            lock (_screenOwnerGate) {
                LivePause? pause = _screenOwnerPause;
                if (pause == null) { return; }
                _screenOwnerPause = null;
                try {
                    if (_screenOwnerParked && IsRunning) { Unpark(); }
                } finally {
                    _screenOwnerParked = false;
                    _screenOwnerCapture?.Bypass(false);
                    _screenOwnerCapture = null;
                    pause.Dispose();
                }
            }
        }
    }
}
