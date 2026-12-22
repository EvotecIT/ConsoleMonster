using System;
using System.IO;
using System.Text;

namespace ConsoleMonster.CLI.Editing {
    // All text in the editor uses LF. Keep the original bytes for an exact conflict check,
    // even when an outside writer preserves the file size and timestamp.
    internal sealed class EditFile {
        internal const int Limit = 256 * 1024;
        private static readonly Encoding[] Encodings = {
            new UTF32Encoding(false, true, true), new UTF32Encoding(true, true, true),
            new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true),
            new UTF8Encoding(true, true)
        };
        private readonly string _path;
        private readonly Encoding _encoding;
        private readonly string _newline;
        private byte[]? _original;
        internal string Text { get; private set; }
        internal string Name => Path.GetFileName(_path);
        internal bool IsNew => _original == null;

        internal EditFile(string path) {
            _path = Path.GetFullPath(path);
            _original = Read(_path);
            ReadOnlySpan<byte> bytes = _original;
            _encoding = new UTF8Encoding(false, true);
            foreach (Encoding encoding in Encodings) {
                if (!bytes.StartsWith(encoding.Preamble)) { continue; }
                _encoding = encoding;
                bytes = bytes.Slice(encoding.Preamble.Length);
                break;
            }
            string text;
            try { text = _encoding.GetString(bytes); }
            catch (DecoderFallbackException ex) { throw new InvalidDataException("Use UTF-8 or BOM-marked UTF-16/32 text.", ex); }
            foreach (char ch in text) {
                if (char.IsControl(ch) && ch != '\n' && ch != '\r' && ch != '\t') {
                    throw new InvalidDataException("Cannot edit binary files or text with control characters.");
                }
            }

            int first = text.AsSpan().IndexOfAny('\r', '\n');
            _newline = first < 0 ? Environment.NewLine : text[first] == '\n' ? "\n"
                : first + 1 < text.Length && text[first + 1] == '\n' ? "\r\n" : "\r";
            Text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            if (Text.Replace("\n", _newline) != text) {
                throw new InvalidDataException("Cannot edit a file with mixed line endings without changing them.");
            }
        }

        private static byte[]? Read(string path) {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path); }
            catch (FileNotFoundException) { return null; }
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) != 0) {
                throw new IOException("Choose a regular file, not a directory, device or link.");
            }
            if ((attributes & FileAttributes.ReadOnly) != 0) { throw new IOException("The file is read-only."); }
            // An active writer must block the save: replacing the file would strand what it writes next.
            using var stream = RegularFile.Open(path, share: FileShare.Read | FileShare.Delete);
            if (stream.Length > Limit) { throw new InvalidDataException("The editor accepts files up to 256 KiB."); }
            var bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) { throw new IOException("File changed while reading."); }
            return bytes;
        }

        private void VerifyOriginal(byte[] expected) {
            byte[]? current = Read(_path);
            if (current == null || !current.AsSpan().SequenceEqual(expected)) {
                throw new IOException("File changed outside cmon. Save cancelled.");
            }
        }

        // A returned warning means publication succeeded but the backup needs attention.
        // A thrown error means the editor must keep the original baseline and dirty state.
        internal string? Save(string text) {
            if (_original != null && text == Text) {
                VerifyOriginal(_original);
                return null;
            }
            string native = text.Replace("\n", _newline);
            int length = _encoding.Preamble.Length + _encoding.GetByteCount(native);
            if (length > Limit) { throw new InvalidDataException("Save exceeds the 256 KiB editor limit."); }
            var bytes = new byte[length];
            _encoding.Preamble.CopyTo(bytes);
            _encoding.GetBytes(native.AsSpan(), bytes.AsSpan(_encoding.Preamble.Length));

            string stage = Path.Combine(Path.GetDirectoryName(_path)!, ".cmon-" + Guid.NewGuid().ToString("N"));
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) { options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite; }
            bool staged = false;
            byte[]? previous = _original;
            string backup = stage + ".previous";
            try {
                using (var stream = new FileStream(stage, options)) {
                    staged = true;
                    stream.Write(bytes);
                    stream.Flush(true);
                }
                if (previous == null) {
                    // Create only. Another program might have saved this name since we opened it.
                    File.Move(stage, _path);
                } else {
                    if (!OperatingSystem.IsWindows()) {
                        UnixFileMode mode = File.GetUnixFileMode(_path);
                        if ((mode & (UnixFileMode.SetUser | UnixFileMode.SetGroup)) != 0) {
                            throw new IOException("Cannot replace files with special permission bits.");
                        }
                        File.SetUnixFileMode(stage, mode);
                    }
                    VerifyOriginal(previous);
                    // Replace in the same directory. Keep a concurrent writer's version
                    // if it arrived between the last check and the atomic replacement.
                    if (OperatingSystem.IsWindows()) {
                        File.Replace(stage, _path, backup);
                    } else {
                        RegularFile.Exchange(stage, _path);
                        backup = stage;
                    }
                }
                staged = false;
                Text = text;
                _original = bytes;
            } finally {
                if (staged) { File.Delete(stage); }
            }
            return previous == null ? null : CheckBackup(backup, previous);
        }

        internal static string? CheckBackup(string backup, byte[] previous) {
            try {
                byte[]? replaced = Read(backup);
                if (replaced == null) { return "Saved. The backup disappeared before verification: " + backup; }
                if (!replaced.AsSpan().SequenceEqual(previous)) {
                    return "Saved. A concurrent edit was retained at " + backup;
                }
                File.Delete(backup);
                return null;
            } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) {
                return "Saved. Check the backup at " + backup + Environment.NewLine + ex.Message;
            }
        }
    }
}
