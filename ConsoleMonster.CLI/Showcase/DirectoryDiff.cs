using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ConsoleMonster.FileSystem;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Showcase {
    // Compare relative names ordinally on every platform, including case-only changes and empty folders.
    internal static class DirectoryDiff {
        internal sealed record Entry(string Path, bool Directory, string? Link);

        internal static (IWidget View, bool Changed) Compare(string left, string right, CancellationToken token) {
            var before = Scan(left, token);
            var after = Scan(right, token);
            var changes = new Rows();
            int added = 0, removed = 0, changed = 0;
            long remaining = 64 * 1024 * 1024;
            byte[] first = new byte[32768], second = new byte[32768];
            foreach (string key in before.Keys.Union(after.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)) {
                token.ThrowIfCancellationRequested();
                before.TryGetValue(key, out Entry? a);
                after.TryGetValue(key, out Entry? b);
                string name = (a ?? b!) switch {
                    { Link: not null } => key + " (link)",
                    { Directory: true } => key + "/",
                    _ => key
                };
                if (a == null) {
                    added++;
                    changes.Add(new TextBlock("+ Added    " + name) { Role = ThemeToken.Pass });
                } else if (b == null) {
                    removed++;
                    changes.Add(new TextBlock("- Removed  " + name) { Role = ThemeToken.Fail });
                } else if (a.Directory != b.Directory || a.Link != b.Link ||
                    (!a.Directory && a.Link == null && !EqualFiles(a.Path, b.Path))) {
                    changed++;
                    changes.Add(new TextBlock("~ Changed  " + name) { Role = ThemeToken.Warn });
                }
            }

            var result = new Rows(
                new TextBlock(left + " -> " + right) { Role = ThemeToken.Header },
                new TextBlock($"{added} added, {removed} removed, {changed} changed"),
                changes);
            return (result, added + removed + changed != 0);

            bool EqualFiles(string pathA, string pathB) {
                // Check the paths again after enumeration. Links are compared by their stored targets only.
                if (DiffCommand.IsDirectory(pathA) || DiffCommand.IsDirectory(pathB)) {
                    throw new IOException("An entry changed type during comparison.");
                }
                long length = new FileInfo(pathA).Length;
                if (length != new FileInfo(pathB).Length) { return false; }
                if (length > remaining / 2) {
                    throw new InvalidDataException("Directory comparison exceeds the 64 MiB combined read limit.");
                }
                using var original = RegularFile.Open(pathA);
                using var updated = RegularFile.Open(pathB);
                while (length > 0) {
                    token.ThrowIfCancellationRequested();
                    int chunk = (int)Math.Min(first.Length, length);
                    original.ReadExactly(first.AsSpan(0, chunk));
                    updated.ReadExactly(second.AsSpan(0, chunk));
                    remaining -= 2L * chunk;
                    if (!first.AsSpan(0, chunk).SequenceEqual(second.AsSpan(0, chunk))) { return false; }
                    length -= chunk;
                }
                if (original.ReadByte() != -1 || updated.ReadByte() != -1) {
                    throw new IOException("File changed during directory comparison.");
                }
                return true;
            }
        }

        internal static Dictionary<string, Entry> Scan(string root, CancellationToken token, StringComparer? comparer = null) {
            var entries = new Dictionary<string, Entry>(comparer ?? StringComparer.Ordinal);
            var folders = new Stack<(DirectoryInfo Folder, string Prefix, int Depth)>();
            folders.Push((new DirectoryInfo(root), "", 0));
            while (folders.Count != 0) {
                (DirectoryInfo folder, string prefix, int depth) = folders.Pop();
                if (depth > 32) { throw new InvalidDataException("Directory comparison exceeds 32 subdirectory levels."); }
                if (!DiffCommand.IsDirectory(folder.FullName)) { throw new IOException("Expected a directory: " + folder.FullName); }
                foreach (FileSystemInfo item in folder.EnumerateFileSystemInfos()) {
                    token.ThrowIfCancellationRequested();
                    if (entries.Count >= 2048) { throw new InvalidDataException("Directory comparison exceeds 2048 entries per tree."); }
                    // Keep names as they are on disk. Windows path rules would read "report." as "report".
                    string name = prefix + item.Name;
                    string path = ExactPath.Full(item.FullName);
                    bool directory = (item.Attributes & FileAttributes.Directory) != 0;
                    string? link = null;
                    if ((item.Attributes & FileAttributes.ReparsePoint) != 0) {
                        link = item.LinkTarget ?? throw new IOException("Unsupported reparse point: " + name);
                    } else if (directory) {
                        folders.Push((new DirectoryInfo(path), name + "/", depth + 1));
                    }
                    if (!entries.TryAdd(name, new Entry(path, directory, link))) {
                        throw new IOException("Ambiguous directory entry: " + name);
                    }
                }
            }
            return entries;
        }
    }
}
