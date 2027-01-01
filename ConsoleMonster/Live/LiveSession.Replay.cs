using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using ConsoleMonster.Layout;

namespace ConsoleMonster.Live {
    public sealed partial class LiveSession {
        /// <summary>Replays events in order with scaled original timing, then drains and restores the session.</summary>
        /// <param name="root">Target widget tree.</param>
        /// <param name="jsonLines">Borrowed recording input.</param>
        /// <param name="options">Session options; ReplayDelay can supply a deterministic scheduler.</param>
        /// <param name="speed">Playback multiplier; zero or negative disables waits.</param>
        /// <param name="ct">Playback cancellation.</param>
        public static void Replay(IWidget root, TextReader jsonLines, LiveSessionOptions? options = null, double speed = 1.0, CancellationToken ct = default) {
            if (jsonLines == null) { throw new ArgumentNullException(nameof(jsonLines)); }
            Replay(root, LiveRecordingReader.Read(jsonLines), options, speed, ct);
        }

        /// <summary>Replays already decoded events with the same timing, cancellation and drain policy as a recording reader.</summary>
        /// <param name="root">Target widget tree.</param>
        /// <param name="events">Events in recording order. A recording target with SkipDelays captures logical time groups
        /// without real waits, unless an explicit ReplayDelay scheduler is supplied.</param>
        /// <param name="options">Session configuration.</param>
        /// <param name="speed">Playback multiplier; zero or negative disables waits.</param>
        /// <param name="ct">Playback cancellation.</param>
        public static void Replay(IWidget root, IEnumerable<LiveEvent> events, LiveSessionOptions? options = null, double speed = 1.0, CancellationToken ct = default) {
            if (events == null) { throw new ArgumentNullException(nameof(events)); }
            if (double.IsNaN(speed) || double.IsInfinity(speed)) { throw new ArgumentOutOfRangeException(nameof(speed)); }
            // Starting the session opens (and empties) its recording file, so a cancelled replay must not get that far.
            ct.ThrowIfCancellationRequested();
            LiveSessionOptions configuration = options ?? new LiveSessionOptions();
            using (LiveSession session = new LiveSession(root, configuration)) {
                if (speed > 0) {
                    session._timelineScale = speed;
                }
                session.Start();
                using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct, session.Cancellation)) {
                    TimeSpan baseline = session.RealElapsed;
                    TimeSpan requestedDelay = TimeSpan.Zero;
                    bool checkpoints = session._recordingTarget?.SkipDelays == true && configuration.ReplayDelay == null;
                    foreach (LiveEvent liveEvent in events) {
                        linked.Token.ThrowIfCancellationRequested();
                        if (checkpoints) {
                            double milliseconds = Math.Max(0, liveEvent.Time / (speed > 0 ? speed : 1));
                            if (milliseconds > TimeSpan.MaxValue.TotalMilliseconds) { throw new FormatException("Replay time is too large."); }
                            TimeSpan due = TimeSpan.FromMilliseconds(milliseconds);
                            if (due > requestedDelay) {
                                session.DelayCore(TimeSpan.Zero, linked.Token);
                                session.AdvanceDelayClock(due - requestedDelay);
                                requestedDelay = due;
                            }
                        } else if (speed > 0) {
                            double milliseconds = Math.Max(0, liveEvent.Time / speed);
                            if (milliseconds > TimeSpan.MaxValue.TotalMilliseconds) { throw new FormatException("Replay time is too large."); }
                            TimeSpan due = TimeSpan.FromMilliseconds(milliseconds);
                            TimeSpan elapsed = configuration.ReplayDelay == null ? session.RealElapsed - baseline : requestedDelay;
                            TimeSpan remaining = due - elapsed;
                            if (remaining > TimeSpan.Zero) {
                                if (configuration.ReplayDelay != null) { configuration.ReplayDelay(remaining, linked.Token); }
                                else { WaitForReplay(remaining, linked.Token); }
                                requestedDelay += remaining;
                            }
                        }
                        linked.Token.ThrowIfCancellationRequested();
                        session.PostWhenRoom(liveEvent, linked.Token);
                    }
                    if (checkpoints) { session.DelayCore(TimeSpan.Zero, linked.Token); }
                }
            }
        }

        // A live producer must never wait, but a replay can: a full queue only slows it down. Stopping the session cancels the token.
        private void PostWhenRoom(LiveEvent liveEvent, CancellationToken cancellation) {
            while (!TryPost(liveEvent)) {
                if (cancellation.WaitHandle.WaitOne(1)) { cancellation.ThrowIfCancellationRequested(); }
            }
        }

        private static void WaitForReplay(TimeSpan delay, CancellationToken cancellation) {
            // WaitHandle timeouts have a signed-32-bit millisecond limit.
            while (delay > TimeSpan.Zero) {
                TimeSpan slice = delay > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : delay;
                if (cancellation.WaitHandle.WaitOne(slice)) { cancellation.ThrowIfCancellationRequested(); }
                delay -= slice;
            }
        }
    }
}
