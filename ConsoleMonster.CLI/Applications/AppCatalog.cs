using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Apps.Commander;
using ConsoleMonster.Commands;
using ConsoleMonster.Interactive;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Applications {
    internal static class AppCatalog {
        private sealed record Entry(Command Command, string Title, string Group, params string[] Questions);

        internal static void Register(CommandApp app) {
            var path = new Argument<string>("file") { Description = "JSON, JSON Lines, XML, CSV or TSV. Use - for JSON on stdin." };
            var explore = new Command("explore", "Browse structured data in a tree or a sortable grid.") { path };
            explore.SetAction(ctx => {
                Reader.ViewCommand.Explore(ctx.GetValue(path), ctx.CancellationToken);
                return ExitCode.Success;
            });
            Entry[] entries = {
                new(FilesCommand.Create(), "File manager", "Files"),
                new(Reader.ViewCommand.Create(), "Document viewer", "Files", "Open file"),
                new(Browsing.BrowseCommand.Create(), "ZIP browser", "Files", "Open ZIP file"),
                new(Editing.EditCommand.Create(), "Text editor", "Files", "Open or create file"),
                new(Showcase.DiffCommand.Create(), "Compare files or folders", "Files", "Left path", "Right path"),
                new(explore, "Data explorer", "Data", "Data file"),
                new(Monitoring.TailCommand.Create(), "Log viewer", "Data", "Log file"),
                new(Monitoring.ProcessesCommand.Create(), "Processes", "System"),
                new(Monitoring.DashboardCommand.Create(), "System dashboard", "System"),
                new(Showcase.DemoCommand.Create(), "Component gallery", "ConsoleMonster"),
                new(Preferences.ThemeCommand(), "Themes", "ConsoleMonster"),
                new(Preferences.ConfigCommand(), "Settings", "ConsoleMonster"),
                new(Preferences.DoctorCommand(), "Terminal diagnostics", "ConsoleMonster")
            };
            foreach (Entry entry in entries) { app.Add(entry.Command); }
            app.Add(PickCommand.Create());
            var launch = new Command("launch", "Choose an application. Lists available apps when redirected.");
            launch.SetAction(context => Launch(app, entries, context.CancellationToken));
            app.Add(launch);
        }

        // Match a bare file only after checking registered commands and aliases. Shell hooks and
        // completion must never depend on which files happen to be in the current directory.
        internal static IReadOnlyList<string> Route(CommandApp app, IReadOnlyList<string> args) {
            if (args.Count == 0) {
                if (InteractiveOptions.Default.ResolveMode() == InteractionMode.Rich) {
                    return new[] { Preferences.Startup };
                }
            } else if (args[0].Length != 0 && args[0][0] != '-' && args[0] != "__complete" &&
                !app.Subcommands.Any(c => string.Equals(c.Name, args[0], StringComparison.OrdinalIgnoreCase)
                    || c.Aliases.Contains(args[0], StringComparer.OrdinalIgnoreCase)) && File.Exists(args[0])) {
                return new[] { "view" }.Concat(args).ToArray();
            }
            return args;
        }

        private static async Task<int> Launch(CommandApp app, Entry[] entries, CancellationToken token) {
            if (InteractiveOptions.Default.ResolveMode() != InteractionMode.Rich) {
                foreach (Entry item in entries) {
                    Terminal.Write(TextBlock.Plain("cmon " + item.Command.Name + "   " + item.Title));
                }
                return ExitCode.Success;
            }

            // A live command owns its own Ctrl+C handler. Stopping a dashboard returns to the launcher.
            app.HandleCancelKey = true;
            var picker = new SelectPrompt<Entry>("ConsoleMonster", entries.Select(item =>
                new Choice(item, item.Title + "   " + item.Command.Name) { Group = item.Group, Description = "cmon " + item.Command.Name + "   " + item.Command.Description })) {
                ShowSummary = false, PageSize = entries.Length
            };
            while (picker.TryShow(out Entry selected, cancellationToken: token)) {
                string name = selected.Command.Name;
                var args = new List<string> { name };
                if (name == "tail") { args.Add("--follow"); }
                if (selected.Questions.Length != 0) { args.Add("--"); }
                int expectedCount = args.Count + selected.Questions.Length;
                foreach (string question in selected.Questions) {
                    var path = new PathPrompt(question) {
                        MustExist = name != "edit", Kind = name == "diff" ? PathKind.Any : PathKind.File, ShowSummary = false
                    };
                    if (!path.TryShow(out string value, cancellationToken: token)) { break; }
                    args.Add(Path.GetFullPath(path.Resolve(value)));
                }
                if (args.Count != expectedCount) { continue; }
                int code = await app.RunAsync(args, token).ConfigureAwait(false);
                if (token.IsCancellationRequested) { return ExitCode.Cancelled; }
                if (name is "doctor" or "view" or "diff" || (code != ExitCode.Success && code != ExitCode.Cancelled)) {
                    var back = new TextPrompt("Press Enter to return") { ShowSummary = false, Default = string.Empty };
                    back.TryShow(out _, cancellationToken: token);
                }
            }
            return ExitCode.Success;
        }
    }
}
