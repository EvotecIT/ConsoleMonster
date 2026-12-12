using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ConsoleMonster.Prompts {
    internal static partial class PromptSegments {
        private const string FilterQuery = " config --includes --null --show-scope --get-regexp \"^filter\\..*\\.(clean|process|required)$\"";
        private const string FilterNameQuery = " config --includes --null --name-only --get-regexp \"^filter\\..*\\.(clean|process|required)$\"";
        private static readonly TimeSpan FilterLifetime = TimeSpan.FromMinutes(1);
        private static readonly object GitFilterGate = new object();
        private static readonly Dictionary<string, GitFilters> GitFilterCache = new Dictionary<string, GitFilters>(StringComparer.Ordinal);

        private static string? GitFilterOverrides(string gitDirectory, string workingDirectory, string safety, CancellationToken cancellation) =>
            GitFilterOverrides(gitDirectory, () => {
                IReadOnlyList<string>? scoped = PromptProcess.Read("git", safety + FilterQuery, workingDirectory, cancellation, acceptNoMatches: true);
                if (scoped != null) { return string.Join("\n", scoped); }
                // Git before 2.26 cannot report scopes, so every driver it lists is treated as repository-controlled.
                IReadOnlyList<string>? names = PromptProcess.Read("git", safety + FilterNameQuery, workingDirectory, cancellation, acceptNoMatches: true);
                if (names == null) { return null; }
                var unscoped = new StringBuilder();
                foreach (string name in string.Join("\0", names).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries)) {
                    unscoped.Append("unknown\0").Append(name).Append('\0');
                }
                return unscoped.ToString();
            });

        /// <summary>Returns the overrides that switch off configured clean and process filters, or null when Git must not run.</summary>
        /// <remarks>Discovery runs again only when a configuration file Git reads by default changes, or after a minute.</remarks>
        internal static string? GitFilterOverrides(string gitDirectory, Func<string?> read) {
            string config = GitConfigPath(gitDirectory);
            string stamp = GitConfigStamp(gitDirectory, config);
            DateTime now = DateTime.UtcNow;
            lock (GitFilterGate) {
                if (GitFilterCache.TryGetValue(config, out GitFilters? cached) && cached.Stamp == stamp && now - cached.Read < FilterLifetime) {
                    return cached.Overrides;
                }
            }
            string? output = read();
            if (output == null) { return null; }
            // A required LFS filter without an installed git-lfs would make every status call fail.
            bool lfs = output.IndexOf("filter.lfs.", StringComparison.Ordinal) >= 0 && TrustedSearchPath(Environment.GetEnvironmentVariable("PATH")) && PromptProcess.FindExecutable("git-lfs") != null;
            string? overrides = ParseGitFilters(output, lfs);
            lock (GitFilterGate) {
                if (GitFilterCache.Count >= 64) { GitFilterCache.Clear(); }
                GitFilterCache[config] = new GitFilters(stamp, now, overrides);
            }
            return overrides;
        }

        /// <summary>Builds the overrides from <c>git config --null --show-scope</c> output.</summary>
        /// <remarks>
        /// Git LFS stays on only when every clean and process command is the standard <c>git-lfs</c> one from global or
        /// system configuration and <paramref name="lfsInstalled"/> confirms git-lfs on a search path of absolute
        /// directories, so repository content cannot choose the command or the binary it starts.
        /// </remarks>
        internal static string? ParseGitFilters(string output, bool lfsInstalled) {
            string[] fields = output.Split('\0');
            if (fields.Length % 2 != 1 || fields[fields.Length - 1].Trim().Length != 0) { return null; }
            var order = new List<string>();
            var standard = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int index = 0; index + 1 < fields.Length; index += 2) {
                string scope = fields[index].Trim('\n');
                string entry = fields[index + 1];
                int newline = entry.IndexOf('\n');
                string key = newline < 0 ? entry : entry.Substring(0, newline);
                string? value = newline < 0 ? null : entry.Substring(newline + 1);
                int end = key.LastIndexOf('.');
                if (end <= 7 || !key.StartsWith("filter.", StringComparison.Ordinal)) { return null; }
                string driver = key.Substring(7, end - 7);
                foreach (char character in driver) {
                    if (!(character >= 'A' && character <= 'Z' || character >= 'a' && character <= 'z'
                        || character >= '0' && character <= '9' || character == '.' || character == '_' || character == '-')) { return null; }
                }
                if (!standard.ContainsKey(driver)) {
                    if (order.Count == 64) { return null; }
                    order.Add(driver);
                    standard[driver] = driver == "lfs" && lfsInstalled;
                }
                string setting = key.Substring(end + 1);
                if (setting == "required") { continue; }
                string expected = setting == "clean" ? "git-lfs clean -- %f" : "git-lfs filter-process";
                if (!(scope == "global" || scope == "system") || value != expected) { standard[driver] = false; }
            }
            var overrides = new StringBuilder();
            foreach (string driver in order) {
                if (standard[driver]) { continue; }
                overrides.Append(" -c filter.").Append(driver).Append(".clean=")
                    .Append(" -c filter.").Append(driver).Append(".process=")
                    .Append(" -c filter.").Append(driver).Append(".required=false");
            }
            return overrides.ToString();
        }

        internal static bool TrustedSearchPath(string? path) {
            bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            foreach (string entry in (path ?? string.Empty).Split(System.IO.Path.PathSeparator)) {
                string directory = entry.Trim().Trim('"');
                // POSIX shells treat an empty entry as the current directory; Git for Windows skips it.
                if (directory.Length == 0 && windows) { continue; }
                if (!PromptProcess.IsFullyQualified(directory)) { return false; }
            }
            return true;
        }

        private static string GitConfigPath(string gitDirectory) {
            string common = System.IO.Path.Combine(gitDirectory, "commondir");
            if (File.Exists(common)) {
                string? relative = File.ReadAllText(common).Trim();
                if (relative.Length > 0) { return System.IO.Path.GetFullPath(System.IO.Path.Combine(gitDirectory, relative, "config")); }
            }
            return System.IO.Path.Combine(gitDirectory, "config");
        }

        private static string GitConfigStamp(string gitDirectory, string config) {
            string? home = Environment.GetEnvironmentVariable("HOME") ?? Environment.GetEnvironmentVariable("USERPROFILE");
            string? xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") ?? (home == null ? null : System.IO.Path.Combine(home, ".config"));
            var stamp = new StringBuilder();
            foreach (string? file in new[] {
                config, System.IO.Path.Combine(gitDirectory, "config.worktree"), home == null ? null : System.IO.Path.Combine(home, ".gitconfig"),
                xdg == null ? null : System.IO.Path.Combine(xdg, "git", "config"), Environment.GetEnvironmentVariable("GIT_CONFIG_GLOBAL"),
                Environment.GetEnvironmentVariable("GIT_CONFIG_SYSTEM")
            }) {
                if (file == null) { continue; }
                stamp.Append(file).Append('|').Append(File.Exists(file) ? File.GetLastWriteTimeUtc(file).Ticks : 0).Append('|');
            }
            foreach (string name in new[] { "PATH", "GIT_CONFIG_NOSYSTEM", "GIT_CONFIG_COUNT", "GIT_CONFIG_PARAMETERS" }) {
                stamp.Append(Environment.GetEnvironmentVariable(name)).Append('|');
            }
            return stamp.ToString();
        }

        private sealed class GitFilters {
            internal GitFilters(string stamp, DateTime read, string? overrides) { Stamp = stamp; Read = read; Overrides = overrides; }
            internal string Stamp { get; }
            internal DateTime Read { get; }
            internal string? Overrides { get; }
        }
    }
}
