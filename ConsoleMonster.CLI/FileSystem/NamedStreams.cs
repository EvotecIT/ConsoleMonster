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
        /// sentence naming the ones that weren't. <paramref name="failed"/> says that some couldn't be copied, rather than
        /// giving way to a stream the target already had. <paramref name="own"/> collects the streams written to the target, so
        /// that a retry finishes or checks them instead of taking them for the target's own.
        /// </summary>
        internal static string? Copy(string source, string target, byte[] buffer, FileShare share, OpenSources sources, ISet<string>? own, out bool failed) {
            failed = false;
            if (!OperatingSystem.IsWindows()) { return null; }
            List<string> lost = new List<string>(), kept = new List<string>();
            string? reason = null;
            try {
                List<string> names = List(source);
                HashSet<string> existing = new HashSet<string>(names.Count == 0 ? names : List(target), StringComparer.OrdinalIgnoreCase);
                foreach (string name in names) {
                    string copy = target + ":" + name;
                    bool resume = existing.Contains(name);
                    if (resume && own?.Contains(copy) != true) { kept.Add(name); continue; }
                    bool created = false;
                    try {
                        FileStream input = sources.Open(source + ":" + name, share);
                        // Like the file itself, a stream ends at the length it had when opened.
                        long left = input.Length;
                        using FileStream output = new FileStream(copy, resume ? FileMode.Open : FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                        if (resume) {
                            // Whatever an earlier attempt wrote is the start of the source. Anything else was changed since.
                            if (output.Length > left || !StartsWith(input, output, buffer)) {
                                throw new IOException("The source or its copy at " + ExactPath.Plain(copy) + " changed since the last attempt.");
                            }
                            left -= output.Length;
                        } else {
                            created = true;
                            own?.Add(copy);
                        }
                        int read;
                        while (left > 0 && (read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, left))) > 0) {
                            output.Write(buffer, 0, read);
                            left -= read;
                        }
                    } catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is NotSupportedException || error is ArgumentException) {
                        lost.Add(name);
                        reason ??= error.Message;
                        if (!created) { continue; }
                        try {
                            File.Delete(copy);
                            own?.Remove(copy);
                        } catch (Exception cleanup) when (cleanup is IOException || cleanup is UnauthorizedAccessException) {
                            reason += " An incomplete copy is left at " + ExactPath.Plain(copy) + ".";
                        }
                    }
                }
            } catch (IOException error) {
                failed = true;
                return "Alternate data streams couldn't be listed: " + error.Message;
            }
            failed = lost.Count != 0;
            if (failed) { return "Alternate data streams not copied: " + string.Join(", ", lost) + ". " + reason; }
            return kept.Count == 0 ? null : "The destination kept its own alternate data streams: " + string.Join(", ", kept) + ".";
        }

        // Leaves both streams at the end of what the copy already holds.
        private static bool StartsWith(FileStream input, FileStream output, byte[] buffer) {
            int half = buffer.Length / 2, read;
            while ((read = output.Read(buffer, 0, half)) > 0) {
                Span<byte> expected = buffer.AsSpan(half, read);
                if (input.ReadAtLeast(expected, read, false) != read || !expected.SequenceEqual(buffer.AsSpan(0, read))) { return false; }
            }
            return true;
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
