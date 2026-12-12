using System;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Commands;
using ConsoleMonster.Graphics;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Markdown;
using ConsoleMonster.Styling;

namespace ConsoleMonster.View {
    internal static class Program {
        private static Task<int> Main(string[] args) {
            var file = new Argument<string>("file") { Description = "A path or - for standard input." };
            var format = new Option<string>("--format") {
                Description = "Auto uses Markdown for .md, .markdown and stdin, JSON for .json, and code otherwise.",
                DefaultValue = "auto"
            }.AcceptOnly("auto", "markdown", "code", "json");
            var toc = new Option<bool>("--toc") { Description = "Include a table of contents before the Markdown document." };
            var images = new Option<bool>("--images") { Description = "Render supported local images in Markdown files." };
            var theme = new Option<string>("--theme") { Description = "Choose a terminal theme.", DefaultValue = "auto" }
                .AcceptOnly("auto", "dark", "light", "terminal", "high-contrast", "color-blind-safe");
            var width = new Option<int>("--width") { Description = "Wrap at this many columns (1 to 500)." }
                .Validate(value => value is < 1 or > 500 ? "Width must be between 1 and 500." : null);
            var noPager = new Option<bool>("--no-pager") { Description = "Write the document directly, even on an interactive terminal." };
            var watch = new Option<bool>("--watch") { Description = "Refresh a file on save until Ctrl+C. Redirected output gets one snapshot." };

            var app = new CommandApp("cmon-view", "Read Markdown, JSON and source files in the terminal.") {
                file, format, toc, images, theme, width, noPager, watch
            };
            app.UseAssemblyVersion();
            app.ResponseFiles = false;
            app.Examples.Add(new CommandExample("cmon-view README.md --toc"));
            app.Examples.Add(new CommandExample("cmon-view - --format json"));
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
            app.ExceptionHandler = (exception, _) => {
                app.WriteError(exception.Message);
                return ExitCode.Failure;
            };
            app.SetAction(async context => {
                string name = context.GetValue(theme);
                if (name != "auto") { Terminal.Theme = Theme.FromName(name); }
                var options = new MarkdownRenderOptions { TableOfContents = context.GetValue(toc) };
                if (context.GetValue(images)) { options.LocalImage = ConsoleImage.LoadMarkdown; }
                var document = new Document(context.GetValue(file), context.GetValue(format), options);
                int? columns = context.ParseResult.IsGiven(width) ? context.GetValue(width) : null;
                await ShowAsync(document, columns, context.GetValue(noPager), context.GetValue(watch), context.CancellationToken);
                return ExitCode.Success;
            });
            return app.RunAsync(args);
        }

        private static async Task ShowAsync(Document document, int? columns, bool noPager, bool watch, CancellationToken token) {
            TerminalProfile profile = Terminal.GetCurrentProfile();
            if (columns.HasValue) {
                int width = profile.IsOutputRedirected ? columns.Value : Math.Min(columns.Value, profile.Width);
                profile = profile.WithSize(width, profile.Height);
            }
            if (watch && profile.IsLive && InteractiveOptions.Default.ResolveMode() == InteractionMode.Rich) {
                var options = new WatchOptions {
                    PollInterval = TimeSpan.FromMilliseconds(500),
                    Session = new LiveSessionOptions { Mode = LiveMode.FullScreen, HandleCancelKey = false, Profile = columns.HasValue ? profile : null }
                };
                document.Watch(options, token);
                return;
            }

            IWidget widget = await document.ReadAsync(token);
            token.ThrowIfCancellationRequested();
            if (!watch && !noPager && !Console.IsInputRedirected &&
                WidgetPager.TryShow(widget, document.Title, contentWidth: columns, cancellationToken: token)) {
                return;
            }
            Terminal.Write(widget, profile);
        }
    }
}
