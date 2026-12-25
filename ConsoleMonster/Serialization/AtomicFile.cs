using System;
using System.IO;
#if !NET
using System.Globalization;
using System.Runtime.InteropServices;
#endif
using System.Text;

namespace ConsoleMonster.Serialization {
    /// <summary>Replaces a text file in one step.</summary>
    internal static class AtomicFile {
        /// <summary>
        /// Writes UTF-8 text without a byte order mark beside the target and moves it into place: a reader never sees half a
        /// file, a crash leaves the old one, its permissions stay, and a link at the target is replaced rather than written through.
        /// </summary>
        /// <param name="path">The file. Its folder must exist.</param>
        /// <param name="text">The whole content.</param>
        internal static void WriteAllText(string path, string text) {
            string full = Path.GetFullPath(path);
            string temporary = Path.Combine(Path.GetDirectoryName(full)!, "." + Guid.NewGuid().ToString("N") + ".tmp");
            try {
                File.WriteAllText(temporary, text, new UTF8Encoding(false));
                bool exists = File.Exists(full);
                if (exists && (File.GetAttributes(full) & FileAttributes.ReparsePoint) == 0) {
#if NET
                    if (!OperatingSystem.IsWindows()) { File.SetUnixFileMode(temporary, File.GetUnixFileMode(full)); }
#endif
                    // Keeps the file's own permissions on Windows, where a move would give it the folder's.
                    File.Replace(temporary, full, null);
                    return;
                }
#if NET
                File.Move(temporary, full, overwrite: true);
#else
                if (!exists) {
                    File.Move(temporary, full);
                    return;
                }
                // The system's own rename replaces a link without a moment in which neither exists.
                bool moved = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? MoveFileEx(temporary, full, 1) : Rename(Encoding.UTF8.GetBytes(temporary + "\0"), Encoding.UTF8.GetBytes(full + "\0")) == 0;
                if (!moved) {
                    int error = Marshal.GetLastWin32Error();
                    throw new IOException("Cannot replace '" + full + "' (system error " + error.ToString(CultureInfo.InvariantCulture) + ").");
                }
#endif
            } finally {
                if (File.Exists(temporary)) { File.Delete(temporary); }
            }
        }

#if !NET
        [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MoveFileEx(string source, string target, uint flags);
        [DllImport("libc", EntryPoint = "rename", SetLastError = true)]
        private static extern int Rename(byte[] source, byte[] target);
#endif
    }
}
