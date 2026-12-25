using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Layout;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Live {
    public sealed partial class LiveSession {
        private LogRegion? _captureLog;
        private IWidget? _captureRoot;
        private int _captureHeight;
        private bool _outputFinished;
        private volatile bool _applying; // The dispatcher has taken an event that may print something.

        // One-shot writes accepted by TryWriteAbove, in order. Each has an event in the queue that routes it. Stopping, or giving
        // up the screen, can route the waiting writes ahead of a later write; their events then have nothing left to do.
        private readonly object _acceptedGate = new object();
        private readonly Queue<AcceptedWrite> _accepted = new Queue<AcceptedWrite>();

        private sealed class AcceptedWrite {
            internal AcceptedWrite(ConsoleWriteBlock block) { Block = block; }
            internal ConsoleWriteBlock Block { get; }
            internal bool Routed { get; set; } // Protected by _acceptedGate.
        }

        // Nothing prints below a full-screen session before it ends: its screen is thrown away, and the lines with it.
        private bool KeepsLinesForScrollback => SupportsLiveFrames && _options.Mode == LiveMode.FullScreen && !_restored;

        private bool AcceptWrite(ConsoleWriteBlock write) {
            lock (_acceptedGate) {
                // The time is not used, and setting it keeps a caller's clock from running under this lock.
                AcceptedWrite accepted = new AcceptedWrite(write);
                if (_screenYielded || !TryPost(new LiveEvent("$console", "write-block") { Payload = accepted }.WithTime(1))) { return false; }
                _accepted.Enqueue(accepted);
                return true;
            }
        }

        // Live output only queues the write, so it needs no output lock; stream output writes it at once.
        // Routes up to the given write, or all of them.
        private void RouteAccepted(AcceptedWrite? last = null) {
            if (SupportsLiveFrames || _output == null) {
                QueueAccepted(last);
                return;
            }
            lock (_outputGate) {
                while (NextAccepted(last) is AcceptedWrite write) { RouteConsoleWrite(write.Block); }
            }
        }

        // Moves accepted writes to the scrollback queue without the output lock, which a blocked output can hold.
        private void QueueAccepted(AcceptedWrite? last = null) {
            lock (_acceptedGate) {
                while (NextAccepted(last) is AcceptedWrite write) { _unroutedLines.Enqueue(write.Block); }
            }
        }

        private AcceptedWrite? NextAccepted(AcceptedWrite? last) {
            lock (_acceptedGate) {
                if (_accepted.Count == 0 || last?.Routed == true) { return null; }
                AcceptedWrite write = _accepted.Dequeue();
                write.Routed = true;
                return write;
            }
        }

        // The last accepted write with no other output before it in the event queue.
        private AcceptedWrite? LastReady() {
            lock (_acceptedGate) {
                AcceptedWrite? last = null;
                foreach (LiveEvent queued in _queue) {
                    if (queued.Operation == "write" && !(queued.Payload is AcceptedWrite)
                        && (queued.WidgetId != "$log" || (queued.Text != null && !TryGetTarget("$log", out _)))) {
                        return last?.Routed == false ? last : null;
                    }
                    if (queued.Payload is AcceptedWrite write) { last = write; }
                }
                return _accepted.Count > 0 ? _accepted.Last() : null;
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
                    // Accepted writes and log lines keep their order in the event queue, which is applied before the final flush.
                    _lateLines.Enqueue(write);
                    return true;
                }
            }
            lock (_outputGate) {
                if (_outputFinished || _output == null) { return false; }
                if (SupportsLiveFrames || _restored || !_lateLines.IsEmpty || (_began && (_applying || !_queue.IsEmpty))) {
                    _lateLines.Enqueue(write);
                } else {
                    RouteAccepted();
                    RouteConsoleWrite(write);
                }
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

        // Only once the events before them are applied.
        private void FlushLate() {
            while (_lateLines.TryDequeue(out ConsoleWriteBlock? write)) { _unroutedLines.Enqueue(write); }
            FlushUnrouted();
        }

        // keepFailed: a block whose write fails stays first in the queue, for a caller that reports the error and goes on, and
        // continues after the parts that were written. An inline output writes the whole batch at its end, so its blocks stay
        // until then.
        private void FlushUnrouted(bool keepFailed = false) {
            Rendering.InlineOutput? inline = _output as Rendering.InlineOutput;
            inline?.BeginWriteBatch();
            ConsoleWriteBlock[] blocks = _unroutedLines.ToArray();
            try {
                foreach (ConsoleWriteBlock write in blocks) {
                    if (!keepFailed) { _unroutedLines.TryDequeue(out _); }
                    write.Write(_output!, record: keepFailed && inline == null);
                    if (keepFailed && inline == null) { _unroutedLines.TryDequeue(out _); }
                }
            } finally {
                try { inline?.EndWriteBatch(); }
                finally {
                    // Written text is not printed again, even if flushing it failed.
                    if (keepFailed && inline?.BatchWritten == true) {
                        for (int i = 0; i < blocks.Length; i++) { _unroutedLines.TryDequeue(out _); }
                    }
                }
            }
        }
    }
}
