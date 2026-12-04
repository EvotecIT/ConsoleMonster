using System;
using System.Collections.Generic;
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
        public PromptShell Shell { get; private set; } = PromptShell.Plain;
        public PromptPart Part { get; private set; } = PromptPart.Full;
        public int? Status { get; private set; }
        public TimeSpan Duration { get; private set; }
        public int Jobs { get; private set; }
        public int? Width { get; private set; }
        public bool Transient { get; private set; }
        public string? Config { get; private set; }
        public string? Path { get; private set; }
        public Version? ShellVersion { get; private set; }
        public bool Explain { get; private set; }

        internal static PromptRequest Parse(IReadOnlyList<string> arguments) {
            var request = new PromptRequest();
            for (int i = 0; i < arguments.Count; i++) {
                string name = arguments[i];
                switch (name) {
                    case "--shell": request.Shell = ParseShell(Value(arguments, ref i, name)); break;
                    case "--part": request.Part = Enum<PromptPart>(Value(arguments, ref i, name), name); break;
                    case "--status": request.Status = Number(Value(arguments, ref i, name), name, int.MinValue); break;
                    case "--duration": request.Duration = TimeSpan.FromMilliseconds(Number(Value(arguments, ref i, name), name, 0)); break;
                    case "--jobs": request.Jobs = Number(Value(arguments, ref i, name), name, 0); break;
                    case "--width":
                        // An empty value (an unset COLUMNS) keeps the detected width.
                        string width = Value(arguments, ref i, name, allowEmpty: true);
                        request.Width = width.Length == 0 ? (int?)null : Number(width, name, 1);
                        break;
                    case "--transient": request.Transient = true; break;
                    case "--explain": request.Explain = true; break;
                    case "--config": request.Config = Value(arguments, ref i, name); break;
                    case "--path": request.Path = Value(arguments, ref i, name); break;
                    case "--shell-version": request.ShellVersion = Version(Value(arguments, ref i, name, allowEmpty: true)); break;
                    default: throw new FormatException("Unknown option '" + name + "'.");
                }
            }
            return request;
        }

        internal static PromptShell ParseShell(string value) {
            switch (value.ToLowerInvariant()) {
                case "nushell": return PromptShell.Nu;
                case "clink": return PromptShell.Cmd;
                default: return Enum<PromptShell>(value, "--shell");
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

        private static string Value(IReadOnlyList<string> arguments, ref int index, string name, bool allowEmpty = false) {
            if (index + 1 >= arguments.Count || !allowEmpty && arguments[index + 1].Length == 0) { throw new FormatException(name + " needs a value."); }
            return arguments[++index];
        }

        private static int Number(string value, string name, int minimum) {
            // Shells report durations and widths as whole numbers; a fraction is truncated rather than refused.
            string whole = value.Split('.', ',')[0];
            if (!int.TryParse(whole, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) || number < minimum) {
                throw new FormatException(name + " needs a whole number" + (minimum == 0 ? " of zero or more" : minimum == 1 ? " above zero" : string.Empty) + ".");
            }
            return number;
        }

        private static T Enum<T>(string value, string name) where T : struct, System.Enum {
            if (System.Enum.TryParse(value, true, out T result) && System.Enum.IsDefined(typeof(T), result) && !int.TryParse(value, out _)) { return result; }
            throw new FormatException(name + " must be one of: " + string.Join(", ", System.Enum.GetNames(typeof(T))).ToLowerInvariant() + ".");
        }
    }
}
