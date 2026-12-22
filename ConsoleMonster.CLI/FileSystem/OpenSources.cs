using System;
using System.Collections.Generic;
using System.IO;

namespace ConsoleMonster.FileSystem {
    /// <summary>
    /// The sources read by one move, and folder streams checked at the destination, kept open until the source has been deleted. On Windows nobody can write to them in between.
    /// </summary>
    internal sealed class OpenSources : IDisposable {
        private readonly List<FileStream> _streams = new List<FileStream>();

        internal FileStream Open(string path, FileShare share, int bufferSize = 4096, bool async = false) {
            FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, share, bufferSize, async);
            _streams.Add(stream);
            return stream;
        }

        /// <inheritdoc/>
        public void Dispose() {
            foreach (FileStream stream in _streams) { stream.Dispose(); }
            _streams.Clear();
        }
    }
}
