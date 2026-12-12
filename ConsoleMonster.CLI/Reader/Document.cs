using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Graphics;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Markdown;
using ConsoleMonster.Views;

namespace ConsoleMonster.CLI.Reader {
    internal sealed class Document {
        private readonly string? _path;
        private readonly string _format;
        private readonly MarkdownRenderOptions _options;

        internal Document(string file, string format, MarkdownRenderOptions options) {
            _path = file == "-" ? null : Path.GetFullPath(file);
            _format = Format(file, format);
            _options = options;
            if (_format == "markdown") { DiagramRendererProvider.Register(); }
        }

        internal string Title => _path == null ? "stdin" : Path.GetFileName(_path);

        internal static string Format(string file, string format) {
            if (format != "auto") { return format; }
            if (file == "-") { return "markdown"; }
            return Path.GetExtension(file).ToLowerInvariant() switch {
                ".md" or ".markdown" => "markdown",
                ".json" => "json",
                _ => "code"
            };
        }

        internal async Task<IWidget> ReadAsync(CancellationToken token) {
            token.ThrowIfCancellationRequested();
            if (_path != null) { return ReadFile(_path); }
            // Some standard input handles only offer blocking reads. Leave the main thread able to honour Ctrl+C.
            string text = await Task.Run(() => ReadText(Console.OpenStandardInput()), token).WaitAsync(token);
            return _format == "markdown" ? MarkdownConsole.Parse(text, _options) : Code(text);
        }

        private IWidget ReadFile(string path) {
            if (_format == "markdown") { return MarkdownConsole.ParseFile(path, _options); }
            return Code(ReadText(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)));
        }

        private IWidget Code(string text) {
            var code = ConsoleView.BuildCode(new object[] { text }, new ConsoleViewOptions {
                View = _format == "json" ? ConsoleViewKind.Json : ConsoleViewKind.Code,
                Path = _path, NoTitle = true, Wrap = true, MaxLines = int.MaxValue
            });
            code.LimitDocumentSize = true;
            return code;
        }

        private string ReadText(Stream source) {
            using (source)
            using (var buffer = new MemoryStream()) {
                var chunk = new byte[16384];
                int count;
                while ((count = source.Read(chunk, 0, chunk.Length)) > 0) {
                    if (buffer.Length + count > _options.MaxFileBytes) {
                        throw new InvalidDataException("Input exceeds the 4 MiB reader limit.");
                    }
                    buffer.Write(chunk, 0, count);
                }
                buffer.Position = 0;
                using var reader = new StreamReader(buffer, Encoding.UTF8, true);
                return reader.ReadToEnd();
            }
        }

        internal void Watch(WatchOptions options, CancellationToken token) {
            string path = _path ?? throw new InvalidOperationException("Watching requires a file.");
            // Reopen the path after editor saves, including replacement by rename. Also poll metadata
            // in case the underlying file system loses a notification.
            using var watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!) {
                Filter = Path.GetFileName(path),
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName
            };
            int dirty = 1;
            void Invalidate(object sender, FileSystemEventArgs args) => Interlocked.Exchange(ref dirty, 1);
            watcher.Changed += Invalidate;
            watcher.Created += Invalidate;
            watcher.Deleted += Invalidate;
            watcher.Renamed += Invalidate;
            watcher.Error += (_, _) => Interlocked.Exchange(ref dirty, 1);
            watcher.EnableRaisingEvents = true;

            var file = new FileInfo(path);
            (DateTime, long) previous = default;
            IWidget? current = null;
            IWidget Refresh(int iteration) {
                token.ThrowIfCancellationRequested();
                bool changed = Interlocked.Exchange(ref dirty, 0) != 0;
                file.Refresh();
                var stamp = (file.LastWriteTimeUtc, file.Length);
                if (current == null || changed || stamp != previous) {
                    current = null; // A transient read error is retried on the next tick.
                    current = ReadFile(path);
                    previous = stamp;
                }
                return current;
            }

            // Initial failures use the command's ordinary diagnostic and exit code.
            Refresh(0);
            ConsoleWatch.Run(Refresh, options, token);
        }
    }
}
