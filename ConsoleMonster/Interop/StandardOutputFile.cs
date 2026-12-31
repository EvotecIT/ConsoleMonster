using System;
using System.Runtime.InteropServices;

namespace ConsoleMonster.Interop {

    /// <summary>Tells a redirected standard output that is a file from a pipe.</summary>
    internal static class StandardOutputFile {
        private const uint DiskFile = 1;
        private const int Current = 1;

        internal static bool IsFile(IntPtr windowsHandle) {
            if (WindowsConsole.IsWindows) { return WindowsConsole.FileType(windowsHandle) == DiskFile; }
            // Only a file has a position; pipes and sockets refuse to tell one.
            try { return lseek(1, IntPtr.Zero, Current).ToInt64() >= 0; } catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException) { return false; }
        }

        [DllImport("libc", SetLastError = true)]
        private static extern IntPtr lseek(int descriptor, IntPtr offset, int origin);
    }
}
