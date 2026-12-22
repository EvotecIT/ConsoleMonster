using System;
using System.IO;
using System.Linq;

namespace ConsoleMonster.FileSystem {
    /// <summary>
    /// Full paths that name one directory entry literally. Windows drops trailing dots and spaces from ordinary paths and
    /// reads names such as <c>aux</c> as devices, so <c>report.</c> would silently mean its neighbour <c>report</c>.
    /// </summary>
    internal static class ExactPath {
        private const string Device = @"\\?\";
        private const string DeviceUnc = @"\\?\UNC\";

        /// <summary>The full path without a trailing separator, with the <c>\\?\</c> prefix only when Windows would change the name without it.</summary>
        internal static string Full(string path) {
            if (!OperatingSystem.IsWindows()) { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)); }
            string plain = Plain(path.Replace('/', '\\'));
            // Volume GUIDs and other device paths have no ordinary spelling.
            if (plain.StartsWith(Device, StringComparison.Ordinal) || plain.StartsWith(@"\\.\", StringComparison.Ordinal)) { return Trim(plain); }
            string root, rest;
            if (Path.IsPathFullyQualified(plain)) {
                root = Path.GetPathRoot(plain)!;
                rest = plain.Substring(root.Length);
            } else {
                // Only the root or drive part is resolved by Windows; the names that follow are kept.
                string drive = Path.GetPathRoot(plain)!;
                root = Path.GetFullPath(drive.Length == 0 ? "." : drive);
                rest = plain.Substring(drive.Length);
            }
            // A device base resolves "." and ".." without touching the names.
            string literal = Path.GetFullPath(@".\" + rest.TrimStart('\\'), Prefixed(root.TrimEnd('\\') + "\\"));
            plain = Trim(Plain(literal));
            return NeedsPrefix(plain) ? Prefixed(plain) : plain;
        }

        /// <summary>An entry inside a folder, by its literal name.</summary>
        internal static string Join(string folder, string name) => Full(Path.Combine(folder, name));

        /// <summary>A relative path with each name changed the way Windows changes it in an ordinary path.</summary>
        internal static string Trimmed(string relative) => string.Join('\\', relative.Split('\\', '/').Select(name =>
            name == "." || name == ".." ? name : Path.GetFileName(Path.GetFullPath(@"C:\" + name))));

        /// <summary>The path as a person writes it, for display and comparison; not for opening files.</summary>
        internal static string Plain(string path) =>
            path.StartsWith(DeviceUnc, StringComparison.OrdinalIgnoreCase) ? @"\\" + path.Substring(DeviceUnc.Length) :
            path.StartsWith(Device, StringComparison.Ordinal) && path.Length > 6 && path[5] == ':' && path[6] == '\\' ? path.Substring(Device.Length) : path;

        /// <summary>Whether the path can only be opened through its <c>\\?\</c> form.</summary>
        internal static bool IsPrefixed(string path) => path.StartsWith(Device, StringComparison.Ordinal);

        private static bool NeedsPrefix(string plain) => !string.Equals(Path.GetFullPath(plain), plain, StringComparison.Ordinal);

        private static string Prefixed(string plain) => plain.StartsWith(@"\\", StringComparison.Ordinal) ? DeviceUnc + plain.Substring(2) : Device + plain;

        private static string Trim(string path) => Path.TrimEndingDirectorySeparator(path);
    }
}
