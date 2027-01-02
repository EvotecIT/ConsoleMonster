using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ConsoleMonster.CLI.Showcase;
using ConsoleMonster.FileSystem;
using ConsoleMonster.Interactive;
using ConsoleMonster.Rendering;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Apps.Commander {
    // One-way sync. The active folder supplies content and no destination-only item is removed.
    internal static partial class FolderSync {
        internal sealed record Change(string Name, string? Source, string Target, string? Before, string? After, string? Disabled = null) {
            internal string Action => Disabled ?? (After == null ? "Create folder" : Before == null ? "Copy" : "Replace");
            internal string Label => Action.PadRight(17) + TextSanitizer.Clean(Name);
        }

        internal static void Open(string source, string destination, CancellationToken token) {
            var changes = Compare(source, destination, token);
            string direction = TextSanitizer.Clean(source) + " -> " + TextSanitizer.Clean(destination);
            if (!changes.Any(change => change.Disabled == null)) {
                string message = changes.Count == 0 ? "No differences." :
                    "Nothing to copy.\n" + string.Join("\n", changes.Select(change => change.Label));
                ShowResult(direction + "\n" + message, token);
                return;
            }
            var prompt = new MultiSelectPrompt<Change>("Sync folders   Space selects   Enter reviews", changes.Select(change =>
                new Choice(change, change.Label) { DisabledReason = change.Disabled })) {
                Description = direction + "\nSelecting a folder creates only the folder. Select its files separately.",
                ShowSummary = false
            };
            if (!prompt.TryShow(out var selected, cancellationToken: token) || selected.Count == 0) { return; }
            int replace = selected.Count(change => change.Before != null);
            var confirm = new ConfirmPrompt($"Apply {selected.Count} selected changes, including {replace} replacements?", false) {
                Description = direction + (replace > 0 ? "\nReplacements keep a .cmon-sync-* backup beside each file." : "") + "\n" + string.Join("\n", selected.Take(5).Select(change => change.Label)) +
                    (selected.Count > 5 ? $"\n... and {selected.Count - 5} more" : ""),
                Destructive = replace > 0, ShowSummary = false
            };
            if (!confirm.TryShow(out bool yes, cancellationToken: token) || !yes) { return; }

            int applied = 0;
            var backups = new List<string>();
            var failures = new List<string>();
            foreach (var item in selected) {
                token.ThrowIfCancellationRequested();
                try {
                    string? backup = Apply(item, token);
                    if (backup != null) { backups.Add(TextSanitizer.Clean(item.Name) + " -> " + TextSanitizer.Clean(backup)); }
                    applied++;
                } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException) {
                    failures.Add(TextSanitizer.Clean(item.Name) + "   " + TextSanitizer.Clean(ex.Message));
                }
            }
            ShowResult($"{applied} applied, {failures.Count} failed\n" + string.Join("\n", failures) +
                (backups.Count == 0 ? "" : "\nPrevious files retained\n" + string.Join("\n", backups)), token);
        }

        private static void ShowResult(string text, CancellationToken token) =>
            WidgetPager.TryShow(TextBlock.Plain(text), "Folder sync", null, token, null, null, true);

        internal static IReadOnlyList<Change> Compare(string source, string destination, CancellationToken token) {
            source = Path.GetFullPath(source);
            destination = Path.GetFullPath(destination);
            if (FileOperation.SamePath(source, destination) || FileOperation.IsInside(source, destination) ||
                FileOperation.IsInside(destination, source)) {
                throw new IOException("Sync requires two separate folders outside each other.");
            }

            var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            var left = DirectoryDiff.Scan(source, token, comparer);
            var right = DirectoryDiff.Scan(destination, token, comparer);
            var changes = new List<Change>();
            var blocked = new HashSet<string>(comparer);
            long remaining = ReadLimit;
            foreach (string key in left.Keys.Union(right.Keys, comparer).Order(comparer)) {
                token.ThrowIfCancellationRequested();
                left.TryGetValue(key, out var from);
                right.TryGetValue(key, out var to);
                int slash = key.LastIndexOf('/');
                string target = to?.Path ?? ExactPath.Join(destination, key);
                if (IsBackup(from) || IsBackup(to)) { continue; }
                string? reason = slash >= 0 && blocked.Contains(key[..slash]) ? "Blocked parent" :
                    from?.Link != null || to?.Link != null ? "Skip link" :
                    from != null && to != null && from.Directory != to.Directory ? "Type conflict" :
                    key.Any(char.IsControl) ? "Unsafe name" : null;
                if (reason != null || from == null) {
                    blocked.Add(key);
                    if (from?.Link != null && to != null && from.Link == to.Link && from.Directory == to.Directory) { continue; }
                    changes.Add(new Change(key, from?.Path, target, null, null, reason ?? "Destination only"));
                } else if (from.Directory) {
                    if (to == null) { changes.Add(new Change(key, from.Path, target, null, null)); }
                } else {
                    string after = HashFile(from.Path, ref remaining, token);
                    string? before = to == null ? null : HashFile(to.Path, ref remaining, token);
                    if (after != before) { changes.Add(new Change(key, from.Path, target, before, after)); }
                }
            }
            return changes;
        }
    }
}
