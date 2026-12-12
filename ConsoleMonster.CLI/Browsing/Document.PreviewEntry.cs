using System;
using System.IO;
using System.Threading;
using ConsoleMonster.Interactive;
using ConsoleMonster.Markdown;

namespace ConsoleMonster.CLI.Reader {
    internal sealed partial class Document {
        private Document(string name, string format) : this("-", format, new MarkdownRenderOptions()) { _path = name; }

        // Decode the bounded bytes directly. There is no local source directory for
        // links or images and nothing is extracted to a temporary file.
        internal static void PreviewEntry(string name, byte[] bytes, bool interactive, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            string format = Format(name, "auto", allowStdin: false);
            if (format == "code" && Array.IndexOf(bytes, (byte)0) >= 0) { format = "hex"; }
            var doc = new Document(name, format);
            using var stream = new MemoryStream(bytes, writable: false);
            var view = doc.Decode(stream, interactive);
            if (interactive && (doc.Browse(null, token) ||
                WidgetPager.TryShow(view, name, null, token, null, null, includeShort: true))) { return; }
            Terminal.Write(view);
        }
    }
}
