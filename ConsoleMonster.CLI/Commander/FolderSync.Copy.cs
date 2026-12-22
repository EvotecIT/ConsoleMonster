using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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
            return HashFile(input, ref remaining, token, copy);
        }

        private static string HashFile(FileStream input, ref long remaining, CancellationToken token, Stream? copy = null) {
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

        // Files staged by an interrupted sync, or replaced by an earlier one. The whole name has to match what Apply writes.
        [GeneratedRegex(@"^\.cmon-sync-[0-9a-f]{32}(-.+\.previous(\.old)?)?\z", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
        private static partial Regex BackupName();

        private static bool IsBackup(DirectoryDiff.Entry? entry) =>
            entry is { Directory: false } && BackupName().IsMatch(Path.GetFileName(entry.Path));

        private static void EnsureFolder(string path) {
            if (!Directory.Exists(path)) {
                string parent = Path.GetDirectoryName(path) ?? throw new DirectoryNotFoundException(path);
                EnsureFolder(parent);
                if (OperatingSystem.IsWindows()) { Directory.CreateDirectory(path); }
                else { Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
            }
            if (!DiffCommand.IsDirectory(path)) { throw new IOException("Folder is unavailable: " + path); }
        }

        internal static string? Apply(Change item, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            if (item.Disabled != null || item.Source == null) { throw new IOException("This item cannot be synchronized."); }
            if (DiffCommand.IsDirectory(item.Source) != (item.After == null)) { throw new IOException("Source changed type."); }
            if (item.After == null) {
                EnsureFolder(item.Target);
                return null;
            }

            string folder = Path.GetDirectoryName(item.Target)!;
            EnsureFolder(folder);
            string stage = Path.Combine(folder, ".cmon-sync-" + Guid.NewGuid().ToString("N"));
            if (item.Before != null) {
                // A cancelled batch may never reach the results pager. Identify each
                // displaced file on disk without exceeding the component length limit.
                string name = Path.GetFileName(item.Target);
                byte[] bytes = Encoding.UTF8.GetBytes(name);
                if (bytes.Length > 196) {
                    int prefix = char.IsHighSurrogate(name[31]) ? 31 : 32;
                    name = name[..prefix] + "-" + Convert.ToHexString(SHA256.HashData(bytes));
                }
                stage += "-" + name + ".previous";
            }
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) { options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite; }
            bool staged = false;
            long remaining = ReadLimit;
            try {
                DateTime modified = File.GetLastWriteTimeUtc(item.Source);
                using (var output = new FileStream(stage, options)) {
                    staged = true;
                    if (HashFile(item.Source, ref remaining, token, output) != item.After) { throw new IOException("Source changed since comparison."); }
                    output.Flush(true);
                }
                File.SetLastWriteTimeUtc(stage, modified);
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
                    return null;
                }
                if (DiffCommand.IsDirectory(item.Target)) { throw new IOException("Expected a file: " + item.Target); }
                // Stays open until the file is replaced: a writer would keep writing to the old one.
                using var checkedTarget = RegularFile.Open(item.Target, share: FileShare.Read | FileShare.Delete);
                if (HashFile(checkedTarget, ref remaining, token) != item.Before) { throw new IOException("Destination changed since comparison."); }
                string backup = stage;
                if (OperatingSystem.IsWindows()) {
                    backup = stage + ".old";
                    File.Replace(stage, item.Target, backup);
                } else {
                    RegularFile.Exchange(stage, item.Target);
                }
                staged = false;

                // Open writers can keep modifying the old file even after an exchange.
                // Keep its name and report it, even when its last hash matched.
                return backup;
            } finally {
                if (staged) { File.Delete(stage); }
            }
        }
    }
}
