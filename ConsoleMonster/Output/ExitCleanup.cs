using System;
using System.Collections.Generic;
#if NET10_0_OR_GREATER
using System.Runtime.InteropServices;
#endif

namespace ConsoleMonster.Output {
    /// <summary>
    /// Runs terminal cleanup when the process ends: on normal exit, and on Linux and macOS also on SIGTERM and SIGHUP. No
    /// runtime raises <see cref="AppDomain.ProcessExit"/> for SIGHUP, and since .NET 10 none does for SIGTERM.
    /// </summary>
    internal static class ExitCleanup {
        private static readonly object Gate = new object();
        private static readonly List<Action> Actions = new List<Action>();
#if NET10_0_OR_GREATER
        // Kept alive for the process: a collected registration stops listening.
        private static readonly List<PosixSignalRegistration> Signals = new List<PosixSignalRegistration>();
#endif

        static ExitCleanup() {
            AppDomain.CurrentDomain.ProcessExit += (sender, e) => Run();
#if NET10_0_OR_GREATER
            if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS()) { return; }
            foreach (PosixSignal signal in new[] { PosixSignal.SIGTERM, PosixSignal.SIGHUP }) {
                try {
                    IntPtr before = Interop.UnixSignalNative.Handler(signal);
                    PosixSignalRegistration registration = PosixSignalRegistration.Create(signal, OnSignal);
                    // The newest handler runs first, so this one cannot see whether an earlier one goes on to take the signal,
                    // and cleaning up would end a view the program keeps open. No change here means .NET was already handling
                    // the signal for the program, or that it is ignored (nohup). Either way the program decides.
                    if (Interop.UnixSignalNative.Handler(signal) == before) { registration.Dispose(); } else { Signals.Add(registration); }
                } catch (Exception ex) when (ex is System.IO.IOException || ex is PlatformNotSupportedException) {
                    // Process exit still runs the cleanup.
                }
            }
#endif
        }

        /// <summary>Adds a cleanup action for the rest of the process. It may run more than once and must not throw.</summary>
        internal static void Add(Action action) {
            lock (Gate) { Actions.Add(action); }
        }

        private static void Run() {
            Action[] actions;
            lock (Gate) { actions = Actions.ToArray(); }
            foreach (Action action in actions) { action(); }
        }

#if NET10_0_OR_GREATER
        private static void OnSignal(PosixSignalContext context) {
            // A host that took the signal shuts down in its own time and may still be drawing; process exit cleans up after it.
            // Otherwise the signal keeps its default effect and ends the process once this returns.
            if (!context.Cancel) { Run(); }
        }
#endif
    }
}
