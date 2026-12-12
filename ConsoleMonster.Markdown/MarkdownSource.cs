using System;
using System.IO;
using System.Text;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Markdown {
    // All descendants keep the first file's root. Only an explicit reader action opens another document.
    internal sealed class MarkdownSource {
        private readonly string _root;
        private readonly string _directory;
        private readonly MarkdownRenderOptions _options;
        private int _imageAttempts;

        internal MarkdownSource(string path, MarkdownRenderOptions options, string? root = null) {
            _directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            _root = root ?? _directory;
            _options = options;
        }

        internal static string Read(string path, int limit) {
            if (limit <= 0) { throw new ArgumentOutOfRangeException(nameof(limit)); }
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length > limit) { throw new InvalidDataException(MarkdownMessages.Get("TooLarge")); }
            // The reported length is only a fast rejection. A growing or virtual file can return more bytes.
            using var data = new MemoryStream();
            byte[] chunk = new byte[16384];
            int count;
            while ((count = stream.Read(chunk, 0, chunk.Length)) > 0) {
                if (data.Length + count > limit) { throw new InvalidDataException(MarkdownMessages.Get("TooLarge")); }
                data.Write(chunk, 0, count);
            }
            data.Position = 0;
            using var reader = new StreamReader(data, Encoding.UTF8, true);
            return reader.ReadToEnd();
        }

        internal MarkdownView? Open(string name) {
            try {
                string? path = Resolve(name);
                if (path == null || !(path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ||
                    path.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase))) { return null; }
                return MarkdownConsole.ParseSource(Read(path, _options.MaxFileBytes), _options, new MarkdownSource(path, _options, _root));
            } catch (Exception exception) when (Unavailable(exception)) { return null; }
        }

        internal IWidget? Image(string name) {
            if (_options.LocalImage == null || _imageAttempts++ >= 16) { return null; }
            try {
                string? path = Resolve(name);
                if (path == null || new FileInfo(path).Length > 8 * 1024 * 1024) { return null; }
                return _options.LocalImage(path);
            } catch (Exception exception) when (Unavailable(exception)) { return null; }
        }

        private static bool Unavailable(Exception error) => error is IOException || error is UnauthorizedAccessException ||
            error is InvalidDataException || error is NotSupportedException || error is ArgumentException ||
            error is FormatException || error is OverflowException;

        private string? Resolve(string name) {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 2048) { return null; }
            string relative = Uri.UnescapeDataString(name).Replace('\\', '/');
            if (relative.StartsWith("/", StringComparison.Ordinal) || relative.IndexOfAny(new[] { ':', '?', '#', '\0' }) >= 0) { return null; }
            string path = Path.GetFullPath(Path.Combine(_directory, relative));
            string prefix = _root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!path.StartsWith(prefix, StringComparison.Ordinal) &&
                (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !SameRoot(path.Substring(0, prefix.Length - 1)))) {
                return null;
            }
            string cursor = _root;
            foreach (string part in path.Substring(prefix.Length).Split(Path.DirectorySeparatorChar)) {
                if (part.Length == 0 || part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal)) { return null; }
                cursor = Path.Combine(cursor, part);
                if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0) { return null; }
            }
            // Use the same spelling we walked, even when the link varied the case of the root.
            return File.Exists(cursor) ? cursor : null;
        }

        private bool SameRoot(string candidate) {
            // Case sensitivity can differ per directory. Each alternate spelling must resolve and
            // have just one matching directory entry, including when a parent differs in case.
            string original = _root;
            while (original != candidate) {
                string? parent = Path.GetDirectoryName(original);
                string? otherParent = Path.GetDirectoryName(candidate);
                if (parent == null || otherParent == null) { return false; }
                string name = Path.GetFileName(original);
                if (name != Path.GetFileName(candidate)) {
                    if (!Directory.Exists(Path.Combine(parent, Path.GetFileName(candidate)))) { return false; }
                    int matches = 0;
                    foreach (string entry in Directory.EnumerateDirectories(parent)) {
                        if (string.Equals(name, Path.GetFileName(entry), StringComparison.OrdinalIgnoreCase)) { matches++; }
                    }
                    if (matches != 1) { return false; }
                }
                original = parent;
                candidate = otherParent;
            }
            return true;
        }
    }
}
