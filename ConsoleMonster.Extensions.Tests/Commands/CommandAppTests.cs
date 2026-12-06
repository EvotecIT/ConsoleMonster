using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Commands;
using ConsoleMonster.Help;
using ConsoleMonster.Interactive;
using ConsoleMonster.Output;
using Xunit;

namespace ConsoleMonster.Extensions.Tests.Commands {
    public sealed class CommandAppTests {
        private sealed class Run {
            public readonly StringWriter Out = new StringWriter();
            public readonly StringWriter Error = new StringWriter();

            public Run(CommandApp app) {
                app.Output = new WriterTarget(Out, 100);
                app.ErrorOutput = new WriterTarget(Error, 100);
                app.HandleCancelKey = false;
            }
        }

        private enum Mode { Fast, Thorough }

        private static (CommandApp App, Command Scan, Run Run) Tool(Func<CommandContext, Task<int>>? action = null) {
            var domain = new Argument<string>("domain") { Description = "The domain to check." };
            var mode = new Option<Mode>("--mode", "-m") { Description = "How hard to look.", DefaultValue = Mode.Fast, Group = "Checks" };
            var secret = new Option<string>("--internal") { Hidden = true };
            var scan = new Command("scan", "Checks a domain.") { domain, mode, secret };
            scan.Examples.Add(new CommandExample("dnscheck scan example.org --mode thorough", "Look everywhere"));
            scan.Action = action ?? (_ => Task.FromResult(ExitCode.Success));
            var app = new CommandApp("dnscheck", "Checks DNS.") { new Option<bool>("--no-color") { Recursive = true, Description = "Write without colour." }, scan, new Command("zone", "Works with zones.") { Hidden = true } };
            app.Version = "1.2.3";
            return (app, scan, new Run(app));
        }

        [Fact]
        public async Task HelpPageListsWhatTheCommandAcceptsWithItsDefaultsAndExamples() {
            var (app, _, run) = Tool();

            int code = await app.RunAsync(new[] { "scan", "--help" });

            string text = run.Out.ToString();
            Assert.Equal(ExitCode.Success, code);
            foreach (string expected in new[] { "Checks a domain.", "dnscheck scan <domain> [options]", "<domain>", "-m, --mode <fast|thorough>", "fast", "Checks",
                "--no-color", "-h, --help", "Look everywhere", "dnscheck scan example.org --mode thorough" }) {
                Assert.Contains(expected, text);
            }
            Assert.DoesNotContain("--internal", text);
            Assert.DoesNotContain("--version", text);
            // The positional argument has its own section ahead of the options.
            Assert.True(text.IndexOf("Arguments", StringComparison.Ordinal) is int arguments && arguments >= 0
                && arguments < text.IndexOf("<domain>  ", StringComparison.Ordinal) && text.IndexOf("<domain>  ", StringComparison.Ordinal) < text.IndexOf("Options", StringComparison.Ordinal), text);
            Assert.Equal(string.Empty, run.Error.ToString());
        }

        [Fact]
        public async Task RootHelpListsVisibleCommandsAndVersionPrintsIt() {
            var (app, _, run) = Tool();

            Assert.Equal(ExitCode.Success, await app.RunAsync(Array.Empty<string>()));
            Assert.Equal(ExitCode.Success, await app.RunAsync(new[] { "--version" }));

            string text = run.Out.ToString();
            Assert.Contains("scan", text);
            Assert.Contains("--version", text);
            Assert.DoesNotContain("zone", text);
            Assert.EndsWith("1.2.3", text.TrimEnd());
        }

        [Fact]
        public void ACommandMayOwnAVersionOptionOfItsOwn() {
            var package = new Option<string>("--version");
            var app = new CommandApp("tool") { new Command("install") { package } };
            app.Version = "1.2.3";

            ParseResult install = app.Parse("install --version 2.0");

            Assert.Equal(("2.0", false), (install.GetValue(package), install.VersionRequested));
            Assert.True(app.Parse("--version").VersionRequested);
        }

        [Fact]
        public async Task UsageErrorsGoToStandardErrorWithExitCodeTwo() {
            var (app, _, run) = Tool(_ => throw new InvalidOperationException("must not run"));

            int code = await app.RunAsync(new[] { "scan", "--mod", "fast" });

            Assert.Equal(ExitCode.Usage, code);
            Assert.Contains("Unknown option '--mod'. Did you mean '--mode'?", run.Error.ToString());
            Assert.Contains("Run 'dnscheck scan --help'", run.Error.ToString());
            Assert.Equal(string.Empty, run.Out.ToString());
        }

        [Fact]
        public async Task ActionOutcomesMapToTheSharedExitCodes() {
            async Task<(int Code, string Error)> Outcome(Func<CommandContext, Task<int>> action) {
                var (app, _, run) = Tool(action);
                int code = await app.RunAsync(new[] { "scan", "example.org" });
                return (code, run.Error.ToString());
            }

            Assert.Equal(7, (await Outcome(_ => Task.FromResult(7))).Code);
            var failure = await Outcome(_ => throw new IOException("disk full"));
            Assert.Equal(ExitCode.Failure, failure.Code);
            Assert.Contains("disk full", failure.Error);
            var prompt = await Outcome(_ => throw new PromptUnavailableException("Pass --mode to run unattended."));
            Assert.Equal((ExitCode.Usage, true), (prompt.Code, prompt.Error.Contains("Pass --mode to run unattended.")));
        }

        [Fact]
        public async Task CancellationStopsTheActionWithExitCode130() {
            var started = new TaskCompletionSource<bool>();
            var (app, _, _) = Tool(async context => {
                started.SetResult(true);
                await Task.Delay(Timeout.Infinite, context.CancellationToken);
                return ExitCode.Success;
            });
            using var cancel = new CancellationTokenSource();

            Task<int> running = app.RunAsync(new[] { "scan", "example.org" }, cancel.Token);
            await started.Task;
            cancel.Cancel();

            Assert.Equal(ExitCode.Cancelled, await running);
        }

        [Fact]
        public async Task MiddlewareWrapsTheActionInOrderAndCanStopIt() {
            var steps = new List<string>();
            var (app, scan, _) = Tool(context => { steps.Add("action:" + context.Items["format"]); return Task.FromResult(ExitCode.Success); });
            app.Use(async (context, next) => { steps.Add("outer"); context.Items["format"] = "json"; int code = await next(); steps.Add("outer-done"); return code; });
            app.Use((context, next) => context.ParseResult.GetValue(scan.Arguments.OfType<Argument<string>>().Single()) == "stop" ? Task.FromResult(42) : next());

            Assert.Equal(ExitCode.Success, await app.RunAsync(new[] { "scan", "example.org" }));
            Assert.Equal(42, await app.RunAsync(new[] { "scan", "stop" }));
            Assert.Equal(new[] { "outer", "action:json", "outer-done", "outer", "outer-done" }, steps);
        }

        [Fact]
        public void CompletionSuggestsCommandsOptionsAndValuesForTheWordBeingTyped() {
            var language = new Option<string>("--language").AcceptOnly("en", "pl", "de");
            var type = new ListArgument<string>("type") { Optional = true };
            type.Completions = context => new[] { new CompletionItem("users", detail: context.ParseResult.GetValue(language) ?? "en"), new CompletionItem("groups") };
            var report = new Command("report") { language, type, new Option<bool>("--open") };
            var app = new CommandApp("tool") { report, new Command("rescan") };

            Assert.Equal(new[] { "report", "rescan" }, app.Complete(new[] { "re" }).Select(c => c.Label));
            Assert.Equal(new[] { "--language", "--open", "--help" }, app.Complete(new[] { "report", "--" }).Select(c => c.Label));
            Assert.Equal(new[] { "--language", "--help" }, app.Complete(new[] { "report", "--open", "--" }).Select(c => c.Label));
            Assert.Equal(new[] { "pl" }, app.Complete(new[] { "report", "--language", "p" }).Select(c => c.Label));
            Assert.Equal(new[] { "--language=de" }, app.Complete(new[] { "report", "--language=d" }).Select(c => c.Label));
            CompletionItem users = app.Complete(new[] { "report", "--language", "pl", "u" }).Single();
            Assert.Equal(("users", "pl"), (users.Label, users.Detail));
        }

        private sealed class ScanSettings {
            public string Domain { get; set; } = string.Empty;
            public int Depth { get; set; } = 3;
            public IReadOnlyList<string> Servers { get; set; } = new[] { "1.1.1.1" };
        }

        [Fact]
        public async Task BoundSettingsTakeTheirDefaultsFromTheClassAndCanRejectTheRun() {
            var binding = new CommandBinding<ScanSettings>(new Command("scan"));
            binding.Argument<string>("domain", "The domain.", true, (s, v) => s.Domain = v);
            binding.Option(new[] { "--depth", "-d" }, "Levels.", "levels", s => s.Depth, (s, v) => s.Depth = v);
            binding.ListOption<string>(new[] { "--server" }, "Servers.", "address", s => s.Servers, (s, v) => s.Servers = v);
            ScanSettings? seen = null;
            binding.SetAction((_, settings) => { seen = settings; return Task.FromResult(ExitCode.Success); }, s => s.Depth > 10 ? "--depth cannot be above 10." : null);
            var app = new CommandApp("tool") { binding.Command };
            var run = new Run(app);

            Assert.Equal(ExitCode.Success, await app.RunAsync(new[] { "scan", "example.org" }));
            Assert.Equal(("example.org", 3, "1.1.1.1"), (seen!.Domain, seen.Depth, string.Join(",", seen.Servers)));
            Assert.Equal(ExitCode.Success, await app.RunAsync(new[] { "scan", "example.org", "-d", "5", "--server", "a", "--server", "b" }));
            Assert.Equal((5, "a,b"), (seen.Depth, string.Join(",", seen.Servers)));
            Assert.Equal(ExitCode.Usage, await app.RunAsync(new[] { "scan", "example.org", "-d", "11" }));
            Assert.Contains("--depth cannot be above 10.", run.Error.ToString());
            Assert.Contains("levels", app.Parse("scan --help").Command.Options.Select(o => o.ValueName));
        }

        [Fact]
        public void HelpTopicCarriesTheModelForOtherRenderers() {
            var (app, scan, _) = Tool();
            app.HelpTopicCreated = (topic, command, line) => topic.Notes.Add("Seen " + command.Name + (line == null ? string.Empty : " from a line"));

            HelpTopic topic = CommandHelp.CreateTopic(scan);

            Assert.Equal("dnscheck scan", topic.Name);
            Assert.Equal("dnscheck", topic.CommandLine!.Program);
            // Renderers put one dash before a named parameter, so --mode is stored as -mode.
            Assert.Equal(new[] { "-mode", "-no-color", "-help" }, topic.Parameters.Select(p => p.Name));
            HelpValue domain = topic.CommandLine.Values.Single();
            Assert.Equal(("Arguments", "<domain>", "The domain to check.", true), (topic.CommandLine.ValuesHeading, domain.Name, domain.Description, domain.Required));
            Assert.Equal("Seen scan", topic.Notes.Single());
        }

        [Fact]
        public async Task ShellCompletionAnswersTheScriptsAndWritesEachShellsScript() {
            var (app, _, run) = Tool();

            Assert.Equal(ExitCode.Usage, await app.RunAsync(new[] { "__complete", "sc" }));
            app.ShellCompletion = true;
            run.Out.GetStringBuilder().Clear();

            Assert.Equal(ExitCode.Success, await app.RunAsync(new[] { "__complete", "scan", "x", "--m" }));
            Assert.Equal("--mode\tHow hard to look.\n", run.Out.ToString());
            run.Out.GetStringBuilder().Clear();
            Assert.Equal(ExitCode.Success, await app.RunAsync(new[] { "__complete", "co" }));
            Assert.Equal("completion\tWrites the script that completes this command's names and values in a shell.\n", run.Out.ToString());

            foreach ((string shell, string registers) in new[] {
                ("bash", "complete -o default -F _dnscheck_complete dnscheck"),
                ("zsh", "compdef _dnscheck_complete dnscheck"),
                ("fish", "complete -c dnscheck -f -a '(_dnscheck_complete)'"),
                ("pwsh", "Register-ArgumentCompleter -Native -CommandName 'dnscheck', 'dnscheck.exe'") }) {
                run.Out.GetStringBuilder().Clear();
                Assert.Equal(ExitCode.Success, await app.RunAsync(new[] { "completion", shell }));
                Assert.Contains(registers, run.Out.ToString());
                Assert.Contains("__complete", run.Out.ToString());
                Assert.DoesNotContain("\r", run.Out.ToString());
            }

            app.ShellCompletion = false;
            Assert.Equal(new[] { "scan" }, app.Subcommands.Where(c => !c.Hidden).Select(c => c.Name));
        }

        [Fact]
        public void BashCompletionJoinsAnOptionValueSplitAtTheSeparator() {
            if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)) { return; }
            var (app, _, _) = Tool();
            string folder = Path.Combine(Path.GetTempPath(), "cm-completion-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try {
                string script = Path.Combine(folder, "test.bash");
                // A stand-in for the program records what the script asked and answers like "__complete" does.
                File.WriteAllText(script, app.CompletionScript(CompletionShell.Bash) + "\n"
                    + "dnscheck() { printf '%s\\n' \"$@\" > \"" + folder + "/asked\"; printf -- '--mode=thorough\\tLook everywhere\\n--mode=server[1]\\n'; }\n"
                    + "complete_line() { COMP_LINE=\"$1\"; COMP_POINT=${#1}; shift; COMP_WORDS=(\"$@\"); COMP_CWORD=$(($# - 1)); _dnscheck_complete; printf '%s\\n' \"${COMPREPLY[@]}\"; }\n"
                    + "complete_line 'dnscheck scan --mode=th' dnscheck scan --mode = th\n"
                    // The same option split at a colon, and a value with a colon of its own.
                    + "dnscheck() { printf -- '--mode:thorough\\n'; }\n"
                    + "complete_line 'dnscheck scan --mode:th' dnscheck scan --mode : th\n"
                    + "dnscheck() { printf -- 'server:8080\\n'; }\n"
                    + "complete_line 'dnscheck scan server:80' dnscheck scan server : 80\n");
                // A file the second answer would match as a pattern; the answer must stay as written.
                File.WriteAllText(Path.Combine(folder, "--mode=server1"), string.Empty);
                var start = new System.Diagnostics.ProcessStartInfo("bash", "--norc --noprofile \"" + script + "\"") { RedirectStandardOutput = true, UseShellExecute = false, WorkingDirectory = folder };
                using var process = System.Diagnostics.Process.Start(start)!;
                string offered = process.StandardOutput.ReadToEnd();
                process.WaitForExit();

                // Escaped for the command line, so accepting it keeps it one word.
                Assert.Equal("thorough\nserver\\[1\\]\nthorough\n8080\n", offered);
                Assert.Equal("__complete\nscan\n--mode=th\n", File.ReadAllText(Path.Combine(folder, "asked")));
            } finally {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task CompletionReceivesAnUnfinishedResponseFileWordAsTyped() {
            var target = new Argument<string>("target") { Completions = context => new[] { new CompletionItem(context.WordToComplete + "-seen") } };
            var app = new CommandApp("tool") { new Command("load") { target } };
            var run = new Run(app);
            app.ShellCompletion = true;

            Assert.Equal(ExitCode.Success, await app.RunAsync(new[] { "__complete", "load", "@missing" }));

            Assert.Equal("@missing-seen\n", run.Out.ToString());
            Assert.Equal(string.Empty, run.Error.ToString());
        }

        [Fact]
        public void CompletionDoesNotReadAResponseFileEarlierOnTheLine() {
            string file = Path.Combine(Path.GetTempPath(), "cm-response-" + Guid.NewGuid().ToString("N") + ".rsp");
            File.WriteAllText(file, "--force");
            try {
                var app = new CommandApp("tool") { new Command("load") { new Option<bool>("--force") } };

                Assert.Contains("--force", app.Complete(new[] { "load", "@" + file, "--" }).Select(c => c.Label));
            } finally {
                File.Delete(file);
            }
        }
    }
}