using ConsoleMonster.Rendering;

namespace ConsoleMonster.Live {
    public sealed partial class LiveSession {
        private readonly object _screenOwnerGate = new object();
        private LivePause? _screenOwnerPause;
        private bool _screenOwnerParked;

        // A session drawing on the console with the console's own profile gives way to a screen owner
        // (Terminal.UseScreenOwner); one given its own profile or output keeps drawing, as documented there.
        internal bool FollowsScreenOwner => IsRunning && _onConsole && _options.Profile == null && _options.Output == null && SupportsLiveFrames;

        /// <summary>
        /// Stops drawing while another component owns the screen: pending captured lines are written, an inline area is
        /// cleared and a full-screen session leaves the alternate screen. Updates keep being applied.
        /// </summary>
        /// <returns>Whether the session gave way (false when it is not running or already gave way).</returns>
        internal bool YieldScreen() {
            lock (_screenOwnerGate) {
                if (_screenOwnerPause != null || !IsRunning) { return false; }
                _screenOwnerPause = Pause();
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
                    pause.Dispose();
                }
            }
        }
    }
}
