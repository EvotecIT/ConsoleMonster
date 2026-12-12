using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;

namespace ConsoleMonster.CLI.Browsing {
    internal sealed class ZipSource : IBrowseSource {
        private readonly ZipArchive _archive;
        private readonly Dictionary<string, Dictionary<string, BrowseEntry>> _folders = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ZipArchiveEntry> _files = new(StringComparer.Ordinal);

        internal ZipSource(string path, CancellationToken token) {
            var stream = ZipDirectory.Snapshot(path, token);
            try {
                _archive = new ZipArchive(stream, ZipArchiveMode.Read);
                _folders.Add("", new(StringComparer.Ordinal));
                int total = 0;
                foreach (ZipArchiveEntry item in _archive.Entries) {
                    token.ThrowIfCancellationRequested();
                    if (++total > BrowseEntry.EntryLimit) { throw new InvalidDataException("ZIP exceeds 10000 entries."); }
                    string[] parts = BrowseEntry.Components(item.FullName);
                    string folder = "";
                    for (int i = 0; i < parts.Length; i++) {
                        string name = parts[i];
                        bool directory = i < parts.Length - 1 || item.FullName.EndsWith('/');
                        var children = _folders[folder];
                        string key = folder.Length == 0 ? name : folder + "/" + name;
                        if (children.TryGetValue(name, out var existing)) {
                            if (!directory || !existing.Directory) { throw new InvalidDataException("Ambiguous ZIP entry: " + key); }
                        } else {
                            if (_files.Count + _folders.Count > BrowseEntry.EntryLimit) {
                                throw new InvalidDataException("ZIP exceeds 10000 entries including implicit folders.");
                            }
                            children.Add(name, new BrowseEntry(name, directory));
                            if (directory) { _folders.Add(key, new(StringComparer.Ordinal)); }
                            else { _files.Add(key, item); }
                        }
                        folder = key;
                    }
                }
            } catch {
                stream.Dispose();
                throw;
            }
        }

        public IReadOnlyCollection<BrowseEntry> List(string folder, CancellationToken token) => _folders[folder].Values;

        public byte[] Read(string path, CancellationToken token) {
            var entry = _files[path];
            if (entry.Length > BrowseEntry.FileLimit) { throw new InvalidDataException("Preview exceeds 4 MiB."); }
            using var input = entry.Open();
            byte[] data = new byte[(int)entry.Length];
            for (int offset = 0; offset < data.Length;) {
                token.ThrowIfCancellationRequested();
                int count = input.Read(data, offset, Math.Min(32768, data.Length - offset));
                if (count == 0) { throw new InvalidDataException("Truncated ZIP entry."); }
                offset += count;
            }
            if (input.ReadByte() != -1) { throw new InvalidDataException("ZIP entry size mismatch."); }
            return data;
        }

        public void Dispose() => _archive.Dispose();
    }
}
