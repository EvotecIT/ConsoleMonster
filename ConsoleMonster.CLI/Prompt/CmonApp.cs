using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Commands;
using ConsoleMonster.Prompts;
using ConsoleMonster.Styling;

namespace ConsoleMonster.CLI.Prompt {
    /// <summary>Runs <c>cmon</c> and draws its prompts.</summary>
    internal static class CmonApp {
        /// <summary>Runs the command and returns the process exit code.</summary>
        internal static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter error, string executable) {
            var line = new CmonCommandLine(output, error, executable);
            ParseResult result = line.App.Parse(arguments);
            if (result.Command == line.Prompt && result.Errors.Count > 0 && !result.HelpRequested) {
                // A broken prompt still leaves the shell usable: the prompt command writes a minimal marker.
                foreach (ParseError problem in result.Errors) { error.Write("cmon: " + problem.Message + "\n"); }
                output.Write(Fallback(arguments));
                return ExitCode.Failure;
            }
            return line.App.InvokeAsync(result).GetAwaiter().GetResult();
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
