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
        /// Copies every named stream to <paramref name="target"/>, a file or folder that was just created. Returns null when all
        /// were copied, or a sentence naming the ones that weren't.
        /// </summary>
        internal static string? Copy(string source, string target, byte[] buffer, FileShare share, OpenSources sources) {
            if (!OperatingSystem.IsWindows()) { return null; }
            List<string> lost = new List<string>();
            string? reason = null;
            try {
                foreach (string name in List(source)) {
                    string copy = target + ":" + name;
                    bool created = false;
                    try {
                        FileStream input = sources.Open(source + ":" + name, share);
                        using FileStream output = new FileStream(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        created = true;
                        // Like the file itself, a stream ends at the length it had when opened.
                        long left = input.Length;
                        int read;
                        while (left > 0 && (read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, left))) > 0) {
                            output.Write(buffer, 0, read);
                            left -= read;
                        }
                    } catch (Exception error) when (IsStreamError(error)) {
                        lost.Add(name);
                        reason ??= error.Message;
                        if (created) { try { File.Delete(copy); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                    }
                }
            } catch (IOException error) { return "Alternate data streams couldn't be listed: " + error.Message; }
            return lost.Count == 0 ? null : "Alternate data streams not copied: " + string.Join(", ", lost) + ". " + reason;
        }

        /// <summary>
        /// Returns null when <paramref name="target"/> holds an identical copy of every named stream, or a sentence naming the
        /// ones it doesn't. The source streams stay open in <paramref name="sources"/>, so the answer holds until it is disposed.
        /// </summary>
        internal static string? Missing(string source, string target, byte[] buffer, FileShare share, OpenSources sources) {
            if (!OperatingSystem.IsWindows()) { return null; }
            List<string> missing = new List<string>();
            try {
                foreach (string name in List(source)) {
                    try {
                        FileStream input = sources.Open(source + ":" + name, share);
                        using FileStream copy = new FileStream(target + ":" + name, FileMode.Open, FileAccess.Read, FileShare.Read);
                        if (input.Length != copy.Length || !SameContent(input, copy, buffer)) { missing.Add(name); }
                    } catch (Exception error) when (IsStreamError(error)) { missing.Add(name); }
                }
            } catch (IOException error) { return "Alternate data streams couldn't be listed: " + error.Message; }
            return missing.Count == 0 ? null : "The destination folder already existed and doesn't have these alternate data streams: " + string.Join(", ", missing) + ".";
        }

        private static bool SameContent(FileStream first, FileStream second, byte[] buffer) {
            int half = buffer.Length / 2, read;
            while ((read = first.Read(buffer, 0, half)) > 0) {
                Span<byte> other = buffer.AsSpan(half, read);
                if (second.ReadAtLeast(other, read, false) != read || !other.SequenceEqual(buffer.AsSpan(0, read))) { return false; }
            }
            return true;
        }

        private static bool IsStreamError(Exception error) =>
            error is IOException || error is UnauthorizedAccessException || error is NotSupportedException || error is ArgumentException;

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
