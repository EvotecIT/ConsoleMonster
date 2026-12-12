using System;
using System.IO;
using System.Threading;
using ConsoleMonster.Commands;
using ConsoleMonster.Interactive;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;

namespace ConsoleMonster.Apps.Commander {
    internal static class FilesCommand {
        internal static Command Create() {
            var left = new Argument<string?>("left") { Optional = true, Description = "Left folder. Defaults to the current directory." };
            var right = new Argument<string?>("right") { Optional = true, Description = "Right folder. Defaults to the current directory." };
            var resume = new Option<bool>("--resume") { Description = "Restore the last interactive panel folders and focus." };
            var list = new Option<bool>("--list") { Description = "Print the folder listings without opening the interactive file manager." };
            var command = new Command("files", "Browse, view, edit and manage files in two panels.") { left, right, list, resume };
            command.Alias("fm").Alias("commander");
            command.Examples.Add(new CommandExample("cmon files . .."));
            command.SetAction(context => {
                using var guard = new TerminalGuard(() => { }, false);
                bool interactive = !context.GetValue(list) && !Console.IsInputRedirected && !Console.IsOutputRedirected
                    && Terminal.GetCurrentProfile().IsLive && InteractiveOptions.Default.ResolveMode() == InteractionMode.Rich;
                string first = Folder(context.GetValue(left));
                string second = Folder(context.GetValue(right));
                CommanderState state = interactive ? CommanderState.Load() : new CommanderState();
                bool restore = interactive && context.GetValue(resume);
                static void StartAt(PanelState panel, string folder) {
                    if (panel.Folder != null && panel.Folder != folder) { panel.History.Add(panel.Folder); }
                    panel.Folder = folder;
                }
                if (!restore || context.GetValue(left) != null || state.Left.Folder == null) { StartAt(state.Left, first); }
                if (!restore || context.GetValue(right) != null || state.Right.Folder == null) { StartAt(state.Right, second); }
                if (!restore) { state.ActivePanel = CommanderSide.Left; }
                // Never start recursive size scans merely by listing a folder.
                state.Left.ComputeFolderSizes = state.Right.ComputeFolderSizes = false;
                using var model = new CommanderModel(state);
                if (!interactive) {
                    ITerminalWriter? writer = (context.App.Output ?? Terminal.Target).Writer;
                    ListFolder(model.Left, writer, context.CancellationToken);
                    if (context.GetValue(right) != null) { ListFolder(model.Right, writer, context.CancellationToken); }
                    writer?.Flush();
                } else {
                    using var screen = new CommanderScreen(model, context.CancellationToken);
                    screen.Run();
                }
                return ExitCode.Success;
            });
            return command;
        }

        private static string Folder(string? path) {
            string full = Path.GetFullPath(path ?? Environment.CurrentDirectory);
            if (!Directory.Exists(full)) { throw new DirectoryNotFoundException("Cannot open folder " + TextSanitizer.Clean(full)); }
            return full;
        }

        private static void ListFolder(CommanderPanel panel, ITerminalWriter? writer, CancellationToken token) {
            if (panel.Error != null) { throw new IOException(TextSanitizer.Clean(panel.Error)); }
            void Line(string value) {
                string text = TextSanitizer.Clean(value) + Environment.NewLine;
                if (writer == null) { Console.Out.Write(text); } else { writer.Write(text); }
            }
            Line(panel.Folder);
            foreach (PanelEntry entry in panel.Entries) {
                token.ThrowIfCancellationRequested();
                if (!entry.IsParent) { Line(entry.Name + (entry.IsFolder ? Path.DirectorySeparatorChar.ToString() : "")); }
            }
        }
    }
}
