using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace ConsoleMonster.CLI.Prompt {
    /// <summary>The script each shell loads to draw its prompt with <c>cmon prompt</c>.</summary>
    internal static class ShellInit {
        /// <summary>The script for a shell, calling the given executable and, when given, a prompt theme file.</summary>
        internal static string Script(PromptShell shell, string executable, string? config) {
            string resource = shell switch {
                PromptShell.Bash => "cmon.bash",
                PromptShell.Zsh => "cmon.zsh",
                PromptShell.Fish => "cmon.fish",
                PromptShell.Nu => "cmon.nu",
                PromptShell.Cmd => "cmon.lua",
                _ => throw new FormatException("cmon init needs a shell: bash, zsh, fish, nu or cmd.")
            };
            string template = Read(resource);
            string configArguments = config == null ? string.Empty : " --config " + Quote(shell, config, argument: true);
            if (shell == PromptShell.Cmd) {
                return template.Replace("::CMON::", Lua(executable)).Replace("::CONFIG::", Lua(configArguments));
            }
            return template.Replace("::CMON::", Quote(shell, executable, argument: false)).Replace("::CONFIG::", configArguments);
        }

        // A literal word in the shell's syntax.
        internal static string Quote(PromptShell shell, string text, bool argument) {
            switch (shell) {
                case PromptShell.Bash:
                case PromptShell.Zsh:
                    return "'" + text.Replace("'", "'\\''") + "'";
                case PromptShell.Fish:
                    return "'" + text.Replace("\\", "\\\\").Replace("'", "\\'") + "'";
                case PromptShell.Nu:
                    return "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
                case PromptShell.Cmd:
                    // cmd has no escape for a double quote inside quotes, and paths cannot contain one.
                    if (text.IndexOf('"') >= 0) { throw new FormatException("A path for cmd cannot contain a double quote."); }
                    return "\"" + text + "\"";
                default:
                    return text;
            }
        }

        private static string Lua(string text) {
            var result = new StringBuilder("\"");
            foreach (char c in text) {
                switch (c) {
                    case '\\': result.Append("\\\\"); break;
                    case '"': result.Append("\\\""); break;
                    case '\n': result.Append("\\n"); break;
                    case '\r': result.Append("\\r"); break;
                    default: result.Append(c); break;
                }
            }
            return result.Append('"').ToString();
        }

        private static string Read(string name) {
            Assembly assembly = typeof(ShellInit).Assembly;
            using Stream stream = assembly.GetManifestResourceStream("ConsoleMonster.CLI.Prompt.Init." + name)
                ?? throw new InvalidOperationException("The " + name + " script is missing from the build.");
            using var reader = new StreamReader(stream, new UTF8Encoding(false));
            return reader.ReadToEnd().Replace("\r\n", "\n");
        }
    }
}
