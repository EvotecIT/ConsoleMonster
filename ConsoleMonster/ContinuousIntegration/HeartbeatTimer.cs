using System;
using System.IO;
using System.Threading;

namespace ConsoleMonster {
    /// <summary>
    /// Runs a heartbeat check on a timer, so a long item, setup or teardown still writes progress lines while nothing
    /// finishes. Checks made from the caller's own thread go through <see cref="Run"/> and share the timer's lock, so a line
    /// is never written twice or from two threads at once. After <see cref="Dispose"/> returns no check runs any more.
    /// </summary>
    internal sealed class HeartbeatTimer : IDisposable {
        private readonly object _gate = new object();
        private readonly Action _tick;
        private readonly Timer _timer;
        private bool _stopped;

        /// <summary>Starts the timer.</summary>
        /// <param name="period">How often the check runs.</param>
        /// <param name="tick">The check; it runs under the shared lock.</param>
        public HeartbeatTimer(TimeSpan period, Action tick) {
            if (period <= TimeSpan.Zero) { throw new ArgumentOutOfRangeException(nameof(period)); }
            _tick = tick ?? throw new ArgumentNullException(nameof(tick));
            _timer = new Timer(_ => Tick(), null, period, period);
        }

        /// <summary>Runs an action under the lock the timer's checks use, unless the timer has stopped.</summary>
        /// <param name="action">The action.</param>
        public void Run(Action action) {
            lock (_gate) {
                if (!_stopped) { action(); }
            }
        }

        /// <summary>Stops the timer; a check already running finishes first.</summary>
        public void Dispose() {
            _timer.Dispose();
            lock (_gate) {
                _stopped = true;
            }
        }

        private void Tick() {
            try {
                Run(_tick);
            } catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is InvalidOperationException) {
                // A progress line that cannot be written must not end the process from a timer thread.
            }
        }
    }
}
