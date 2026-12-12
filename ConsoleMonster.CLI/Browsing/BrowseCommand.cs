using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ConsoleMonster.CLI.Reader;
using ConsoleMonster.Commands;
using ConsoleMonster.Interactive;
using ConsoleMonster.Rendering;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Browsing {
    internal static class BrowseCommand {
        internal static Command Create() {
            var source = new Argument<string>("source") { Description = "A local ZIP file." };
            var path = new Option<string>("--path") { Description = "Open a relative folder or preview a file inside the source." };
            var command = new Command("browse", "Browse ZIP entries and read files without extracting them.") { source, path };
            command.Examples.Add(new CommandExample("cmon browse release.zip --path docs/README.md"));
            command.SetAction(ctx => {
                Run(ctx.GetValue(source), ctx.GetValue(path) ?? "", ctx.CancellationToken);
                return ExitCode.Success;
            });
            return command;
        }

        internal static void Open(string path, CancellationToken token) => Run(path, "", token);

        private static void Run(string source, string start, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            string[] requested = start.Length == 0 ? Array.Empty<string>() : BrowseEntry.Components(start);
            using IBrowseSource provider = new ZipSource(source, token);
            bool interactive = InteractiveOptions.Default.ResolveMode() == InteractionMode.Rich;
            string folder = "";
            int step = 0;
            while (true) {
                token.ThrowIfCancellationRequested();
                var entries = provider.List(folder, token);
                BrowseEntry entry;
                if (step < requested.Length) {
                    string name = requested[step++];
                    entry = entries.FirstOrDefault(e => e.Name == name) ?? throw new IOException("Entry not found: " + name);
                } else {
                    var ordered = entries.OrderByDescending(e => e.Directory).ThenBy(e => e.Name, StringComparer.Ordinal);
                    if (!interactive) {
                        foreach (var item in ordered) {
                            token.ThrowIfCancellationRequested();
                            Terminal.Write(TextBlock.Plain(item.Label));
                        }
                        return;
                    }

                    var choices = new List<Choice>();
                    if (folder.Length > 0) { choices.Add(new Choice(new BrowseEntry("..", true), "../")); }
                    choices.AddRange(ordered.Select(item => new Choice(item, item.Label)));
                    if (choices.Count == 0) { Terminal.Write(TextBlock.Plain("Empty folder.")); return; }
                    var menu = new SelectPrompt<BrowseEntry>(TextSanitizer.Clean(source) + "  /" + folder, choices) {
                        ShowSummary = false, PageSize = 15
                    };
                    if (!menu.TryShow(out entry, cancellationToken: token)) { return; }
                    if (entry.Name == "..") {
                        int slash = folder.LastIndexOf('/');
                        folder = slash < 0 ? "" : folder[..slash];
                        continue;
                    }
                }
                string child = folder.Length == 0 ? entry.Name : folder + "/" + entry.Name;
                if (entry.Directory) {
                    BrowseEntry.Components(child);
                    folder = child;
                    continue;
                }
                if (step < requested.Length) { throw new IOException("Expected a folder: " + child); }
                Document.PreviewEntry(entry.Name, provider.Read(child, token), interactive, token);
                if (!interactive || requested.Length > 0 && child == start.TrimEnd('/')) { return; }
            }
        }
    }

    internal interface IBrowseSource : IDisposable {
        IReadOnlyCollection<BrowseEntry> List(string folder, CancellationToken token);
        byte[] Read(string path, CancellationToken token);
    }

    internal sealed record BrowseEntry(string Name, bool Directory) {
        internal const int FileLimit = 4 * 1024 * 1024;
        internal const int EntryLimit = 10000;
        internal string Label => Name + (Directory ? "/" : "");

        internal static string[] Components(string path) {
            if (path.Length > 2048) { throw new InvalidDataException("Path exceeds 2048 characters."); }
            string[] parts = path.TrimEnd('/').Split('/');
            if (parts.Length > 64) { throw new InvalidDataException("Path exceeds 64 levels."); }
            foreach (string part in parts) { ValidateName(part); }
            return parts;
        }

        internal static void ValidateName(string name) {
            if (name is "" or "." or ".." || name.Length > 255 || name.Contains('/') || name.Contains('\\') ||
                name.Any(char.IsControl) || TextSanitizer.Clean(name) != name) {
                throw new InvalidDataException("Expected a safe relative path without traversal or control characters.");
            }
        }
    }
}
