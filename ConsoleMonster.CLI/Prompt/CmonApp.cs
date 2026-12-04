using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Prompts;
using ConsoleMonster.Styling;

namespace ConsoleMonster.CLI.Prompt {
    /// <summary>The <c>cmon</c> command line: <c>prompt</c> draws one prompt and <c>init</c> writes a shell's setup script.</summary>
    internal static class CmonApp {
        internal const string Usage =
            "Usage:\n" +
            "  cmon init <bash|zsh|fish|nu|cmd> [--config <file.prompt.json>]\n" +
            "      Writes the script that makes the shell draw the ConsoleMonster prompt.\n" +
            "  cmon prompt [--shell <name>] [--part full|left|right|split] [--status <code>] [--duration <ms>]\n" +
            "              [--jobs <count>] [--width <columns>] [--transient] [--config <file>] [--path <dir>]\n" +
            "              [--shell-version <text>] [--explain]\n" +
            "      Draws one prompt. The init scripts call this for you. --explain lists each segment's value and time\n" +
            "      on standard error.\n" +
            "  cmon --version\n";

        /// <summary>Runs the command and returns the process exit code.</summary>
        internal static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter error, string executable) {
            if (arguments.Count == 0 || arguments[0] == "--help" || arguments[0] == "-h" || arguments[0] == "help") {
                (arguments.Count == 0 ? error : output).Write(Usage);
                return arguments.Count == 0 ? 2 : 0;
            }
            if (arguments[0] == "--version") {
                output.Write(Version + "\n");
                return 0;
            }
            try {
                switch (arguments[0]) {
                    case "prompt": {
                        PromptRequest request = PromptRequest.Parse(arguments.Skip(1).ToList());
                        output.Write(Prompt(request, message => error.Write("cmon: " + message + "\n"), DateTimeOffset.Now));
                        return 0;
                    }
                    case "init": {
                        if (arguments.Count < 2) { throw new FormatException("cmon init needs a shell: bash, zsh, fish, nu or cmd."); }
                        PromptShell shell = PromptRequest.ParseShell(arguments[1]);
                        string? config = null;
                        for (int i = 2; i < arguments.Count; i++) {
                            if (arguments[i] == "--config" && i + 1 < arguments.Count && arguments[i + 1].Length > 0) { config = Path.GetFullPath(arguments[++i]); }
                            else { throw new FormatException("Unknown option '" + arguments[i] + "'."); }
                        }
                        if (config != null && !File.Exists(config)) { throw new FileNotFoundException("The prompt theme file does not exist: " + config); }
                        output.Write(ShellInit.Script(shell, executable, config));
                        return 0;
                    }
                    default:
                        throw new FormatException("Unknown command '" + arguments[0] + "'.\n" + Usage);
                }
            } catch (Exception problem) when (problem is FormatException || problem is IOException || problem is UnauthorizedAccessException || problem is ArgumentException) {
                error.Write("cmon: " + problem.Message + "\n");
                // A broken prompt still leaves the shell usable: the prompt command writes a minimal marker.
                if (arguments[0] == "prompt") { output.Write(Fallback(arguments)); }
                return 1;
            }
        }

        /// <summary>
        /// What a prompt that could not be drawn writes, so the shell stays usable: a minimal marker, followed by the
        /// separator and an empty right side when the shell asked for both sides.
        /// </summary>
        internal static string Fallback(IReadOnlyList<string> arguments) {
            for (int i = 0; i + 1 < arguments.Count; i++) {
                if (arguments[i] == "--part" && string.Equals(arguments[i + 1], "split", StringComparison.OrdinalIgnoreCase)) { return "> " + PromptHost.Separator; }
            }
            return "> ";
        }

        /// <summary>The escaped prompt text for the request.</summary>
        internal static string Prompt(PromptRequest request, Action<string> warning, DateTimeOffset now) {
            PromptConfiguration configuration = PromptHost.Configuration(request, warning);
            TerminalProfile profile = PromptHost.Profile(request);
            ITheme theme = PromptHost.Theme(profile);
            PromptContext context = PromptHost.Context(request, profile, theme, now);
            string text = PromptHost.Render(request, configuration, context, request.Explain ? warning : null);
            if (request.Part != PromptPart.Split) { return PromptHost.Escape(text, request.Shell); }
            int separator = text.IndexOf(PromptHost.Separator);
            return PromptHost.Escape(text.Substring(0, separator), request.Shell) + PromptHost.Separator
                + PromptHost.Escape(text.Substring(separator + 1), request.Shell);
        }

        internal static string Version {
            get {
                string? informational = (Assembly.GetEntryAssembly() ?? typeof(CmonApp).Assembly).GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                if (informational == null) { return "unknown"; }
                int metadata = informational.IndexOf('+');
                return metadata >= 0 ? informational.Substring(0, metadata) : informational;
            }
        }
    }
}
