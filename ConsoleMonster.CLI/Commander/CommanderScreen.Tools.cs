using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConsoleMonster.CLI.Browsing;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Rendering;

namespace ConsoleMonster.Apps.Commander {
    internal sealed partial class CommanderScreen {
        private readonly TerminalHandoff _terminal = new TerminalHandoff();

        private IEnumerable<CommanderCommand> ScreenCommands() {
            CommanderCommand Tool(string key, string name, string binding, Action run) =>
                new CommanderCommand(key, name, _ => run(), KeyChord.Parse(binding)) { Group = "Tools", RequiresHost = true };

            yield return Tool("preview", "Toggle quick preview", "Ctrl+P", TogglePreview);
            yield return Tool("compare", "Compare and copy to other panel", "Alt+D", () =>
                Handoff(() => FolderSync.Open(_model.Active.Folder, _model.Other.Folder, _token)));
            yield return Tool("bookmark", "Add or remove folder bookmark", "Ctrl+B", Bookmark);
            yield return Tool("bookmarks", "Open bookmark", "Alt+B", () =>
                Choose("Bookmarks", _model.Bookmarks.Select(path => TextSanitizer.Clean(path)).ToArray(),
                    index => _model.Active.Navigate(_model.Bookmarks[index])));
            yield return Tool("shell", "Open shell here", "Alt+T", Shell);
            yield return Tool("shell-output", "Show last shell output", "Alt+O", () => _terminal.ShowOutput(_token));
            yield return Tool("queue", "Transfer queue", "Alt+Q", ShowQueue);
        }

        private static bool IsZip(PanelEntry entry) => Path.GetExtension(entry.Name).Equals(".zip", StringComparison.OrdinalIgnoreCase);
        private void Browse(string source) => Handoff(() => BrowseCommand.Open(source, _token));

        private void Bookmark() {
            string path = _model.Active.Folder;
            if (_model.Bookmarks.Remove(path)) { _status = "Bookmark removed"; }
            else if (_model.Bookmarks.Count >= 64) { _status = "64 bookmarks saved. Remove a bookmark first."; }
            else {
                _model.Bookmarks.Add(path);
                _status = "Bookmark saved   Alt+B opens bookmarks";
            }
        }

        private void Shell() {
            var child = new TerminalChildOptions { WorkingDirectory = _model.Active.Folder };
            if (OperatingSystem.IsWindows()) {
                child.FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
                child.Arguments.Add("-NoLogo");
                child.Arguments.Add("-NoProfile");
            } else {
                string? shell = Environment.GetEnvironmentVariable("SHELL");
                child.FileName = shell != null && Path.IsPathFullyQualified(shell) ? shell : "/bin/sh";
            }
            int code = _terminal.SuspendForChild(child, _token);
            _model.RefreshAll();
            _status = "Shell exited with code " + code + "   Alt+O shows output";
        }
    }
}
