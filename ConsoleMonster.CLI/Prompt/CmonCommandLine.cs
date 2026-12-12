using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConsoleMonster.Commands;
using ConsoleMonster.Output;

namespace ConsoleMonster.CLI.Prompt {
    /// <summary>
    /// The <c>cmon</c> command line: <c>prompt</c> draws one prompt and <c>init</c> writes a shell's setup script.
    /// <c>view</c> opens documents. Help,
    /// errors, <c>--version</c> and exit codes come from ConsoleMonster.Commands.
    /// </summary>
    internal sealed class CmonCommandLine {
        private readonly Option<PromptShell> _shell = new Option<PromptShell>("--shell") {
            Description = "The shell that shows the prompt, which decides how the text is escaped: plain, bash, zsh, fish, nu or cmd.",
            ValueName = "name",
            Parser = PromptRequest.ParseShell,
            DefaultValue = PromptShell.Plain,
            Completions = _ => Names("plain", "bash", "zsh", "fish", "nu", "cmd")
        };
        private readonly Option<PromptPart> _part = new Option<PromptPart>("--part") {
            Description = "Which part to write: full, left, right, or split for both sides separated by U+001F.",
            ValueName = "part",
            Parser = PromptRequest.Choice<PromptPart>,
            DefaultValue = PromptPart.Full,
            Completions = _ => Names("full", "left", "right", "split")
        };
        private readonly Option<int?> _status = new Option<int?>("--status") {
            Description = "The exit status of the last command.",
            ValueName = "code",
            Parser = text => PromptRequest.Number(text, int.MinValue)
        };
        private readonly Option<int> _duration = new Option<int>("--duration") {
            Description = "How long the last command ran, in milliseconds.",
            ValueName = "ms",
            Parser = text => PromptRequest.Number(text, 0)
        };
        private readonly Option<int> _jobs = new Option<int>("--jobs") {
            Description = "How many background jobs the shell has.",
            ValueName = "count",
            Parser = text => PromptRequest.Number(text, 0)
        };
        private readonly Option<int?> _width = new Option<int?>("--width") {
            Description = "The terminal width in columns. An empty value keeps the detected width.",
            ValueName = "columns",
            // An empty value (an unset COLUMNS) keeps the detected width.
            Parser = text => text.Length == 0 ? (int?)null : PromptRequest.Number(text, 1)
        };
        private readonly Option<bool> _transient = new Option<bool>("--transient") {
            Description = "Writes the transient prompt that replaces the prompt above a finished command."
        };
        private readonly Option<string?> _config = new Option<string?>("--config") {
            Description = "A prompt theme file to use instead of the saved prompt.",
            ValueName = "file",
            Parser = PromptRequest.Text
        };
        private readonly Option<string?> _path = new Option<string?>("--path") {
            Description = "The current directory, when the shell's differs from the process's.",
            ValueName = "dir",
            Parser = PromptRequest.Text
        };
        private readonly Option<Version?> _shellVersion = new Option<Version?>("--shell-version") {
            Description = "The shell's version text, such as 5.2.21(1)-release.",
            ValueName = "text",
            Parser = PromptRequest.Version
        };
        private readonly Option<bool> _gitBranchOnly = new Option<bool>("--git-branch-only") {
            Description = "Show only the Git branch or detached commit, skipping status and tracking checks."
        };
        private readonly Option<bool> _explain = new Option<bool>("--explain") {
            Description = "Lists each segment's value and how long it took, on standard error."
        };
        private readonly Argument<PromptShell> _initShell = new Argument<PromptShell>("shell") {
            Description = "bash, zsh, fish, nu or cmd.",
            // Plain is a way to write a prompt, not a shell with a setup script.
            Parser = text => {
                PromptShell shell = PromptRequest.ParseShell(text);
                if (shell == PromptShell.Plain) { throw new FormatException("'" + text + "' is not one of: bash, zsh, fish, nu, cmd."); }
                return shell;
            },
            Completions = _ => Names("bash", "zsh", "fish", "nu", "cmd")
        };

        private static IEnumerable<CompletionItem> Names(params string[] names) => names.Select(name => new CompletionItem(name));
        private readonly Option<string?> _initConfig = new Option<string?>("--config") {
            Description = "A prompt theme file for the script to use.",
            ValueName = "file.prompt.json",
            Parser = PromptRequest.Text
        };

        /// <summary>Builds the command line.</summary>
        /// <param name="output">Where prompts, scripts, help and the version go.</param>
        /// <param name="error">Where problems go.</param>
        /// <param name="executable">The path the init scripts call.</param>
        /// <param name="drawingPrompt">Skip unrelated application options during shell redraws.</param>
        internal CmonCommandLine(TextWriter output, TextWriter error, string executable, bool drawingPrompt = false) {
            Prompt = new Command("prompt", "Draws one prompt. The init scripts call this for you.") {
                _shell, _part, _status, _duration, _jobs, _width, _transient, _config, _path, _shellVersion, _gitBranchOnly, _explain
            };
            Prompt.SetAction(context => {
                PromptRequest request = Request(context.ParseResult);
                output.Write(CmonApp.Prompt(request, message => error.Write("cmon: " + CmonApp.Diagnostic(message) + "\n"), DateTimeOffset.Now));
                return ExitCode.Success;
            });

            Init = new Command("init", "Writes the script that makes the shell draw the ConsoleMonster prompt.") { _initShell, _initConfig };
            Init.Examples.Add(new CommandExample("eval \"$(cmon init bash)\"", "bash"));
            Init.Examples.Add(new CommandExample("cmon init fish | source", "fish"));
            Init.SetAction(context => {
                string? config = context.GetValue(_initConfig);
                if (config != null) {
                    config = Path.GetFullPath(config);
                    if (!File.Exists(config)) { throw new FileNotFoundException("The prompt theme file does not exist: " + config); }
                }
                output.Write(ShellInit.Script(context.GetValue(_initShell), executable, config));
                return ExitCode.Success;
            });

            App = new CommandApp("cmon", "ConsoleMonster terminal applications and shell prompts.") { Prompt, Init };
            if (!drawingPrompt) { Applications.AppCatalog.Register(App); }
            App.Version = CmonApp.Version;
            App.ShellCompletion = true;
            // A prompt runs before every command line: it must not read files named by @ or stop on Ctrl+C.
            App.ResponseFiles = false;
            App.Output = new WriterTarget(output);
            App.ErrorOutput = new WriterTarget(error);
            App.ExceptionHandler = (problem, context) => {
                error.Write("cmon: " + CmonApp.Diagnostic(problem.Message) + "\n");
                error.Flush();
                if (context.Command == Prompt) { output.Write(Fallback(context.ParseResult)); }
                return ExitCode.Failure;
            };
        }

        /// <summary>The application.</summary>
        internal CommandApp App { get; }

        /// <summary>The <c>prompt</c> command.</summary>
        internal Command Prompt { get; }

        /// <summary>The <c>init</c> command.</summary>
        internal Command Init { get; }

        /// <summary>
        /// What a prompt that could not be drawn writes, so the shell stays usable: a minimal marker, followed by the
        /// separator and an empty right side when the line asked for both sides in any spelling (<c>--part=split</c> too).
        /// </summary>
        internal string Fallback(ParseResult result) => result.GetValue(_part) == PromptPart.Split ? "> " + PromptHost.Separator : "> ";

        /// <summary>The prompt request a parsed <c>prompt</c> line describes.</summary>
        internal PromptRequest Request(ParseResult result) => new PromptRequest(
            result.GetValue(_shell), result.GetValue(_part), result.GetValue(_status),
            TimeSpan.FromMilliseconds(result.GetValue(_duration)), result.GetValue(_jobs), result.GetValue(_width),
            result.GetValue(_transient), result.GetValue(_config), result.GetValue(_path), result.GetValue(_shellVersion),
            result.GetValue(_explain), result.GetValue(_gitBranchOnly));
    }
}
