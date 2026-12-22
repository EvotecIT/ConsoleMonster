using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ConsoleMonster.FileSystem {
    public sealed partial class FileOperation {
        private sealed partial class Run {
            private static void CreateCopyDirectory(string source, string target, bool created) {
                if (!created || Windows) { Directory.CreateDirectory(target); return; }
                // Populate inside a private directory, even when the source is read-only or the
                // process umask would expose its contents. Apply the exact source mode afterwards.
                Directory.CreateDirectory(target, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            private static void FinishCopyDirectory(string source, string target) {
                if (Windows) { return; }
                File.SetUnixFileMode(target, File.GetUnixFileMode(source));
            }
        }
    }
}
