#if NET10_0_OR_GREATER
using System;
using System.Runtime.InteropServices;

namespace ConsoleMonster.Interop {
    /// <summary>Reads how the process handles a signal; callers guard Linux/macOS before loading libc.</summary>
    internal static class UnixSignalNative {
        /// <summary>The installed native handler, 0 for the default action or 1 when the signal is ignored.</summary>
        internal static IntPtr Handler(PosixSignal signal) {
            // The handler is the first field of struct sigaction, which takes 152 bytes on Linux and 16 on macOS.
            IntPtr[] action = new IntPtr[64];
            // The same numbers on Linux and macOS.
            int number = signal == PosixSignal.SIGHUP ? 1 : signal == PosixSignal.SIGTERM ? 15 : throw new ArgumentOutOfRangeException(nameof(signal));
            if (SigAction(number, IntPtr.Zero, action) != 0) { throw new System.IO.IOException("sigaction failed: " + Marshal.GetLastPInvokeError()); }
            return action[0];
        }

        [DllImport("libc", EntryPoint = "sigaction", SetLastError = true)]
        private static extern int SigAction(int signal, IntPtr action, [Out] IntPtr[] previous);
    }
}
#endif
