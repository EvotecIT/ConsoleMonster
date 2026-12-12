using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ConsoleMonster.FileSystem {
    public sealed partial class FileOperation {
        // A destructive retry walks only the failed paths. Keep their ancestor directories in
        // the plan so an emptied tree can be removed without including new or skipped siblings.
        private sealed class RetryPaths {
            private readonly Dictionary<string, HashSet<string>> _children = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

            internal void Include(string root, string source) {
                while (source != root) {
                    string parent = Path.GetDirectoryName(source)!;
                    if (!_children.TryGetValue(parent, out HashSet<string>? children)) {
                        _children[parent] = children = new HashSet<string>(StringComparer.Ordinal);
                    }
                    if (!children.Add(source)) { break; }
                    source = parent;
                }
            }

            internal bool IsAncestor(string path) => _children.ContainsKey(path);

            internal IEnumerable<string> Children(string path) =>
                _children.TryGetValue(path, out HashSet<string>? children) ? children : Array.Empty<string>();
        }

        private IEnumerable<string> Children(string path) => _retry?.Children(path) ?? Directory.EnumerateFileSystemEntries(path);

        private sealed partial class Run {
            private bool CheckRetrySource(string path, string? target, bool folder) {
                if (_operation._retry!.IsAncestor(path)) {
                    if (folder) { return true; }
                    Fail(path, target, FileOperationErrorKind.Other, "A parent of a failed item is no longer a directory.", null);
                    return false;
                }
                // If the original operation failed on the directory itself, we have no list of
                // children to authorize. An explicit new operation is required for a nonempty tree.
                try {
                    if (!folder || !Directory.EnumerateFileSystemEntries(path).Any()) { return true; }
                    Fail(path, target, FileOperationErrorKind.Other, "Retry cannot include unlisted files. Start a new operation for this folder.", null);
                } catch (Exception error) when (IsFileError(error)) {
                    Fail(path, target, error);
                }
                return false;
            }

            private bool RemoveEmptyFolder(string path) {
                if (_operation._retry != null && Directory.EnumerateFileSystemEntries(path).Any()) {
                    Pass();
                    return false;
                }
                Directory.Delete(path, false);
                return true;
            }
        }
    }
}
