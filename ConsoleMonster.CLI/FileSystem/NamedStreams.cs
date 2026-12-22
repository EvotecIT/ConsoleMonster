using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace ConsoleMonster.FileSystem {
    /// <summary>
    /// NTFS alternate data streams, such as the <c>Zone.Identifier</c> mark on a downloaded file. An ordinary read and write
    /// of a file leaves them behind.
    /// </summary>
    internal static class NamedStreams {
        /// <summary>
        /// Copies every named stream that <paramref name="target"/> doesn't have yet. Returns null when all were copied, or a
        /// sentence naming the ones that weren't.
        /// </summary>
        internal static string? Copy(string source, string target, byte[] buffer, FileShare share) {
            if (!OperatingSystem.IsWindows()) { return null; }
            List<string> lost = new List<string>();
            string? reason = null;
            try {
                foreach (string name in List(source)) {
                    try {
                        using FileStream input = new FileStream(source + ":" + name, FileMode.Open, FileAccess.Read, share);
                        using FileStream output = new FileStream(target + ":" + name, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0) { output.Write(buffer, 0, read); }
                    } catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is NotSupportedException || error is ArgumentException) {
                        lost.Add(name);
                        reason ??= error.Message;
                    }
                }
            } catch (IOException error) { return "Alternate data streams couldn't be listed: " + error.Message; }
            return lost.Count == 0 ? null : "Alternate data streams not copied: " + string.Join(", ", lost) + ". " + reason;
        }

        private static List<string> List(string path) {
            List<string> names = new List<string>();
            IntPtr search = FindFirstStream(path, 0, out StreamData data, 0);
            if (search == new IntPtr(-1)) {
                int code = Marshal.GetLastPInvokeError();
                // ERROR_HANDLE_EOF: no streams. The others: the volume doesn't have any (FAT, some network shares).
                if (code == 38 || code == 87 || code == 1 || code == 50) { return names; }
                throw new IOException(new Win32Exception(code).Message);
            }
            try {
                do {
                    // ":name:$DATA"; the file's own content is "::$DATA".
                    string name = data.Name;
                    int end = name.LastIndexOf(':');
                    if (end > 1 && name.EndsWith(":$DATA", StringComparison.Ordinal)) { names.Add(name.Substring(1, end - 1)); }
                } while (FindNextStream(search, out data));
                int last = Marshal.GetLastPInvokeError();
                if (last != 38) { throw new IOException(new Win32Exception(last).Message); }
            } finally { FindClose(search); }
            return names;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StreamData {
            internal long Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 296)] internal string Name;
        }

        [DllImport("kernel32.dll", EntryPoint = "FindFirstStreamW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstStream(string path, int level, out StreamData data, uint flags);

        [DllImport("kernel32.dll", EntryPoint = "FindNextStreamW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FindNextStream(IntPtr search, out StreamData data);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FindClose(IntPtr search);
    }
}
