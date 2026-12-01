using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Prompts {
    /// <summary>A snapshot shared by all shell prompt segments in one evaluation.</summary>
    public sealed class PromptContext {
        /// <summary>Creates a snapshot. All properties are fixed for the duration of a prompt evaluation.</summary>
        public PromptContext(string path, TerminalProfile terminal, ITheme theme, DateTimeOffset now,
            string? providerPath = null, string provider = "FileSystem", string? home = null, bool succeeded = true,
            int? exitCode = null, string? errorCategory = null, string? errorType = null, string? errorTarget = null,
            TimeSpan duration = default, long historyId = 0, string? user = null, string? host = null,
            bool elevated = false, bool ssh = false, int nesting = 0, bool debugging = false, int jobs = 0,
            string? edition = null, Version? version = null, IReadOnlyDictionary<string, string>? environment = null,
            string? loginUser = null, bool? isGitWorkTree = null) {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            Terminal = terminal ?? throw new ArgumentNullException(nameof(terminal));
            Theme = theme ?? throw new ArgumentNullException(nameof(theme));
            Now = now;
            ProviderPath = providerPath ?? path;
            Provider = provider;
            Home = home;
            Succeeded = succeeded;
            ExitCode = exitCode;
            ErrorCategory = errorCategory;
            ErrorType = errorType;
            ErrorTarget = errorTarget;
            Duration = duration;
            HistoryId = historyId;
            User = user;
            Host = host;
            Elevated = elevated;
            Ssh = ssh;
            Nesting = nesting;
            Debugging = debugging;
            Jobs = jobs;
            Edition = edition;
            Version = version;
            LoginUser = loginUser;
            IsGitWorkTree = isGitWorkTree;
            var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (environment != null) {
                foreach (KeyValuePair<string, string> pair in environment) { variables.Add(pair.Key, pair.Value); }
            }
            Environment = new ReadOnlyDictionary<string, string>(variables);
        }

        /// <summary>The display path in the current provider.</summary>
        public string Path { get; }
        /// <summary>The provider's resolved path.</summary>
        public string ProviderPath { get; }
        /// <summary>The location provider name.</summary>
        public string Provider { get; }
        /// <summary>Whether the current path belongs to the filesystem provider.</summary>
        public bool IsFileSystem => string.Equals(Provider, "FileSystem", StringComparison.OrdinalIgnoreCase);
        /// <summary>The latest recorded Git worktree result, or null until the provider has observed the location.</summary>
        public bool? IsGitWorkTree { get; }
        /// <summary>The user's home directory, if known.</summary>
        public string? Home { get; }
        /// <summary>Whether the last command succeeded.</summary>
        public bool Succeeded { get; }
        /// <summary>The last command's native exit code, if it was native.</summary>
        public int? ExitCode { get; }
        /// <summary>The category of the last command error.</summary>
        public string? ErrorCategory { get; }
        /// <summary>The exception type of the last command error.</summary>
        public string? ErrorType { get; }
        /// <summary>The last command error's target.</summary>
        public string? ErrorTarget { get; }
        /// <summary>The last completed command's execution time.</summary>
        public TimeSpan Duration { get; }
        /// <summary>The last completed command's history id.</summary>
        public long HistoryId { get; }
        /// <summary>The current user.</summary>
        public string? User { get; }
        /// <summary>The machine that hosts this shell.</summary>
        public string? Host { get; }
        /// <summary>The session's login user.</summary>
        public string? LoginUser { get; }
        /// <summary>Whether the shell is elevated or runs as root.</summary>
        public bool Elevated { get; }
        /// <summary>Whether the shell is an SSH session.</summary>
        public bool Ssh { get; }
        /// <summary>The current nested prompt level.</summary>
        public int Nesting { get; }
        /// <summary>Whether the debugger is stopped.</summary>
        public bool Debugging { get; }
        /// <summary>The number of running shell jobs.</summary>
        public int Jobs { get; }
        /// <summary>The shell edition.</summary>
        public string? Edition { get; }
        /// <summary>The shell version.</summary>
        public Version? Version { get; }
        /// <summary>The terminal settings and capabilities.</summary>
        public TerminalProfile Terminal { get; }
        /// <summary>The active palette and styles.</summary>
        public ITheme Theme { get; }
        /// <summary>The evaluation time, shared by all segments.</summary>
        public DateTimeOffset Now { get; }
        /// <summary>The environment variables made available to segments by the host.</summary>
        public IReadOnlyDictionary<string, string> Environment { get; }
    }
}
