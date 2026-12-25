using System;
using System.IO;
using System.Text;

namespace ConsoleMonster.Serialization {
    /// <summary>Replaces a text file in one step.</summary>
    internal static class AtomicFile {
        /// <summary>
        /// Writes UTF-8 text without a byte order mark beside the target and moves it into place: a reader never sees half a
        /// file, a crash leaves the old one, and a link at the target is replaced rather than written through.
        /// </summary>
        /// <param name="path">The file. Its folder must exist.</param>
        /// <param name="text">The whole content.</param>
        internal static void WriteAllText(string path, string text) {
            string full = Path.GetFullPath(path);
            string temporary = Path.Combine(Path.GetDirectoryName(full)!, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try {
                File.WriteAllText(temporary, text, new UTF8Encoding(false));
#if NET
                File.Move(temporary, full, overwrite: true);
#else
                if (!File.Exists(full)) {
                    File.Move(temporary, full);
                } else if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) {
                    // A link is removed, not followed; the file it pointed to stays as it was.
                    File.Delete(full);
                    File.Move(temporary, full);
                } else {
                    // Replaces the existing document in one step, so a stop part-way leaves the old one.
                    File.Replace(temporary, full, null);
                }
#endif
            } finally {
                if (File.Exists(temporary)) { File.Delete(temporary); }
            }
        }
    }
}
