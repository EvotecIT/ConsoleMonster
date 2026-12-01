using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Prompts {
    internal static partial class PromptSegments {
        private static readonly object ProjectGate = new object();
        private static readonly Dictionary<string, ProjectMatch> Projects = new Dictionary<string, ProjectMatch>(StringComparer.Ordinal);
        private const int ProjectCacheLimit = 128;

        internal static PromptSegmentValue? Dotnet(PromptContext context, PromptSegmentOptions options,
            Func<string, string, PromptContext, PromptSegmentOptions, string?> probe) {
            ProjectMatch project = Project(context, "dotnet", directory =>
                File.Exists(System.IO.Path.Combine(directory, "global.json")) || HasDotnetProject(directory, options.Cancellation), options.Cancellation);
            if (!project.Found) { return null; }
            string? pin = ProjectFile(context, "dotnet:pin", options.Cancellation, "global.json");
            string? sdk = TextField(Field(Json(ReadSmall(pin, options.Cancellation)), "sdk"), "version");
            return Tool(".NET", pin == null ? probe("dotnet", "--version", context, options) : sdk, 42);
        }

        private static bool HasDotnetProject(string directory, CancellationToken cancellation) {
            foreach (string file in Directory.EnumerateFiles(directory)) {
                cancellation.ThrowIfCancellationRequested();
                switch (System.IO.Path.GetExtension(file).ToLowerInvariant()) {
                    case ".csproj": case ".fsproj": case ".vbproj": case ".sln": case ".slnx": return true;
                }
            }
            return false;
        }

        private static PromptSegmentValue? Node(PromptContext context, PromptSegmentOptions options) {
            if (ProjectFile(context, "node", options.Cancellation, "package.json") == null) { return null; }
            string? file = ProjectFile(context, "node:pin", options.Cancellation, ".node-version", ".nvmrc");
            string? preferred = FirstLine(ReadSmall(file, options.Cancellation));
            if (preferred != null && !char.IsDigit(preferred.TrimStart('v').FirstOrDefault())) { preferred = null; }
            return Tool("Node", preferred ?? VersionLine("node", "--version", context, options), 38);
        }

        private static PromptSegmentValue? Python(PromptContext context, PromptSegmentOptions options) {
            string? environment = EnvironmentValue(context, "VIRTUAL_ENV");
            string? alias = EnvironmentValue(context, "CONDA_DEFAULT_ENV");
            string? project = ProjectFile(context, "python", options.Cancellation, "pyproject.toml", "requirements.txt", "Pipfile", ".python-version");
            if (environment == null && alias == null && project == null) { return null; }
            string? version = EnvironmentValue(context, "PYENV_VERSION");
            if (environment != null) {
                alias = System.IO.Path.GetFileName(environment.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));
                string? config = ReadSmall(System.IO.Path.Combine(environment, "pyvenv.cfg"), options.Cancellation);
                version = ConfigValue(config, null, "version") ?? ConfigValue(config, null, "version_info");
            } else if (alias == null && version == null) {
                string? pin = ProjectFile(context, "python:pin", options.Cancellation, ".python-version");
                version = FirstLine(ReadSmall(pin, options.Cancellation));
            }
            version ??= After(VersionLine("python", "--version", context, options), "Python ")
                ?? After(VersionLine("python3", "--version", context, options), "Python ");
            return Tool("Python", version == null || alias == null ? version ?? alias : version + " (" + alias + ")", 38);
        }

        private static PromptSegmentValue? Go(PromptContext context, PromptSegmentOptions options) {
            string? file = ProjectFile(context, "go", options.Cancellation, "go.mod");
            if (file == null) { return null; }
            string? version = null;
            string? manifest = ReadSmall(file, options.Cancellation);
            if (manifest != null) {
                foreach (string line in Lines(manifest)) {
                    string[] parts = line.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 2) { continue; }
                    if (parts[0] == "toolchain" && parts[1] != "default") { version = parts[1]; break; }
                    if (parts[0] == "go") { version = parts[1]; }
                }
            }
            if (version == null) {
                string? output = After(VersionLine("go", "version", context, options), "go version ");
                version = output?.Split(' ')[0];
            }
            return Tool("Go", After(version, "go"), 38);
        }

        internal static PromptSegmentValue? Rust(PromptContext context, PromptSegmentOptions options,
            Func<string, string, PromptContext, PromptSegmentOptions, string?> probe) {
            if (ProjectFile(context, "rust", options.Cancellation, "Cargo.toml") == null) { return null; }
            string? pin = ProjectFile(context, "rust:pin", options.Cancellation, "rust-toolchain", "rust-toolchain.toml");
            string? content = ReadSmall(pin, options.Cancellation);
            string? first = FirstLine(content);
            bool toml = pin?.EndsWith(".toml", StringComparison.OrdinalIgnoreCase) == true
                || first?.StartsWith("[", StringComparison.Ordinal) == true || first?.StartsWith("#", StringComparison.Ordinal) == true
                || first?.IndexOf('=') >= 0;
            string? channel = toml ? ConfigValue(content, "toolchain", "channel") ?? ConfigValue(content, null, "toolchain.channel") : null;
            string? fromFile = toml ? Nonempty(channel?.Split('#')[0].Trim().Trim('"', '\'')) : first;
            string? version = EnvironmentValue(context, "RUSTUP_TOOLCHAIN") ?? fromFile;
            if (version == null && pin == null) { version = After(probe("rustc", "--version", context, options), "rustc ")?.Split(' ')[0]; }
            return Tool("Rust", version, 38);
        }

        private static PromptSegmentValue? Tool(string name, string? value, int priority) =>
            Nonempty(value) is string text ? Value(name + " " + text, ThemeToken.Info, priority) : null;

        private static string? VersionLine(string executable, string args, PromptContext context, PromptSegmentOptions options) {
            string directory = context.Home ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!PromptProcess.IsFullyQualified(directory) || !Directory.Exists(directory)) { return null; }
            try { return PromptProcess.Read(executable, args, directory, options.Cancellation)?.FirstOrDefault(); }
            catch (System.ComponentModel.Win32Exception) { return null; }
        }

        private static string? After(string? value, string prefix) =>
            value?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true ? value.Substring(prefix.Length) : value;

        private static string? FirstLine(string? value) => value == null ? null : Lines(value).Select(Nonempty).FirstOrDefault(line => line != null);

        private static string? ProjectFile(PromptContext context, string key, CancellationToken cancellation, params string[] names) {
            ProjectMatch match = Project(context, key, directory => names.Any(name => File.Exists(System.IO.Path.Combine(directory, name))), cancellation);
            if (match.Directory == null) { return null; }
            return names.Select(name => System.IO.Path.Combine(match.Directory, name)).FirstOrDefault(File.Exists);
        }

        private static ProjectMatch Project(PromptContext context, string kind, Func<string, bool> matches, CancellationToken cancellation) {
            if (!context.IsFileSystem) { return default; }
            string key = kind + "\n" + context.ProviderPath;
            DateTimeOffset now = context.Now;
            lock (ProjectGate) {
                if (Projects.TryGetValue(key, out ProjectMatch seen) && now >= seen.Checked
                    && now - seen.Checked < TimeSpan.FromSeconds(5)) { return seen; }
            }
            string? found = null;
            for (var directory = new DirectoryInfo(context.ProviderPath); directory != null; directory = directory.Parent) {
                cancellation.ThrowIfCancellationRequested();
                if (matches(directory.FullName)) { found = directory.FullName; break; }
                string boundary = System.IO.Path.Combine(directory.FullName, ".git");
                if (Directory.Exists(boundary) || File.Exists(boundary)) { break; }
            }
            var result = new ProjectMatch(found, now);
            lock (ProjectGate) {
                if (Projects.Count >= ProjectCacheLimit && !Projects.ContainsKey(key)) {
                    string oldest = Projects.Aggregate((a, b) => a.Value.Checked <= b.Value.Checked ? a : b).Key;
                    Projects.Remove(oldest);
                }
                Projects[key] = result;
            }
            return result;
        }

        private readonly struct ProjectMatch {
            internal ProjectMatch(string? directory, DateTimeOffset utc) { Directory = directory; Checked = utc; }
            internal string? Directory { get; }
            internal bool Found => Directory != null;
            internal DateTimeOffset Checked { get; }
        }
    }
}
