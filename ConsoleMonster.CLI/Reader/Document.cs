using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Graphics;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Markdown;
using ConsoleMonster.Rendering;
using ConsoleMonster.Sessions;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Reader {
    internal sealed partial class Document {
        private readonly string? _path;
        private readonly string _format;
        private readonly MarkdownRenderOptions _options;

        internal Document(string file, string format, MarkdownRenderOptions options) {
            _path = file == "-" ? null : Path.GetFullPath(file);
            _format = Format(file, format);
            _options = options;
            if (_format is "markdown" or "mermaid") { DiagramRendererProvider.Register(); }
        }

        internal string Title => _path == null ? "stdin" : TextSanitizer.Clean(Path.GetFileName(_path));

        internal static string Format(string file, string format) {
            if (format != "auto") { return format; }
            if (file == "-") { return "markdown"; }
            return Path.GetExtension(file).ToLowerInvariant() switch {
                ".md" or ".markdown" => "markdown",
                ".json" => "json",
                ".jsonl" or ".ndjson" => "jsonl",
                ".xml" => "xml",
                ".csv" => "csv",
                ".tsv" => "tsv",
                ".txt" => "text",
                ".log" => "log",
                ".cast" => "cast",
                ".mermaid" or ".mmd" => "mermaid",
                ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".tif" or ".tiff" or ".ppm" => "image",
                ".bin" or ".dat" or ".dll" or ".exe" => "hex",
                _ => "code"
            };
        }

        internal async Task<IWidget> ReadAsync(CancellationToken token, bool interactive = false) {
            token.ThrowIfCancellationRequested();
            if (_path != null) { return ReadFile(_path, interactive); }
            // Standard input may block even on an async read. Keep Ctrl+C responsive.
            using MemoryStream data = await Task.Run(() => ReadBytes(Console.OpenStandardInput()), token)
                .WaitAsync(token).ConfigureAwait(false);
            return Decode(data, interactive);
        }

        private IWidget ReadFile(string path, bool interactive = false) {
            if (_format == "markdown") { return MarkdownConsole.ParseFile(path, _options); }
            using MemoryStream data = ReadBytes(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete));
            return Decode(data, interactive);
        }

        private MemoryStream ReadBytes(Stream source) {
            using (source) {
                var buffer = new MemoryStream();
                var chunk = new byte[16384];
                int count;
                while ((count = source.Read(chunk, 0, chunk.Length)) > 0) {
                    if (buffer.Length + count > _options.MaxFileBytes) {
                        throw new InvalidDataException("Input exceeds the 4 MiB reader limit.");
                    }
                    buffer.Write(chunk, 0, count);
                }
                buffer.Position = 0;
                return buffer;
            }
        }

        private IWidget Decode(MemoryStream data, bool interactive) {
            if (_format == "image") { return new ReaderViewport(ConsoleImage.FromStream(data, Title), null); }
            if (_format == "hex") { return Code(Hex(data.ToArray()), "text"); }
            using var reader = new StreamReader(data, Encoding.UTF8, true);
            if (_format == "cast") {
                SessionRecording recording = SessionRecording.Read(reader);
                if (interactive) { _playback = new CastPreview(recording); return _playback; }
                return Code(recording.FinalFrame().ToPlainText(), "text");
            }
            string text = reader.ReadToEnd();
            switch (_format) {
                case "markdown": return MarkdownConsole.Parse(text, _options);
                case "mermaid":
                    return Diagram.FenceParser?.Invoke("mermaid", text) is Diagram diagram
                        ? new ReaderViewport(diagram, null)
                        : Code(text, "text");
                case "csv": case "tsv": return TableView(text, _format == "csv" ? ',' : '\t', interactive);
                case "json": case "xml": case "jsonl": case "ndjson": return Structured(text, interactive);
                case "text": case "log": return Code(text, _format);
                default: return Code(text, "auto");
            }
        }

        private CodeView Code(string text, string language) {
            CodeView code = CodeView.For(text, language, _path);
            code.Wrap = true;
            code.MaxLines = int.MaxValue;
            code.LimitDocumentSize = true;
            return code;
        }

        private static string Hex(byte[] data) {
            const int preview = 65536;
            int length = Math.Min(preview, data.Length);
            var result = new StringBuilder();
            for (int offset = 0; offset < length; offset += 16) {
                int count = Math.Min(16, length - offset);
                result.Append(FormattableString.Invariant($"{offset:X8}  "));
                for (int i = 0; i < 16; i++) {
                    result.Append(i < count ? FormattableString.Invariant($"{data[offset + i]:X2} ") : "   ");
                }
                result.Append(" |");
                for (int i = 0; i < count; i++) {
                    byte value = data[offset + i];
                    result.Append(value is >= 32 and <= 126 ? (char)value : '.');
                }
                result.AppendLine("|");
            }
            if (data.Length > length) { result.Append(FormattableString.Invariant($"Showing the first {length} of {data.Length} bytes.")); }
            return result.ToString();
        }

        internal void Watch(WatchOptions options, int? columns, CancellationToken token) {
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
                    current = Constrain(ReadFile(path), columns);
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
