using System;
using System.Globalization;
using System.Linq;

namespace ConsoleMonster.CLI.Prompt {
    /// <summary>The shells whose prompt text <c>cmon prompt</c> can write.</summary>
    internal enum PromptShell {
        Plain,
        Bash,
        Zsh,
        Fish,
        Nu,
        Cmd
    }

    /// <summary>Which part of the prompt to write.</summary>
    internal enum PromptPart {
        /// <summary>Everything, with compact right segments placed by cursor movement.</summary>
        Full,
        /// <summary>The left prompt and input marker, for shells that draw the right prompt themselves.</summary>
        Left,
        /// <summary>Only the compact layout's right segments.</summary>
        Right,
        /// <summary>The left part, a unit separator (U+001F) and the right part, from one evaluation.</summary>
        Split
    }

    /// <summary>The arguments of <c>cmon prompt</c>: what the shell knows about the last command and the terminal.</summary>
    internal sealed class PromptRequest {
        internal PromptRequest(PromptShell shell = PromptShell.Plain, PromptPart part = PromptPart.Full, int? status = null, TimeSpan duration = default,
            int jobs = 0, int? width = null, bool transient = false, string? config = null, string? path = null, Version? shellVersion = null,
            bool explain = false, bool gitBranchOnly = false) {
            Shell = shell;
            Part = part;
            Status = status;
            Duration = duration;
            Jobs = jobs;
            Width = width;
            Transient = transient;
            Config = config;
            Path = path;
            ShellVersion = shellVersion;
            Explain = explain;
            GitBranchOnly = gitBranchOnly;
        }

        public PromptShell Shell { get; }
        public PromptPart Part { get; }
        public int? Status { get; }
        public TimeSpan Duration { get; }
        public int Jobs { get; }
        public int? Width { get; }
        public bool Transient { get; }
        public string? Config { get; }
        public string? Path { get; }
        public Version? ShellVersion { get; }
        public bool Explain { get; }
        public bool GitBranchOnly { get; }

        internal static PromptShell ParseShell(string value) {
            switch (value.ToLowerInvariant()) {
                case "nushell": return PromptShell.Nu;
                case "clink": return PromptShell.Cmd;
                default: return Choice<PromptShell>(value);
            }
        }

        // The leading numbers of a shell's version text, such as 5.2.21 from "5.2.21(1)-release"; unreadable text leaves it unknown.
        internal static Version? Version(string text) {
            int end = 0;
            while (end < text.Length && (char.IsDigit(text[end]) || text[end] == '.')) { end++; }
            string[] parts = text.Substring(0, end).Trim('.').Split('.');
            if (parts.Length == 1 && parts[0].Length > 0) { parts = new[] { parts[0], "0" }; }
            return System.Version.TryParse(string.Join(".", parts.Take(4)), out Version? version) ? version : null;
        }

        internal static string Text(string value) {
            if (value.Length == 0) { throw new FormatException("A value is needed."); }
            return value;
        }

        internal static int Number(string value, int minimum) {
            // Shells report durations and widths as whole numbers; a fraction is truncated rather than refused.
            string whole = value.Split('.', ',')[0];
            if (!int.TryParse(whole, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) || number < minimum) {
                throw new FormatException("'" + value + "' is not a whole number" + (minimum == 0 ? " of zero or more" : minimum == 1 ? " above zero" : string.Empty) + ".");
            }
            return number;
        }

        internal static T Choice<T>(string value) where T : struct, System.Enum {
            if (System.Enum.TryParse(value, true, out T result) && System.Enum.IsDefined(typeof(T), result) && !int.TryParse(value, out _)) { return result; }
            throw new FormatException("'" + value + "' is not one of: " + string.Join(", ", System.Enum.GetNames(typeof(T))).ToLowerInvariant() + ".");
        }
    }
}
