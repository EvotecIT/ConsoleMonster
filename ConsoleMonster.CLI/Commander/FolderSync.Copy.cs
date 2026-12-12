using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using ConsoleMonster.CLI.Showcase;

namespace ConsoleMonster.Apps.Commander {
    internal static partial class FolderSync {
        private const long ReadLimit = 64L * 1024 * 1024;

        // Bind confirmation to content rather than length and timestamps. Copy through the
        // checked handle so a selected file can never turn into a recursive folder copy.
        private static string HashFile(string path, ref long remaining, CancellationToken token, Stream? copy = null) {
            if (DiffCommand.IsDirectory(path)) { throw new IOException("Expected a file: " + path); }
            using var input = RegularFile.Open(path);
            if (input.Length > remaining) { throw new InvalidDataException("Folder sync exceeds 64 MiB combined."); }
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[32768];
            while (true) {
                token.ThrowIfCancellationRequested();
                int count = input.Read(buffer);
                if (count == 0) { return Convert.ToHexString(hash.GetHashAndReset()); }
                remaining -= count;
                if (remaining < 0) { throw new InvalidDataException("Folder sync exceeds 64 MiB combined."); }
                hash.AppendData(buffer, 0, count);
                copy?.Write(buffer, 0, count);
            }
        }

        private static void EnsureFolder(string path) {
            if (!Directory.Exists(path)) {
                string parent = Path.GetDirectoryName(path) ?? throw new DirectoryNotFoundException(path);
                EnsureFolder(parent);
                if (OperatingSystem.IsWindows()) { Directory.CreateDirectory(path); }
                else { Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
            }
            if (!DiffCommand.IsDirectory(path)) { throw new IOException("Folder is unavailable: " + path); }
        }

        internal static void Apply(Change item, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            if (item.Disabled != null || item.Source == null) { throw new IOException("This item cannot be synchronized."); }
            if (DiffCommand.IsDirectory(item.Source) != (item.After == null)) { throw new IOException("Source changed type."); }
            if (item.After == null) {
                EnsureFolder(item.Target);
                return;
            }

            string folder = Path.GetDirectoryName(item.Target)!;
            EnsureFolder(folder);
            string stage = Path.Combine(folder, ".cmon-sync-" + Guid.NewGuid().ToString("N"));
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) { options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite; }
            bool staged = false;
            long remaining = ReadLimit;
            try {
                using (var output = new FileStream(stage, options)) {
                    staged = true;
                    if (HashFile(item.Source, ref remaining, token, output) != item.After) { throw new IOException("Source changed since comparison."); }
                    output.Flush(true);
                }
                if (!OperatingSystem.IsWindows()) {
                    UnixFileMode mode = File.GetUnixFileMode(item.Before == null ? item.Source : item.Target);
                    if ((mode & (UnixFileMode.SetUser | UnixFileMode.SetGroup)) != 0) {
                        throw new IOException("Cannot copy special permission bits.");
                    }
                    File.SetUnixFileMode(stage, mode);
                }
                token.ThrowIfCancellationRequested();
                if (item.Before == null) {
                    // Create only. A newly arrived destination is never a confirmed replacement.
                    File.Move(stage, item.Target);
                    staged = false;
                    return;
                }
                if (HashFile(item.Target, ref remaining, token) != item.Before) { throw new IOException("Destination changed since comparison."); }
                string backup = stage;
                if (OperatingSystem.IsWindows()) {
                    backup += ".previous";
                    File.Replace(stage, item.Target, backup);
                } else {
                    RegularFile.Exchange(stage, item.Target);
                }
                staged = false;

                // If a writer won the race after verification, preserve the displaced content.
                long budget = ReadLimit;
                try {
                    if (HashFile(backup, ref budget, CancellationToken.None) != item.Before) {
                        throw new IOException("Concurrent destination change.");
                    }
                    File.Delete(backup);
                } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) {
                    throw new IOException("Copied. Check the retained backup at " + backup, ex);
                }
            } finally {
                if (staged) { File.Delete(stage); }
            }
        }
    }
}
