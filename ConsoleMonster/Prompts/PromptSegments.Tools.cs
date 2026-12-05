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

        internal static PromptSegmentValue? Java(PromptContext context, PromptSegmentOptions options,
            Func<string, string, PromptContext, PromptSegmentOptions, string?> probe) {
            if (ProjectFile(context, "java", options.Cancellation, "pom.xml", "build.gradle", "build.gradle.kts",
                "settings.gradle", "settings.gradle.kts", ".java-version") == null) { return null; }
            string? version = EnvironmentValue(context, "JENV_VERSION")
                ?? FirstLine(ReadSmall(ProjectFile(context, "java:pin", options.Cancellation, ".java-version"), options.Cancellation))
                ?? ToolVersions(context, "java", options.Cancellation);
            if (version == null && EnvironmentValue(context, "JAVA_HOME") is string home && PromptProcess.IsFullyQualified(home)) {
                // Every JDK since 9 (and most 8 builds) describes itself in a release file: JAVA_VERSION="21.0.2".
                version = Nonempty(ConfigValue(ReadSmall(System.IO.Path.Combine(home, "release"), options.Cancellation), null, "JAVA_VERSION")?.Trim('"'));
            }
            // java --version writes to standard output from Java 9 on: "openjdk 21.0.2 2024-01-16".
            if (version == null) { version = Word(probe("java", "--version", context, options), 1); }
            return Tool("Java", version, 38);
        }

        internal static PromptSegmentValue? Ruby(PromptContext context, PromptSegmentOptions options,
            Func<string, string, PromptContext, PromptSegmentOptions, string?> probe) {
            if (ProjectFile(context, "ruby", options.Cancellation, "Gemfile", "gems.rb", "Rakefile", ".ruby-version") == null) { return null; }
            string? version = EnvironmentValue(context, "RBENV_VERSION")
                ?? FirstLine(ReadSmall(ProjectFile(context, "ruby:pin", options.Cancellation, ".ruby-version"), options.Cancellation))
                ?? ToolVersions(context, "ruby", options.Cancellation);
            // "ruby 3.3.0 (2023-12-25 revision 5124f9ac75) [x64-mingw-ucrt]"
            if (version == null) { version = Word(probe("ruby", "--version", context, options), 1); }
            return Tool("Ruby", After(version, "ruby-"), 38);
        }

        // Terraform is never run: its version command checks for updates over the network. The version shows when it is pinned.
        private static PromptSegmentValue? Terraform(PromptContext context, PromptSegmentOptions options) {
            ProjectMatch project = Project(context, "terraform", directory =>
                Directory.Exists(System.IO.Path.Combine(directory, ".terraform")) || File.Exists(System.IO.Path.Combine(directory, ".terraform-version"))
                || HasExtension(directory, ".tf", options.Cancellation), options.Cancellation);
            if (!project.Found) { return null; }
            string? data = EnvironmentValue(context, "TF_DATA_DIR");
            string dataDirectory;
            try { dataDirectory = data == null ? System.IO.Path.Combine(project.Directory!, ".terraform") : System.IO.Path.Combine(project.Directory!, data); }
            catch (ArgumentException) { return null; }
            string workspace = EnvironmentValue(context, "TF_WORKSPACE")
                ?? FirstLine(ReadSmall(System.IO.Path.Combine(dataDirectory, "environment"), options.Cancellation)) ?? "default";
            string? version = FirstLine(ReadSmall(ProjectFile(context, "terraform:pin", options.Cancellation, ".terraform-version"), options.Cancellation))
                ?? ToolVersions(context, "terraform", options.Cancellation);
            // tfenv also accepts "latest" and "min-required", which name no version.
            if (version != null && !char.IsDigit(version.TrimStart('v').FirstOrDefault())) { version = null; }
            return Tool("Terraform", version == null ? workspace : version.TrimStart('v') + " (" + workspace + ")", 38);
        }

        private static bool HasExtension(string directory, string extension, CancellationToken cancellation) {
            try {
                foreach (string file in Directory.EnumerateFiles(directory, "*" + extension)) {
                    cancellation.ThrowIfCancellationRequested();
                    if (string.Equals(System.IO.Path.GetExtension(file), extension, StringComparison.OrdinalIgnoreCase)) { return true; }
                }
            } catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
            return false;
        }

        // The version asdf and mise select: the nearest .tool-versions with an entry for the tool, so a file that pins only
        // other tools is passed over. "ruby 3.2.2 3.3.0" picks 3.2.2, and "ruby system" means the installed Ruby.
        private static string? ToolVersions(PromptContext context, string tool, CancellationToken cancellation) {
            string? version = null;
            ProjectMatch match = Project(context, "tool-versions:" + tool, directory =>
                (version = ToolVersionEntry(System.IO.Path.Combine(directory, ".tool-versions"), tool, cancellation)) != null, cancellation);
            if (!match.Found) { return null; }
            version ??= ToolVersionEntry(System.IO.Path.Combine(match.Directory!, ".tool-versions"), tool, cancellation);
            return version == "system" ? null : version;
        }

        private static string? ToolVersionEntry(string file, string tool, CancellationToken cancellation) {
            string? text = ReadSmall(file, cancellation);
            if (text == null) { return null; }
            foreach (string line in Lines(text)) {
                string[] parts = line.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 1 && parts[0] == tool) { return parts[1]; }
            }
            return null;
        }

        private static string? Word(string? line, int index) {
            string[]? parts = line?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            return parts != null && parts.Length > index ? parts[index] : null;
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
