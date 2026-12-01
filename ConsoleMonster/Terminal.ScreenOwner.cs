using System;
using System.Collections.Generic;
using System.Threading;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Output;

namespace ConsoleMonster {
    public static partial class Terminal {
        private static readonly object ScreenGate = new object();
        private static readonly List<ScreenOwnerScope> ScreenOwners = new List<ScreenOwnerScope>();
        // Serializes giving the screen to the first owner and back after the last one. It is never taken while drawing,
        // so a session's output lock can be taken under it.
        private static readonly object ScreenHandover = new object();
        private static Live.LiveSession? _yielded;

        /// <summary>
        /// The component that declared it owns the console screen (<see cref="UseScreenOwner"/>), or null when the screen is
        /// free. The most recent declaration wins while several are open.
        /// </summary>
        public static string? ScreenOwner {
            get {
                lock (ScreenGate) {
                    return ScreenOwners.Count == 0 ? null : ScreenOwners[ScreenOwners.Count - 1].Owner;
                }
            }
        }

        /// <summary>
        /// Declares that another component draws the console screen (a full-screen dashboard, a host's own progress display)
        /// until the scope is disposed. Meanwhile console output from every thread uses <see cref="OutputMode.Stream"/>
        /// instead of <see cref="OutputMode.Interactive"/>: live views, progress and dashboards write append-only lines and
        /// prompts that need to redraw do not start, so nothing draws over the owner's frames. A live session already drawing
        /// on the console stops drawing: its inline area is cleared (a full-screen session leaves the alternate screen),
        /// updates keep being applied, and it draws again, with the current state, when the last owner releases the
        /// screen. Plain output stays plain; output sent to another target (<see cref="Use"/>, a recording, a writer) and
        /// sessions given their own profile or output are not affected. For a child process,
        /// <c>CONSOLEMONSTER_MODE=stream</c> does the same.
        /// </summary>
        /// <param name="owner">Who owns the screen, for diagnostics (for example <c>Maester dashboard</c>).</param>
        /// <returns>A scope that releases the screen; disposing it twice is harmless.</returns>
        /// <example><code>
        /// using (Terminal.UseScreenOwner("Maester dashboard")) {
        ///     RunChecks(); // ConsoleMonster progress inside writes stream lines
        /// }
        /// </code></example>
        public static IDisposable UseScreenOwner(string owner) {
            if (string.IsNullOrWhiteSpace(owner)) { throw new ArgumentException("Name the component that owns the screen.", nameof(owner)); }
            ScreenOwnerScope scope = new ScreenOwnerScope(owner);
            lock (ScreenHandover) {
                lock (ScreenGate) {
                    ScreenOwners.Add(scope);
                }
                try {
                    YieldDrawingSession(ConsoleOwner);
                } catch {
                    // A handover that failed leaves no owner behind; the session has already undone its part.
                    lock (ScreenGate) {
                        ScreenOwners.Remove(scope);
                    }
                    throw;
                }
            }
            return scope;
        }

        // A session that started drawing on the console while an owner held the screen gives way as soon as it starts.
        internal static void GiveScreenToOwner(Live.LiveSession session) {
            lock (ScreenHandover) {
                bool owned;
                lock (ScreenGate) {
                    owned = ScreenOwners.Count > 0;
                }
                if (owned && ReferenceEquals(ConsoleOwner, session)) {
                    YieldDrawingSession(session);
                }
            }
        }

        // Called under ScreenHandover: the session drawing on the console gives way unless one already has.
        private static void YieldDrawingSession(Live.LiveSession? drawing) {
            // A session that stopped while it had given way no longer holds the place.
            if (_yielded != null && !_yielded.IsRunning) { _yielded = null; }
            if (_yielded == null && drawing != null && drawing.FollowsScreenOwner && drawing.YieldScreen()) {
                _yielded = drawing;
            }
        }

        // The console profile while another component owns the screen: interactive output becomes append-only.
        internal static TerminalProfile ApplyScreenOwner(TerminalProfile profile) {
            lock (ScreenGate) {
                if (ScreenOwners.Count == 0) {
                    return profile;
                }
            }
            return profile.Mode == OutputMode.Interactive ? profile.WithMode(OutputMode.Stream) : profile;
        }

        private sealed class ScreenOwnerScope : IDisposable {
            private int _disposed;

            internal ScreenOwnerScope(string owner) { Owner = owner; }

            internal string Owner { get; }

            public void Dispose() {
                if (Interlocked.Exchange(ref _disposed, 1) == 0) {
                    lock (ScreenHandover) {
                        bool last;
                        lock (ScreenGate) {
                            ScreenOwners.Remove(this);
                            last = ScreenOwners.Count == 0;
                        }
                        if (last) {
                            Live.LiveSession? yielded = _yielded;
                            _yielded = null;
                            yielded?.ReclaimScreen();
                        }
                    }
                }
            }
        }
    }
}
