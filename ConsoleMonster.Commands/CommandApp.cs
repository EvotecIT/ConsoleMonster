using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Help;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Localization;
using ConsoleMonster.Styling;
using ConsoleMonster.Output;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Commands {
    /// <summary>
    /// The root of a command-line tool. It parses the arguments, shows help drawn with ConsoleMonster, reports errors,
    /// runs the chosen command's action and turns the outcome into an exit code (<see cref="ExitCode"/>).
    /// </summary>
    /// <example>
    /// <code>
    /// var domain = new Argument&lt;string&gt;("domain") { Description = "The domain to check." };
    /// var depth = new Option&lt;int&gt;("--depth", "-d") { Description = "Levels of CNAMEs to follow.", DefaultValue = 2 };
    /// var scan = new Command("scan", "Checks the DNS records of a domain.") { domain, depth };
    /// scan.SetAction(context =&gt; Scan(context.GetValue(domain), context.GetValue(depth)));
    /// return await new CommandApp("dnscheck", "Checks DNS.") { scan }.RunAsync(args);
    /// </code>
    /// </example>
    public class CommandApp : Command {
        // "/?" is the Windows convention; scripts written for cmd.exe tools ask for help that way.
        private static readonly string[] HelpTokens = { "--help", "-h", "-?", "/?" };
        private readonly List<Func<CommandContext, Func<Task<int>>, Task<int>>> _middleware = new List<Func<CommandContext, Func<Task<int>>, Task<int>>>();

        /// <summary>Creates the application.</summary>
        /// <param name="name">The executable name shown in help and errors.</param>
        /// <param name="description">One sentence for the top of the help page.</param>
        public CommandApp(string name, string? description = null) : base(name, description) {
        }

        /// <summary>
        /// The version <c>--version</c> prints. Without one the application has no <c>--version</c> option; an option of
        /// that name added to the application, or to a subcommand, is an ordinary option.
        /// </summary>
        public string? Version { get; set; }

        /// <summary>Whether option, command and accepted-value names match regardless of case. Off by default.</summary>
        public bool IgnoreCase { get; set; }

        /// <summary>Whether <c>@file</c> reads more arguments from a file. On by default.</summary>
        public bool ResponseFiles { get; set; } = true;

        /// <summary>Whether <c>help scan</c> shows the help for <c>scan</c>, for applications with subcommands. On by default.</summary>
        public bool HelpCommand { get; set; } = true;

        /// <summary>Whether the first Ctrl+C cancels the running action instead of ending the process. On by default.</summary>
        public bool HandleCancelKey { get; set; } = true;

        /// <summary>
        /// Adds a <c>completion</c> command that writes the shell completion script for bash, zsh, fish or PowerShell
        /// (<see cref="CompletionScript"/>), and answers the <c>__complete</c> calls those scripts make. Off by default.
        /// </summary>
        public bool ShellCompletion {
            get => _completionCommand != null;
            set {
                if (value == ShellCompletion) { return; }
                if (value) {
                    var shell = new Argument<CompletionShell>("shell") { Description = "The shell: bash, zsh, fish or pwsh." };
                    var command = new Command("completion", "Writes the script that completes this command's names and values in a shell.") { shell };
                    command.Examples.Add(new CommandExample("source <(" + Name + " completion bash)", "bash, in ~/.bashrc"));
                    command.Examples.Add(new CommandExample(Name + " completion pwsh | Out-String | Invoke-Expression", "PowerShell, in $PROFILE"));
                    command.SetAction(context => {
                        WriteText(CompletionScript(context.GetValue(shell)));
                        return ExitCode.Success;
                    });
                    Add(command);
                    _completionCommand = command;
                } else {
                    RemoveCommand(_completionCommand!);
                    _completionCommand = null;
                }
            }
        }

        private Command? _completionCommand;

        /// <summary>
        /// Supplies values for options the command line did not give, for example from a configuration file. It receives
        /// the line read so far, with its values converted, and returns the option's values as text (or null). Supplied
        /// values convert and validate like typed ones and count as given.
        /// </summary>
        public Func<ParseResult, Option, IReadOnlyList<string>?>? ValueSource { get; set; }

        /// <summary>
        /// Adjusts a help page before it is drawn: groups, notes, extra examples. It receives the command and, when help
        /// was asked for on a command line, that line, so the page can follow options such as a language.
        /// </summary>
        public Action<HelpTopic, Command, ParseResult?>? HelpTopicCreated { get; set; }

        /// <summary>Where help and <c>--version</c> are written. Defaults to the current <see cref="Terminal"/> target.</summary>
        public ITerminalTarget? Output { get; set; }

        /// <summary>Where errors are written. Defaults to standard error.</summary>
        public ITerminalTarget? ErrorOutput { get; set; }

        // Parse errors follow the language of where they are written, as help follows the language of the output.
        internal WidgetLabels Labels => WidgetLabels.For((ErrorOutput ?? Terminal.ErrorTarget).Profile.Language);

        /// <summary>
        /// Handles an exception an action threw, returning the exit code. By default <see cref="PromptUnavailableException"/>
        /// is a usage error and anything else is drawn as an exception view with <see cref="ExitCode.Failure"/>.
        /// </summary>
        public Func<Exception, CommandContext, int>? ExceptionHandler { get; set; }

        /// <summary>
        /// Adds a step around every action, for policies chosen by options: output format, colour, logging. Call
        /// <c>next()</c> to continue; return without calling it to stop.
        /// </summary>
        /// <param name="middleware">The step.</param>
        /// <returns>This application.</returns>
        public CommandApp Use(Func<CommandContext, Func<Task<int>>, Task<int>> middleware) {
            _middleware.Add(middleware ?? throw new ArgumentNullException(nameof(middleware)));
            return this;
        }

        /// <summary>Sets <see cref="Version"/> from the entry assembly's informational version, without build metadata.</summary>
        /// <returns>This application.</returns>
        public CommandApp UseAssemblyVersion() {
            Assembly assembly = Assembly.GetEntryAssembly() ?? typeof(CommandApp).Assembly;
            string? version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? assembly.GetName().Version?.ToString();
            if (version != null) {
                int metadata = version.IndexOf('+');
                Version = metadata >= 0 ? version.Substring(0, metadata) : version;
            }
            return this;
        }

        internal bool IsHelpToken(string token) {
            StringComparison comparison = IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            foreach (string help in HelpTokens) {
                if (string.Equals(help, token, comparison)) { return true; }
            }
            return false;
        }

        internal static bool IsBuiltInName(string name) => Array.IndexOf(HelpTokens, name) >= 0;

        /// <summary>Reads a command line without running anything.</summary>
        /// <param name="arguments">The arguments, as the process received them.</param>
        /// <returns>The parsed line.</returns>
        public ParseResult Parse(IReadOnlyList<string> arguments) => new Parser(this).Parse(arguments ?? throw new ArgumentNullException(nameof(arguments)));

        /// <summary>Parses a line written as one string, split the way a POSIX shell splits words. Mainly for tests.</summary>
        /// <param name="commandLine">The command line, without the program name.</param>
        /// <returns>The parsed line.</returns>
        public ParseResult Parse(string commandLine) => Parse(Parser.SplitLine(commandLine ?? string.Empty, escapes: true).ToList());

        /// <summary>Runs the command line and returns the exit code.</summary>
        /// <param name="arguments">The arguments.</param>
        /// <returns>The exit code.</returns>
        public int Run(IReadOnlyList<string> arguments) => RunAsync(arguments).GetAwaiter().GetResult();

        /// <summary>Runs the command line and returns the exit code.</summary>
        /// <param name="arguments">The arguments.</param>
        /// <param name="cancellationToken">Cancels the action, together with Ctrl+C.</param>
        /// <returns>The exit code.</returns>
        public Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) => InvokeAsync(Parse(arguments), cancellationToken);

        /// <summary>The completion script for a shell. It calls this application by <see cref="Command.Name"/>, so the name must be on the path.</summary>
        /// <param name="shell">The shell.</param>
        /// <returns>The script, with Unix line endings.</returns>
        public string CompletionScript(CompletionShell shell) => CompletionScripts.Script(shell, Name);

        /// <summary>Runs a parsed line: help, the version, errors or the command's action.</summary>
        /// <param name="result">The parsed line.</param>
        /// <param name="cancellationToken">Cancels the action, together with Ctrl+C.</param>
        /// <returns>The exit code.</returns>
        public async Task<int> InvokeAsync(ParseResult result, CancellationToken cancellationToken = default) {
            if (result == null) { throw new ArgumentNullException(nameof(result)); }
            if (result.App != this) { throw new ArgumentException("The result was parsed by another application.", nameof(result)); }
            if (ShellCompletion && result.Tokens.Count > 0 && result.Tokens[0] == CompletionScripts.Directive) {
                WriteText(CompletionScripts.Lines(Complete(result.Tokens.Skip(1).ToList())));
                return ExitCode.Success;
            }
            if (result.HelpRequested) {
                WriteOut(new HelpView(CommandHelp.CreateTopic(result.Command, result)));
                return ExitCode.Success;
            }
            if (result.VersionRequested) {
                WriteOut(TextBlock.Plain(Version ?? string.Empty));
                return ExitCode.Success;
            }
            if (result.Errors.Count > 0) {
                WriteErrors(result);
                return ExitCode.Usage;
            }
            if (result.Command.Action == null) {
                // A command that only groups others shows what it holds.
                WriteOut(new HelpView(CommandHelp.CreateTopic(result.Command, result)));
                return ExitCode.Success;
            }

            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            ConsoleCancelEventHandler? handler = null;
            int presses = 0;
            if (HandleCancelKey) {
                handler = (_, e) => {
                    // The first Ctrl+C asks the action to stop, even when the caller has already cancelled it; a second
                    // one ends the process as usual.
                    if (Interlocked.Increment(ref presses) > 1) { return; }
                    e.Cancel = true;
                    cancel.Cancel();
                };
                try { Console.CancelKeyPress += handler; } catch (Exception problem) when (problem is PlatformNotSupportedException || problem is InvalidOperationException) { handler = null; }
            }
            var context = new CommandContext(result, cancel.Token);
            try {
                int code = await Pipeline(context, 0).ConfigureAwait(false);
                // An action that returns after cancellation still reports it, so scripts can tell a stopped run from a finished one.
                return cancel.IsCancellationRequested ? ExitCode.Cancelled : code;
            } catch (OperationCanceledException) when (cancel.IsCancellationRequested) {
                return ExitCode.Cancelled;
            } catch (Exception problem) when (ExceptionHandler != null) {
                return ExceptionHandler(problem, context);
            } catch (PromptUnavailableException problem) {
                WriteError(problem.Message);
                return ExitCode.Usage;
            } catch (Exception problem) {
                WriteErrorWidget(new ExceptionView(problem) { ShowSource = false });
                return ExitCode.Failure;
            } finally {
                if (handler != null) { Console.CancelKeyPress -= handler; }
            }
        }

        private Task<int> Pipeline(CommandContext context, int index) {
            if (index < _middleware.Count) { return _middleware[index](context, () => Pipeline(context, index + 1)); }
            return context.Command.Action!(context);
        }

        /// <summary>Writes the problems in a parsed line and how to get help, to <see cref="ErrorOutput"/>.</summary>
        /// <param name="result">The parsed line.</param>
        public void WriteErrors(ParseResult result) {
            if (result == null) { throw new ArgumentNullException(nameof(result)); }
            var list = new StatusList();
            foreach (ParseError error in result.Errors) { list.Add(Markup.Escape(error.Message), StatusKind.Fail); }
            WriteErrorWidget(list);
            using (ParseText.Use(this)) { WriteErrorWidget(TextBlock.Plain(ParseText.HelpHint(result.Command.ToString()))); }
        }

        /// <summary>Writes one error message to <see cref="ErrorOutput"/>, the way parse errors are written.</summary>
        /// <param name="message">The plain message.</param>
        public void WriteError(string message) => WriteErrorWidget(new StatusList().Add(Markup.Escape(message ?? string.Empty), StatusKind.Fail));

        // Scripts and completion answers are written as they are, without wrapping or markup.
        private void WriteText(string text) {
            ITerminalTarget target = Output ?? Terminal.Target;
            // A target without a writer is the process console.
            if (target.Writer == null) {
                Console.Out.Write(text);
                Console.Out.Flush();
                return;
            }
            target.Writer.Write(text);
            target.Writer.Flush();
        }

        private void WriteOut(IWidget widget) {
            if (Output == null) { Terminal.Write(widget); return; }
            using (Terminal.Use(Output)) { Terminal.Write(widget); }
        }

        private void WriteErrorWidget(IWidget widget) {
            if (ErrorOutput == null) { Terminal.WriteError(widget); return; }
            using (Terminal.Use(ErrorOutput)) { Terminal.Write(widget); }
        }

        /// <summary>Suggestions for the last word of a partly typed command line, for shell completion.</summary>
        /// <param name="arguments">The words so far; the last one is the word being completed and may be empty.</param>
        /// <returns>The suggestions, in order.</returns>
        public IReadOnlyList<CompletionItem> Complete(IReadOnlyList<string> arguments) => Completion.Complete(this, arguments ?? throw new ArgumentNullException(nameof(arguments)));
    }
}
