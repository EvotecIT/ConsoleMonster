using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Prompts {
    internal static partial class PromptSegments {
        private static PromptSegmentValue? Git(PromptContext context, PromptSegmentOptions options) {
            if (!context.IsFileSystem) { return null; }
            string? root = FindGitDirectory(context.ProviderPath, options.Cancellation);
            if (root == null) { return null; }
            string disabledHooks = System.IO.Path.DirectorySeparatorChar == '\\' ? "NUL" : "/dev/null";
            string safety = "--no-optional-locks -c core.fsmonitor=false -c core.hooksPath=" + disabledHooks;
            IReadOnlyList<string>? keys = PromptProcess.Read("git",
                safety + " config --includes --null --name-only --get-regexp \"^filter\\..*\\.(clean|process|required)$\"",
                context.ProviderPath, options.Cancellation, acceptNoMatches: true);
            if (keys == null) { return null; }
            var arguments = new StringBuilder(safety);
            var drivers = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in string.Join("\0", keys).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries)) {
                int end = key.LastIndexOf('.');
                if (end <= 7 || !key.StartsWith("filter.", StringComparison.Ordinal)) { return null; }
                string driver = key.Substring(7, end - 7);
                foreach (char character in driver) {
                    if (!(character >= 'A' && character <= 'Z' || character >= 'a' && character <= 'z'
                        || character >= '0' && character <= '9' || character == '.' || character == '_' || character == '-')) { return null; }
                }
                if (!drivers.Add(driver)) { continue; }
                if (drivers.Count > 64) { return null; }
                arguments.Append(" -c filter.").Append(driver).Append(".clean=")
                    .Append(" -c filter.").Append(driver).Append(".process=")
                    .Append(" -c filter.").Append(driver).Append(".required=false");
            }
            arguments.Append(" status --porcelain=v2 --branch --untracked-files=normal --ignore-submodules=all");
            if (options.Flag("Stash", false)) { arguments.Append(" --show-stash"); }
            IReadOnlyList<string>? lines = PromptProcess.Read("git", arguments.ToString(), context.ProviderPath, options.Cancellation);
            if (lines == null) { return null; }
            return GitValue(lines, GitOperation(root), options.Flag("Counts", true));
        }

        internal static PromptSegmentValue? GitValue(IReadOnlyList<string> lines, string? operation, bool counts) {
            string? head = null, oid = null, tracking = null, delta = null, stash = null;
            int staged = 0, unstaged = 0, untracked = 0, conflicts = 0;
            foreach (string line in lines) {
                if (line.StartsWith("# branch.head ", StringComparison.Ordinal)) { head = line.Substring(14); }
                else if (line.StartsWith("# branch.oid ", StringComparison.Ordinal)) { oid = line.Substring(13); }
                else if (line.StartsWith("# branch.upstream ", StringComparison.Ordinal)) { tracking = line.Substring(18); }
                else if (line.StartsWith("# branch.ab ", StringComparison.Ordinal)) { delta = line.Substring(12); }
                else if (line.StartsWith("# stash ", StringComparison.Ordinal)) { stash = line.Substring(8); }
                else if (line.StartsWith("? ", StringComparison.Ordinal)) { untracked++; }
                else if (line.StartsWith("u ", StringComparison.Ordinal)) { conflicts++; }
                else if (line.Length > 4 && (line[0] == '1' || line[0] == '2') && line[1] == ' ') {
                    if (line[2] != '.') { staged++; }
                    if (line[3] != '.') { unstaged++; }
                }
            }
            if (string.IsNullOrEmpty(head)) { return null; }
            if (head == "(detached)") { head = oid == null ? "detached" : oid.Substring(0, Math.Min(8, oid.Length)); }
            var value = new StringBuilder(head);
            bool dirty = staged + unstaged + untracked + conflicts != 0;
            if (delta != null && delta != "+0 -0") { value.Append(' ').Append(delta); }
            if (tracking != null && delta == null) { value.Append(" gone"); }
            if (counts) {
                Count(value, "+", staged);
                Count(value, "~", unstaged);
                Count(value, "?", untracked);
                Count(value, "!", conflicts);
            } else if (dirty) { value.Append('*'); }
            if (!string.IsNullOrEmpty(stash) && stash != "0") { value.Append(" stash:").Append(stash); }
            if (operation != null) { value.Append(' ').Append(operation); }
            return new PromptSegmentValue(value.ToString(), conflicts > 0 ? ThemeToken.Fail : dirty ? ThemeToken.Warn : ThemeToken.Info, 60);
        }

        private static void Count(StringBuilder value, string mark, int count) {
            if (count > 0) { value.Append(' ').Append(mark).Append(count.ToString(CultureInfo.InvariantCulture)); }
        }

        private static string? FindGitDirectory(string path, CancellationToken token) {
            for (DirectoryInfo? directory = new DirectoryInfo(path); directory != null; directory = directory.Parent) {
                token.ThrowIfCancellationRequested();
                string dotGit = System.IO.Path.Combine(directory.FullName, ".git");
                if (Directory.Exists(dotGit)) { return dotGit; }
                if (File.Exists(dotGit)) {
                    using var file = File.OpenText(dotGit);
                    string? line = file.ReadLine();
                    if (line != null && line.StartsWith("gitdir: ", StringComparison.Ordinal)) {
                        return System.IO.Path.GetFullPath(System.IO.Path.Combine(directory.FullName, line.Substring(8)));
                    }
                }
            }
            return null;
        }

        private static string? GitOperation(string directory) {
            if (Directory.Exists(System.IO.Path.Combine(directory, "rebase-merge")) || Directory.Exists(System.IO.Path.Combine(directory, "rebase-apply"))) { return "rebase"; }
            if (File.Exists(System.IO.Path.Combine(directory, "MERGE_HEAD"))) { return "merge"; }
            if (File.Exists(System.IO.Path.Combine(directory, "CHERRY_PICK_HEAD"))) { return "cherry-pick"; }
            return File.Exists(System.IO.Path.Combine(directory, "BISECT_LOG")) ? "bisect" : null;
        }
    }
}
