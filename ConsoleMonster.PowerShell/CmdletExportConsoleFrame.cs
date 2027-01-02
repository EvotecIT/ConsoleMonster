using System.Collections.Generic;
using System.IO;
using System.Management.Automation;
using System.Text;
using ConsoleMonster.Export;
using ConsoleMonster.Layout;
using ConsoleMonster.PowerShell.Display;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>Exports a widget, a rendered frame or a live-session snapshot to PNG, HTML, SVG, Markdown or text.</summary>
    /// <remarks><para>Pipe any New-Console* widget (or New-ConsoleTable) and get a self-contained HTML page (inline CSS, selectable text, a dark and a light rendering that follow the viewer's prefers-color-scheme), an SVG image (box, block and braille characters drawn as shapes, selectable text, no external assets) or plain text. Cell geometry is kept exactly. OSC 8 links become links (web and mail links only; javascript: and other schemes are dropped). Markdown uses the bundled ConsoleMonster.Markdown add-on lazily: tables, records and trees retain their semantics; FencedText preserves the terminal layout. Other objects use their registered module view when available and otherwise use the automatic view. Several widgets are stacked. Without -Path the document is written to the pipeline.</para></remarks>
    /// <example>
    /// <para>Export a table as an HTML page</para>
    /// <code>Get-Process | Select-Object -First 8 Name, Id | New-ConsoleTable | Export-ConsoleFrame -Format Html</code>
    /// </example>
    /// <example>
    /// <para>Export an SVG with a dark window frame</para>
    /// <code>
    /// $frameOptions = @{
    ///     Format = 'Svg'
    ///     Width = 120
    ///     Height = 36
    ///     Theme = 'Dark'
    ///     Title = 'Nightly run'
    ///     ChromeStyle = 'MacOS'
    /// }
    /// New-ConsoleText -Text 'Nightly run' | Export-ConsoleFrame @frameOptions</code>
    /// </example>
    [Cmdlet(VerbsData.Export, "ConsoleFrame", SupportsShouldProcess = true, HelpUri = "https://consolemonster.dev/powershell/commands/export-consoleframe/")]
    [OutputType(typeof(string), typeof(byte[]), typeof(FileInfo))]
    public sealed class CmdletExportConsoleFrame : PSCmdlet {
        private readonly List<object> _items = new List<object>();

        /// <summary><para type="description">A widget, a rendered frame (CellBuffer), a live session, text, or objects to show as a table.</para></summary>
        [Parameter(Mandatory = true, ValueFromPipeline = true, Position = 0)]
        [AllowNull]
        public object? InputObject { get; set; }

        /// <summary><para type="description">The format: Png, Html, Svg, Markdown (semantic tables, records and trees), FencedText (a preformatted block) or Text (default: from the -Path extension, where .md and .markdown give Markdown and an unknown one gives Text; Html without -Path).</para></summary>
        [Parameter]
        [ValidateSet("Html", "Svg", "Text", "Markdown", "FencedText", "Png")]
        public string? Format { get; set; }

        /// <summary><para type="description">The file to write (binary PNG, or UTF-8 text without a byte order mark). Without it PNG bytes or the text document go to the pipeline.</para></summary>
        [Parameter(Position = 1)]
        public string? Path { get; set; }

        /// <summary><para type="description">Width in cells for widgets (default 0: terminal width, falling back to 100, and wider when a table has more columns than fit).</para></summary>
        [Parameter]
        [ValidateRange(0, 1000)]
        [PSDefaultValue(Help = "0")]
        public int Width { get; set; }

        /// <summary><para type="description">Height in cells for widgets (default: as tall as the widget measures).</para></summary>
        [Parameter]
        [ValidateRange(0, 1000)]
        [PSDefaultValue(Help = "0")]
        public int Height { get; set; }

        /// <summary><para type="description">Split a single code view into pages of at most this many source lines. Page breaks try to keep source blocks together. Multiple files get numbered suffixes. A receipt beside the export lets a later export of the same view to this path remove obsolete, unedited pages. Without Path each page goes to the pipeline.</para></summary>
        [Parameter, ValidateRange(1, 2000)]
        public int? LinesPerPage { get; set; }

        /// <summary><para type="description">Show themed scope or indentation guides in a single code view.</para></summary>
        [Parameter]
        public SwitchParameter IndentationGuides { get; set; }

        /// <summary><para type="description">Omit the recoverable source normally embedded in an SVG code export.</para></summary>
        [Parameter]
        public SwitchParameter NoCodeSource { get; set; }

        /// <summary><para type="description">Auto (both HTML renderings), Dark, Light, HighContrast, or Current: the theme in use on the background it is made for. Without -Theme, Current is used when a theme was chosen (Set-ConsoleTheme, Set-ConsoleSetting Theme, CONSOLEMONSTER_THEME or the settings file), so the export looks like your terminal; otherwise Auto. Raster Auto uses Dark.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "Auto")]
        public ExportTheme Theme { get; set; } = ExportTheme.Auto;

        /// <summary><para type="description">The page title and, with a ChromeStyle other than None, the title bar text.</para></summary>
        [Parameter]
        public string? Title { get; set; }

        /// <summary><para type="description">None (default), MacOS, Windows or Linux. Choose a window style to show chrome; None hides it.</para></summary>
        [Parameter]
        [PSDefaultValue(Value = WindowChromeStyle.None, Help = "None")]
        public WindowChromeStyle ChromeStyle { get; set; } = WindowChromeStyle.None;

        /// <summary><para type="description">Natural-size font in pixels (default 14). Slide presets fit automatically, up to 72 pixels.</para></summary>
        [Parameter]
        [ValidateRange(4, 96)]
        [PSDefaultValue(Help = "14")]
        public double FontSize { get; set; } = 14;

        /// <summary><para type="description">With -Path, stops with an error instead of replacing a file that exists.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoClobber { get; set; }

        /// <summary><para type="description">With -Path, also writes the file to the pipeline.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter PassThru { get; set; }

        /// <summary><para type="description">Graphics canvas: Docs, Slide16x9, Slide4x3 or Social.</para></summary>
        [Parameter, ValidateSet("Docs", "Slide16x9", "Slide4x3", "Social")]
        [PSDefaultValue(Help = "Docs")]
        public string Preset { get; set; } = "Docs";

        /// <summary><para type="description">Slide fitting: Content trims unused rows and columns with two trailing columns of padding; Terminal keeps the complete grid. Animations use one stable size throughout the clip.</para></summary>
        [Parameter, ValidateSet("Content", "Terminal")] [PSDefaultValue(Help = "Content")]
        public string Fit { get; set; } = "Content";
        /// <summary><para type="description">Slide background: Theme (default), Solid or Gradient.</para></summary>
        [Parameter, ValidateSet("Theme", "Solid", "Gradient")] [PSDefaultValue(Help = "Theme")]
        public string Background { get; set; } = "Theme";
        /// <summary><para type="description">Solid background or gradient start as #RGB or #RRGGBB.</para></summary>
        [Parameter] public string? BackgroundColor { get; set; }
        /// <summary><para type="description">Gradient end as #RGB or #RRGGBB; omitted uses the theme background.</para></summary>
        [Parameter] public string? BackgroundEndColor { get; set; }

        /// <summary><para type="description">Installed raster font; omitted uses embedded JetBrains Mono.</para></summary>
        [Parameter] public string? FontFamily { get; set; }

        /// <summary><para type="description">Maximum raster font size in pixels; default 72.</para></summary>
        [Parameter, ValidateRange(0.01, 4096)] [PSDefaultValue(Help = "72")]
        public double MaxFontSize { get; set; } = 72;
        /// <summary><para type="description">Additional raster font-family fallbacks, in preferred order.</para></summary>
        [Parameter] public string[]? FontFallbacks { get; set; }

        /// <inheritdoc />
        protected override void ProcessRecord() {
            if (InputObject != null) {
                _items.Add(InputObject);
            }
        }

        /// <inheritdoc />
        protected override void EndProcessing() {
            if (_items.Count == 0) {
                return;
            }
            if (Path != null && string.Equals(System.IO.Path.GetExtension(Path), ".mp4", System.StringComparison.OrdinalIgnoreCase)) {
                throw new System.ArgumentException("MP4 export isn't available yet; use GIF for slides (see https://consolemonster.dev/docs/talks-and-demos/).");
            }
            if (Path != null && ConsoleExporter.FormatFor(Path) == OutputFormat.Asciicast) {
                throw new PSArgumentException("Asciicast is a recording format. Use Export-ConsoleRecording for .cast files.");
            }
            string? requested = Format ?? (Path == null ? null : System.IO.Path.GetExtension(Path).TrimStart('.'));
            bool graphics = string.Equals(requested, "Png", System.StringComparison.OrdinalIgnoreCase);
            string format = graphics ? "Svg" : PSOutputExport.FormatFor(Format, Path);
            ExportOptions options = new ExportOptions {
                Width = Width,
                Height = Height,
                Theme = MyInvocation.BoundParameters.ContainsKey(nameof(Theme)) || !Terminal.HasChosenTheme ? Theme : ExportTheme.Current,
                Title = Title,
                WindowChrome = ChromeStyle != WindowChromeStyle.None, ChromeStyle = ChromeStyle,
                FontSize = FontSize, IncludeCodeSource = !NoCodeSource.IsPresent
            };
            string? path = Path == null ? null : SessionState.Path.GetUnresolvedProviderPathFromPSPath(Path);
            if (path != null) {
                KeepExisting(path);
                if (!ShouldProcess(path, "Export frame")) { return; }
            }
            object? single = _items.Count == 1 ? PSText.Unwrap(_items[0]) : null;
            CultureScope? culture = single as CultureScope;
            CodeView? code = (culture?.Child ?? single) as CodeView;
            if (LinesPerPage.HasValue && code == null) {
                throw new PSArgumentException("LinesPerPage requires one Code view from Show-Console -View Code -AsWidget.");
            }
            if (IndentationGuides.IsPresent) {
                if (code == null) { throw new PSArgumentException("IndentationGuides requires a single Code view."); }
                code = code.Copy(indentationGuides: true, title: code.Title);
            }
            if (code != null && code.Highlighter?.Name == "powershell" && (code.IndentationGuides || LinesPerPage.HasValue)) {
                string source = code.AnalysisSource;
                code.AnalyzeStructure(() => PowerShellCodeStructure.Analyze(source));
            }
            if (code != null && (LinesPerPage.HasValue || (path != null && PagedFrameFiles.HasReceipt(path)))) {
                IReadOnlyList<CodeView> pages = LinesPerPage.HasValue ? code.Paginate(LinesPerPage.Value) : new[] { code };
                var published = new List<FileInfo>();
                using (var files = path == null ? null : new PagedFrameFiles(path, pages.Count)) {
                    for (int i = 1; files != null && pages.Count > 1 && i <= pages.Count; i++) { KeepExisting(files.Page(i)); }
                    for (int i = 0; i < pages.Count; i++) {
                        IWidget widget = culture == null ? pages[i] : new CultureScope(pages[i], culture.Culture);
                        var items = new object[] { widget };
                        if (files == null) { Export(items, null, format, graphics, options); }
                        else {
                            string output = files.WritePage(i, staging => Export(items, staging, format, graphics, options, emitFile: false));
                            if (PassThru.IsPresent) { published.Add(new FileInfo(output)); }
                        }
                    }
                    files?.Complete();
                }
                foreach (FileInfo file in published) { WriteObject(file); }
            } else if (IndentationGuides.IsPresent && code != null) {
                Export(new object[] { culture == null ? code : new CultureScope(code, culture.Culture) }, path, format, graphics, options);
            } else {
                Export(_items, path, format, graphics, options);
            }
        }

        private void KeepExisting(string path) {
            if (!NoClobber.IsPresent || !File.Exists(path)) { return; }
            ThrowTerminatingError(new ErrorRecord(new IOException("The file '" + path + "' already exists. Choose another -Path, or leave out -NoClobber to replace it."),
                "NoClobber", ErrorCategory.ResourceExists, path));
        }

        private void Export(IReadOnlyList<object> items, string? target, string format, bool graphics, ExportOptions options, bool emitFile = true) {
            if (graphics) {
                object result = GraphicsExportBridge.Frame(items, target, Preset, FontFamily, Fit, Background, BackgroundColor, BackgroundEndColor, options, this, MaxFontSize, FontFallbacks);
                if (target == null || (emitFile && PassThru.IsPresent)) { WriteObject(result, false); }
                return;
            }
            string document = PSOutputExport.Document(items, format, options, this);
            if (target == null) {
                WriteObject(document);
                return;
            }
            File.WriteAllText(target, document, new UTF8Encoding(false));
            if (emitFile && PassThru.IsPresent) {
                WriteObject(new FileInfo(target));
            }
        }

    }
}
