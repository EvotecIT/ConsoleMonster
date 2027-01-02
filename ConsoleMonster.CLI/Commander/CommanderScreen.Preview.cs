using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using ConsoleMonster.Canvas;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Apps.Commander {
    internal sealed partial class CommanderScreen {
        private bool _preview;
        private PanelEntry? _previewEntry;
        private Task<string>? _reading;
        private string _previewText = "";

        private void TogglePreview() {
            _preview = !_preview;
            _previewEntry = null;
            _previewText = "";
            _status = _preview ? "Quick preview   Ctrl+P restores both panels   F3 full viewer" : "Two panels";
        }

        // At most one read is outstanding, even while the cursor is moving quickly.
        private void PumpPreview(AppState state) {
            if (_reading is { IsCompleted: true }) {
                _previewText = _reading.GetAwaiter().GetResult();
                state["preview"] = _reading;
                _reading = null;
            }
            if (!_preview || _reading != null || ReferenceEquals(_previewEntry, _model.Active.Current)) { return; }
            _previewEntry = _model.Active.Current;
            _previewText = "";
            if (_previewEntry is { IsFolder: false, IsLink: false } entry) {
                _reading = Task.Run(() => Preview(entry.FullPath));
            }
        }

        private static string Preview(string path) {
            try {
                using var file = RegularFile.Open(path);
                byte[] bytes = new byte[8192];
                int length = file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
                if (length == 0) { return "Empty file"; }
                if (Array.IndexOf(bytes, (byte)0, 0, length) >= 0) { return "Binary data   F3 to view"; }
                return TextSanitizer.Clean(Encoding.UTF8.GetString(bytes, 0, length).TrimStart('\ufeff')
                    .Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    "), preserveLineBreaks: true);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
                return TextSanitizer.Clean(ex.Message);
            }
        }

        private void DrawPreview(Region area, RenderContext context) {
            var entry = _model.Active.Current;
            string content = entry == null ? "No selection" : entry.IsLink ? "Link   preview skipped" :
                entry.IsFolder ? "Folder   Enter to open" :
                !ReferenceEquals(_previewEntry, entry) || _reading != null ? "Reading..." : _previewText;
            new Panel(TextBlock.Plain(content), "Quick preview") {
                Caption = Markup.Escape(TextSanitizer.Clean(entry?.Name)), BorderRole = ThemeToken.Border
            }.Render(area, context);
        }
    }
}
