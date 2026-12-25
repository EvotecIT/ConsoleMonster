using System.Collections.Generic;
using ConsoleMonster.Layout;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Live {
    public sealed partial class LiveSession {
        private LogRegion? _captureLog;
        private IWidget? _captureRoot;
        private int _captureHeight;
        private bool _outputFinished;

        // One-shot writes accepted by TryWriteAbove, in order. Each has an event in the queue, which routes the oldest one:
        // stopping, or giving up the screen, can then route the waiting writes ahead of a later write without reordering.
        private readonly object _acceptedGate = new object();
        private readonly Queue<ConsoleWriteBlock> _accepted = new Queue<ConsoleWriteBlock>();

        // Nothing prints below a full-screen session before it ends: its screen is thrown away, and the lines with it.
        private bool KeepsLinesForScrollback => SupportsLiveFrames && _options.Mode == LiveMode.FullScreen && !_restored;

        private bool AcceptWrite(ConsoleWriteBlock write) {
            lock (_acceptedGate) {
                // The time is not used, and setting it keeps a caller's clock from running under this lock.
                if (_screenYielded || !TryPost(new LiveEvent("$console", "write-block").WithTime(1))) { return false; }
                _accepted.Enqueue(write);
                return true;
            }
        }

        // Live output only queues the write, so it needs no output lock; stream output writes it at once.
        private void RouteAccepted(bool all) {
            if (SupportsLiveFrames || _output == null) {
                lock (_acceptedGate) {
                    while (_accepted.Count > 0) {
                        RouteConsoleWrite(_accepted.Dequeue());
                        if (!all) { return; }
                    }
                }
                return;
            }
            lock (_outputGate) {
                do {
                    ConsoleWriteBlock write;
                    lock (_acceptedGate) {
                        if (_accepted.Count == 0) { return; }
                        write = _accepted.Dequeue();
                    }
                    RouteConsoleWrite(write);
                } while (all);
            }
        }

        // Dispatcher-only routing: stream output is progressive; live output preserves each complete write for scrollback.
        private void RouteConsoleWrite(ConsoleWriteBlock write) {
            if (_output != null && !SupportsLiveFrames) {
                lock (_outputGate) { write.Write(_output); }
            } else {
                _unroutedLines.Enqueue(write);
            }
        }

        // Rejected one-shot writes still share the session's physical output lock until its final output is complete.
        // Before restoration, stream writes use that output and live writes wait for scrollback. Restored but not yet
        // finished output keeps late blocks for the final flush. Never invoke Terminal's normal writer under this lock:
        // it serializes writer callbacks, which can themselves request a session snapshot.
        internal bool TryWriteFallback(ConsoleWriteBlock write) {
            if (_screenYielded) { return false; }
            lock (_lifecycle) {
                if (!_renderExited && (_cleanupDeferred || SupportsLiveFrames)) {
                    // Live writes already wait for scrollback; user rendering can still hold _outputGate even before
                    // a stopping caller times out. Admit without waiting for it. Keeping the exit
                    // check and enqueue under _lifecycle makes this precede the render thread's final cleanup.
                    RouteAccepted(all: true);
                    _unroutedLines.Enqueue(write);
                    return true;
                }
            }
            lock (_outputGate) {
                if (_outputFinished || _output == null) { return false; }
                RouteAccepted(all: true);
                if (_restored) { _unroutedLines.Enqueue(write); }
                else { RouteConsoleWrite(write); }
                return true;
            }
        }

        private void RouteUnclaimedLog(LiveEvent liveEvent) {
            StyledText text;
            bool literalFallback = false;
            try {
                text = liveEvent.IsMarkup ? _context!.Markup(liveEvent.Text!) : StyledText.FromPlain(liveEvent.Text);
            } catch (System.FormatException ex) {
                System.Threading.Interlocked.Increment(ref _applyErrors);
                Error(ex);
                literalFallback = true;
                text = StyledText.FromPlain(liveEvent.Text);
            }
            if (_output != null && SupportsLiveFrames && _options.Mode == LiveMode.FullScreen) {
                if (_captureLog == null) {
                    _captureLog = new LogRegion { PreferredHeight = 6, ShowElapsed = false, Wrap = true };
                }
                if (literalFallback) {
                    _captureLog.Write(liveEvent.Text!, liveEvent.Status ?? "info", System.TimeSpan.FromMilliseconds(liveEvent.Time));
                } else { _captureLog.Apply(liveEvent); }
            }
            RouteConsoleWrite(new ConsoleWriteBlock(text.Lines, true));
        }

        private IWidget RootForFrame(int height) {
            if (_captureLog == null) { return _root; }
            if (_captureRoot == null || _captureHeight != height) {
                _captureHeight = height;
                _captureRoot = new Rows().Add(_root, LayoutSize.Fraction(1, 1))
                    .Add(_captureLog, LayoutSize.Fixed(System.Math.Min(6, System.Math.Max(1, height / 3))));
            }
            return _captureRoot;
        }

        private void FlushUnrouted() {
            Rendering.InlineOutput? inline = _output as Rendering.InlineOutput;
            inline?.BeginWriteBatch();
            try {
                int count = _unroutedLines.Count;
                for (int i = 0; i < count && _unroutedLines.TryDequeue(out ConsoleWriteBlock? write); i++) { write.Write(_output!); }
            } finally { inline?.EndWriteBatch(); }
        }
    }
}
