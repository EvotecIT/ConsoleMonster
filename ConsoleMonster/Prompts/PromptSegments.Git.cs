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
            if (options.Flag("BranchOnly", false)) { return GitHead(root, context.ProviderPath, options.Cancellation); }
            string disabledHooks = System.IO.Path.DirectorySeparatorChar == '\\' ? "NUL" : "/dev/null";
            string safety = "--no-optional-locks -c core.fsmonitor=false -c core.hooksPath=" + disabledHooks;
            string? filters = GitFilterOverrides(root, context.ProviderPath, safety, options.Cancellation);
            if (filters == null) { return null; }
            var arguments = new StringBuilder(safety).Append(filters);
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

        // Ordinary HEAD files need no subprocess. Reftable stores the real ref outside HEAD.
        private static PromptSegmentValue? GitHead(string gitDirectory, string workingDirectory, CancellationToken token) {
            string? head = ReadGitLine(System.IO.Path.Combine(gitDirectory, "HEAD"), token);
            if (head == null) { return null; }
            const string branch = "ref: refs/heads/";
            if (head == branch + ".invalid") {
                var symbolic = PromptProcess.Read("git", "--no-optional-locks symbolic-ref -q HEAD", workingDirectory, token);
                if (symbolic != null && symbolic.Count == 1) {
                    head = "ref: " + symbolic[0];
                    if (head == branch + ".invalid") { return null; }
                } else {
                    var detached = PromptProcess.Read("git", "--no-optional-locks rev-parse --verify HEAD", workingDirectory, token);
                    if (detached == null || detached.Count != 1) { return null; }
                    head = detached[0];
                }
            }
            if (head.StartsWith(branch, StringComparison.Ordinal)) {
                if (head.Length == branch.Length) { return null; }
                for (int i = branch.Length; i < head.Length; i++) {
                    if (char.IsControl(head[i]) || head[i] == ' ') { return null; }
                }
                return Value(head.Substring(branch.Length), ThemeToken.Info, 60);
            }
            if (head.Length != 40 && head.Length != 64) { return null; }
            foreach (char digit in head) { if (!Uri.IsHexDigit(digit)) { return null; } }
            return Value(head.Substring(0, 8), ThemeToken.Info, 60);
        }

        // HEAD and a worktree's .git pointer are short, single-line metadata files.
        private static string? ReadGitLine(string path, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            try {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length == 0 || info.Length > 65536 || (info.Attributes & FileAttributes.ReparsePoint) != 0) { return null; }
                using var stream = RegularFile.Open(path, share: FileShare.ReadWrite | FileShare.Delete);
                byte[] bytes = new byte[(int)info.Length];
                int offset = 0;
                while (offset < bytes.Length) {
                    token.ThrowIfCancellationRequested();
                    int read = stream.Read(bytes, offset, bytes.Length - offset);
                    if (read == 0) { return null; }
                    offset += read;
                }
                if (stream.ReadByte() != -1) { return null; }
                string text = new UTF8Encoding(false, true).GetString(bytes).TrimEnd('\r', '\n');
                return text.IndexOfAny(new[] { '\r', '\n', '\0' }) < 0 ? text : null;
            } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is DecoderFallbackException) {
                return null;
            }
        }

        private static string? FindGitDirectory(string path, CancellationToken token) {
            for (DirectoryInfo? directory = new DirectoryInfo(path); directory != null; directory = directory.Parent) {
                token.ThrowIfCancellationRequested();
                string dotGit = System.IO.Path.Combine(directory.FullName, ".git");
                if (Directory.Exists(dotGit)) { return dotGit; }
                if (File.Exists(dotGit)) {
                    string? line = ReadGitLine(dotGit, token);
                    // Even a broken worktree pointer marks a boundary. Never show an ancestor's branch here.
                    if (line == null || !line.StartsWith("gitdir: ", StringComparison.Ordinal)) { return null; }
                    string target = line.Substring(8);
                    if (string.IsNullOrWhiteSpace(target)) { return null; }
                    return System.IO.Path.GetFullPath(System.IO.Path.Combine(directory.FullName, target));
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
