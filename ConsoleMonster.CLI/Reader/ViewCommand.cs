using System;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Commands;
using ConsoleMonster.Graphics;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using System.Linq;
using ConsoleMonster.Markdown;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Reader {
    internal static class ViewCommand {
        internal static Command Create() {
            var file = new Argument<string>("file") { Description = "A path or - for standard input." };
            var format = new Option<string>("--format") {
                Description = "Detect the format by extension. Stdin defaults to Markdown.",
                DefaultValue = "auto"
            }.AcceptOnly("auto", "markdown", "code", "json", "jsonl", "ndjson", "xml", "csv", "tsv", "log", "text", "hex", "image", "mermaid", "cast");
            var toc = new Option<bool>("--toc") { Description = "Include a table of contents before the Markdown document." };
            var images = new Option<bool>("--images") { Description = "Render supported local images in Markdown files." };
            var theme = new Option<string>("--theme") { Description = "A theme for this document, such as dark, light or high-contrast. 'cmon theme' lists them.", DefaultValue = "auto" }
                .Validate(value => ConsoleSettings.Get("Theme").Values.Contains(Theme.BuiltInName(value) ?? value, StringComparer.OrdinalIgnoreCase)
                    ? null : "There is no theme named '" + value + "'. 'cmon theme' lists them.");
            var width = new Option<int>("--width") { Description = "Wrap at this many columns (1 to 500)." }
                .Validate(value => value is < 1 or > 500 ? "Width must be between 1 and 500." : null);
            var noPager = new Option<bool>("--no-pager") { Description = "Write the document directly, even on an interactive terminal." };
            var watch = new Option<bool>("--watch") { Description = "Refresh a file on save until Ctrl+C. Redirected output gets one snapshot." };

            var app = new Command("view", "Read documents, tables, code, images and recordings in the terminal.") {
                file, format, toc, images, theme, width, noPager, watch
            };
            app.Examples.Add(new CommandExample("cmon view README.md --toc"));
            app.Examples.Add(new CommandExample("cmon view - --format json"));
            app.Examples.Add(new CommandExample("cmon view servers.csv"));
            app.Examples.Add(new CommandExample("cmon view session.cast"));
            app.Validate(check => {
                ParseResult args = check.ParseResult;
                string path = args.GetValue(file);
                if (path == "-" && (args.GetValue(watch) || args.GetValue(images))) {
                    check.AddError("--watch and --images require a file path.");
                }
                if ((args.GetValue(toc) || args.GetValue(images)) && Document.Format(path, args.GetValue(format)) != "markdown") {
                    check.AddError("--toc and --images require Markdown input.");
                }
            });
            app.SetAction(async context => {
                string name = context.GetValue(theme);
                if (!name.Equals("auto", StringComparison.OrdinalIgnoreCase)) { Terminal.Theme = Theme.FromName(name); }
                var options = new MarkdownRenderOptions { TableOfContents = context.GetValue(toc) };
                if (context.GetValue(images)) { options.LocalImage = ConsoleImage.LoadMarkdown; }
                var document = new Document(context.GetValue(file), context.GetValue(format), options);
                int? columns = context.ParseResult.IsGiven(width) ? context.GetValue(width) : null;
                await ShowAsync(document, columns, context.GetValue(noPager), context.GetValue(watch), context.CancellationToken);
                return ExitCode.Success;
            });
            return app;
        }

        internal static void Open(string path, CancellationToken token) =>
            ShowAsync(new Document(path, "auto", new MarkdownRenderOptions()), null, false, false, token, true).GetAwaiter().GetResult();

        internal static void Explore(string path, CancellationToken token) {
            string format = path == "-" ? "json" : Document.Format(path, "auto");
            if (format is not ("json" or "jsonl" or "ndjson" or "xml" or "csv" or "tsv")) {
                throw new ArgumentException("Explore expects a JSON, JSONL, NDJSON, XML, CSV or TSV file, or - for JSON stdin.");
            }
            ShowAsync(new Document(path, format, new MarkdownRenderOptions()), null, false, false, token, true).GetAwaiter().GetResult();
        }

        private static async Task ShowAsync(Document document, int? columns, bool noPager, bool watch, CancellationToken token, bool includeShort = false) {
            TerminalProfile profile = Terminal.GetCurrentProfile();
            bool interactive = !noPager && !watch && InteractiveOptions.Default.ResolveMode() == InteractionMode.Rich;
            if (columns.HasValue) {
                int width = profile.IsOutputRedirected ? columns.Value : Math.Min(columns.Value, profile.Width);
                profile = profile.WithSize(width, profile.Height);
            }
            if (watch && profile.IsLive && InteractiveOptions.Default.ResolveMode() == InteractionMode.Rich) {
                var options = new WatchOptions {
                    PollInterval = TimeSpan.FromMilliseconds(500),
                    Session = new LiveSessionOptions { Mode = LiveMode.FullScreen, HandleCancelKey = false }
                };
                document.Watch(options, columns, token);
                return;
            }

            IWidget widget = await document.ReadAsync(token, interactive).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (interactive) {
                if (document.Browse(columns, token)) { return; }
                if (WidgetPager.TryShow(widget, document.Title, null, token, columns, null, includeShort)) { return; }
            }
            // A copy in a file or another program keeps its lines. Wrapping would break a JSON string in two.
            if (widget is CodeView code && !columns.HasValue && profile.IsOutputRedirected && profile.ColorDepth == ColorDepth.None) {
                using (Glyphs.SymbolFallback.KeepCodePageText(profile)) {
                    foreach (string line in TextSanitizer.Clean(code.Text, preserveLineBreaks: true).TrimEnd('\r', '\n').Split('\n')) {
                        string text = Glyphs.SymbolFallback.Constrain(line.TrimEnd('\r'), profile.Glyphs);
                        // A file must not give commands to the build agent that shows it.
                        Console.Out.WriteLine(ContinuousIntegration.Provider == ContinuousIntegrationProvider.Azure ? ContinuousIntegration.AzureLiteral(text) : text);
                    }
                }
                return;
            }
            Terminal.Write(widget, profile);
        }
    }
}
