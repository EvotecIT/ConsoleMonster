using System;
using System.Threading;
using ConsoleMonster.Rendering;

namespace ConsoleMonster.Live {
    public sealed partial class LiveSession {
        private readonly object _screenOwnerGate = new object();
        private LivePause? _screenOwnerPause;
        private bool _screenOwnerParked;
        private ConsoleCapture? _screenOwnerCapture;
        // While set, the session writes nothing to the console: one-shot writes go straight to it instead, and queued lines
        // wait for ReclaimScreen.
        private volatile bool _screenYielded;

        // A session drawing on the console with the console's own profile gives way to a screen owner
        // (Terminal.UseScreenOwner); one given its own profile or output keeps drawing, as documented there.
        internal bool FollowsScreenOwner => IsRunning && _onConsole && _options.Profile == null && _options.Output == null && SupportsLiveFrames;

        // Whether the session has given the screen to an owner.
        internal bool ScreenYielded => _screenYielded;

        /// <summary>
        /// Stops drawing while another component owns the screen: pending captured lines are written, an inline area is
        /// cleared and a full-screen session leaves the alternate screen. Updates keep being applied. Meanwhile console
        /// output the session captures and one-shot writes (<c>Terminal.Write</c>) go straight to
        /// the console as append-only lines, so the owner's own output reaches the screen; lines captured before are
        /// written first. If anything fails part-way, the session is left drawing as before and the error is rethrown.
        /// </summary>
        /// <returns>Whether the session gave way (false when it is not running or already gave way).</returns>
        internal bool YieldScreen() {
            lock (_screenOwnerGate) {
                if (_screenOwnerPause != null || !IsRunning) { return false; }
                _screenOwnerPause = Pause();
                try {
                    ConsoleCapture? capture;
                    lock (CurrentGate) { capture = _capture; }
                    if (capture != null) {
                        // Unfinished captured lines go to the log, and the log reaches the output, before anything else is
                        // written.
                        capture.Bypass(true);
                        _screenOwnerCapture = capture;
                    }
                    // Everything queued before is applied first, in order. What does not finish in time stays queued until the
                    // screen returns.
                    if (Thread.CurrentThread != _thread) { QueueFlush().Wait(TimeSpan.FromSeconds(2)); }
                    lock (_outputGate) { LeaveScreen(); }
                    return true;
                } catch {
                    Restore();
                    throw;
                }
            }
        }

        // Prints the lines that wait for the scrollback and moves the drawing out of the way. Writes accepted meanwhile are
        // printed too, so a writer's next line, which goes straight to the console, cannot overtake them; on the last
        // pass they wait, so a writer that never pauses cannot hold the screen. A write behind a log line that is still in the
        // event queue waits with it.
        private void LeaveScreen() {
            for (int pass = 1; CanOverlay && _output != null; pass++) {
                if (LastReady() is AcceptedWrite ready) { RouteAccepted(ready); }
                if (_output is InlineOutput inline) {
                    FlushUnrouted(keepFailed: true);
                    inline.Park();
                    _screenOwnerParked = true;
                } else {
                    if (!_screenOwnerParked) { _output.EndLive(); }
                    _screenOwnerParked = true;
                    FlushUnrouted(keepFailed: true);
                }
                lock (_acceptedGate) {
                    AcceptedWrite? more = LastReady();
                    if (more != null && pass == 20) {
                        QueueAccepted(more);
                        FlushUnrouted(keepFailed: true);
                    }
                    if (more == null || pass == 20) { _screenYielded = true; return; }
                }
            }
            _screenYielded = true;
        }

        /// <summary>Draws again after <see cref="YieldScreen"/>; the next frame shows the current state below anything written meanwhile.</summary>
        internal void ReclaimScreen() {
            lock (_screenOwnerGate) {
                Restore();
            }
        }

        // Undoes a yield, complete or part-way: capture first, then the area, then drawing.
        private void Restore() {
            LivePause? pause = _screenOwnerPause;
            if (pause == null) { return; }
            _screenOwnerPause = null;
            try {
                _screenOwnerCapture?.Bypass(false);
                _screenOwnerCapture = null;
                lock (_outputGate) {
                    _screenYielded = false;
                    if (_screenOwnerParked && IsRunning) { Unpark(); }
                }
            } finally {
                _screenOwnerParked = false;
                pause.Dispose();
            }
        }
    }
}
