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
            // The generated shell hooks always lead with "prompt". Keep the full command tree for
            // discovery, completion and any invocation with leading global options.
            bool drawingPrompt = arguments.Count > 0 && arguments[0] == "prompt";
            var line = new CmonCommandLine(output, error, executable, drawingPrompt);
            ParseResult result = line.App.Parse(drawingPrompt ? arguments : Applications.AppCatalog.Route(line.App, arguments));
            if (result.Command == line.Prompt && result.Errors.Count > 0 && !result.HelpRequested && !result.VersionRequested) {
                // A broken prompt still leaves the shell usable: the prompt command writes a minimal marker.
                foreach (ParseError problem in result.Errors) { error.Write("cmon: " + Diagnostic(problem.Message) + "\n"); }
                output.Write(line.Fallback(result));
                return ExitCode.Failure;
            }
            line.App.HandleCancelKey = result.Command != line.Prompt && result.Command != line.Init && result.Command.Name != "launch";
            return line.App.InvokeAsync(result).GetAwaiter().GetResult();
        }

        internal static string Diagnostic(string text) => Rendering.TextSanitizer.Clean(text);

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
