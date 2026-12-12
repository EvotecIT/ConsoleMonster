using System;
using System.Diagnostics;
using System.IO;
using ConsoleMonster.Capabilities;
using ConsoleMonster.CLI.Prompt;
using ConsoleMonster.Prompts;
using ConsoleMonster.Styling;
using Xunit;

namespace ConsoleMonster.CLI.Tests.Prompt {
    public sealed class PromptHostTests {
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 6, 15, 14, 25, 0, TimeSpan.Zero);

        private static PromptConfiguration Compact => new PromptConfiguration(PromptStyle.Plain, PromptLayout.Compact,
            new[] { "path" }, new[] { "status", "time" }, null, false, false, null, null);

        private static PromptRequest Parse(params string[] arguments) {
            var line = new CmonCommandLine(TextWriter.Null, TextWriter.Null, "cmon");
            var command = new string[arguments.Length + 1];
            command[0] = "prompt";
            arguments.CopyTo(command, 1);
            ConsoleMonster.Commands.ParseResult result = line.App.Parse(command);
            Assert.Empty(result.Errors);
            return line.Request(result);
        }

        private static string Render(PromptConfiguration configuration, params string[] arguments) {
            PromptRequest request = Parse(arguments);
            var terminal = TerminalProfile.Fixed(80, 24, ColorDepth.Ansi16, GlyphTier.Basic)
                .WithCulture(System.Globalization.CultureInfo.InvariantCulture);
            var context = new PromptContext("/home/sam/work", terminal, Theme.Dark, Now, exitCode: request.Status,
                succeeded: request.Status.GetValueOrDefault() == 0, home: "/home/sam");
            return PromptHost.Render(request, configuration, context);
        }

        private static string Visible(string text) => System.Text.RegularExpressions.Regex.Replace(text, "\u001b\\[[0-9;]*[A-Za-z]", string.Empty);

        [Fact]
        public void SplitPartGivesTheRightSegmentsToTheShellInOneEvaluation() {
            string[] parts = Render(Compact, "--part", "split", "--status", "3").Split(PromptHost.Separator);

            Assert.Equal(2, parts.Length);
            Assert.Equal("~/work > ", Visible(parts[0]));
            Assert.Equal("FAIL 3 14:25", Visible(parts[1]).Trim());
            Assert.DoesNotContain("\u001b[s", parts[0]);
        }

        [Fact]
        public void FullPartPlacesCompactRightSegmentsBehindASavedCursor() {
            string text = Render(Compact, "--status", "3");

            int save = text.IndexOf("\u001b[s", StringComparison.Ordinal);
            Assert.True(save > 0 && text.EndsWith("\u001b[u", StringComparison.Ordinal));
            Assert.Equal("~/work > ", Visible(text.Substring(0, save)));
            Assert.Contains("FAIL 3", text.Substring(save));
        }

        [Fact]
        public void TwoLineLayoutKeepsTheRightSegmentsOnItsFirstLine() {
            var configuration = new PromptConfiguration(PromptStyle.Plain, PromptLayout.TwoLine, new[] { "path" }, new[] { "time" }, null, false, false, null, null);
            string[] parts = Render(configuration, "--part", "split").Split(PromptHost.Separator);

            string[] lines = Visible(parts[0]).Split('\n');
            Assert.Equal(2, lines.Length);
            Assert.StartsWith("~/work ", lines[0]);
            Assert.EndsWith(" 14:25", lines[0]);
            Assert.Equal("> ", lines[1]);
            Assert.Equal(string.Empty, parts[1]);
        }

        [Fact]
        public void TransientRequestKeepsTheFullPromptWhenTransientPromptsAreOff() {
            var transient = new PromptConfiguration(PromptStyle.Plain, PromptLayout.Compact, new[] { "path" }, null, Array.Empty<string>(), false, false, null, null);

            Assert.Equal("> ", Visible(Render(transient, "--transient")));
            Assert.Equal("~/work > ", Visible(Render(Compact, "--transient", "--part", "left")));
        }

        [Fact]
        public void OneShotBudgetAppliesOnlyWhereTheConfigurationSetsNone() {
            var configuration = new PromptConfiguration(PromptStyle.Plain, PromptLayout.Compact, new[] { "git", "dotnet" }, null, null, true, true,
                new System.Collections.Generic.Dictionary<string, PromptSegmentOptions> {
                    ["git"] = new PromptSegmentOptions(new System.Collections.Generic.Dictionary<string, string> { ["BudgetMilliseconds"] = "50", ["Stash"] = "true" })
                }, "$");

            PromptConfiguration result = PromptHost.ForShell(configuration);

            Assert.Equal(("50", "true"), (result.Segments["git"].Get("BudgetMilliseconds"), result.Segments["git"].Get("Stash")));
            Assert.Equal("400", result.Segments["dotnet"].Get("BudgetMilliseconds"));
            PromptConfiguration fast = PromptHost.ForShell(configuration, Parse("--git-branch-only").GitBranchOnly);
            Assert.Equal("true", fast.Segments["git"].Get("BranchOnly"));
            Assert.Empty(result.Segments["git"].Get("BranchOnly"));
            Assert.Empty(configuration.Segments["git"].Get("BranchOnly"));
            Assert.Equal(("$", false), (result.Marker, result.Hints));
        }

        [Fact]
        public void BashMarksEscapesAsNonPrinting() {
            string text = "\u001b[31mred\u001b[0m > \u001b[s  \u001b[33mFAIL\u001b[0m\u001b[u\u001b]133;A\u001b\\";

            Assert.Equal("\u0001\u001b[31m\u0002red\u0001\u001b[0m\u0002 > \u0001\u001b[s  \u001b[33mFAIL\u001b[0m\u001b[u\u0002\u0001\u001b]133;A\u001b\\\u0002",
                PromptHost.Escape(text, PromptShell.Bash));
        }

        [Fact]
        public void ZshMarksEscapesAndDoublesPercentSigns() {
            string text = "100% \u001b]7;file:///a%20b\u0007\u001b[1m>\u001b[0m";

            Assert.Equal("100%% %{\u001b]7;file:///a%%20b\u0007%}%{\u001b[1m%}>%{\u001b[0m%}", PromptHost.Escape(text, PromptShell.Zsh));
            Assert.Equal(text, PromptHost.Escape(text, PromptShell.Fish));
        }

        [Theory]
        [InlineData(new[] { "--status" }, "--status needs a value")]
        [InlineData(new[] { "--duration", "-5" }, "--duration: '-5' is not a whole number of zero or more")]
        [InlineData(new[] { "--shell", "tcsh" }, "--shell: 'tcsh' is not one of: plain, bash, zsh, fish, nu, cmd")]
        [InlineData(new[] { "--colour" }, "Unknown option '--colour'")]
        public void InvalidArgumentsNameTheOptionAndStillLeaveAMarker(string[] arguments, string message) {
            var output = new StringWriter();
            var error = new StringWriter();
            var command = new string[arguments.Length + 1];
            command[0] = "prompt";
            arguments.CopyTo(command, 1);

            int code = CmonApp.Run(command, output, error, "cmon");

            Assert.Equal((1, "> "), (code, output.ToString()));
            Assert.StartsWith("cmon: ", error.ToString());
            Assert.Contains(message, error.ToString());
        }

        [Fact]
        public void ShellValuesAreReadTheWayShellsWriteThem() {
            PromptRequest request = Parse("--shell", "nushell", "--duration", "1234.567", "--width", "", "--shell-version", "5.2.21(1)-release", "--status", "-1");

            Assert.Equal((PromptShell.Nu, TimeSpan.FromMilliseconds(1234), (int?)null, (int?)-1), (request.Shell, request.Duration, request.Width, request.Status));
            Assert.Equal(new Version(5, 2, 21), request.ShellVersion);
            Assert.Equal(new Version(3, 0), PromptRequest.Version("3"));
            Assert.Null(PromptRequest.Version("unknown"));
        }

        [Theory]
        [InlineData(new[] { "init", "nushell" }, 0, "cmon_prompt")]
        [InlineData(new[] { "init", "tcsh" }, 2, "")]
        [InlineData(new[] { "init", "plain" }, 2, "")]
        [InlineData(new[] { "init", "bash", "--config", "missing.prompt.json" }, 1, "")]
        [InlineData(new[] { "--version", "prompt", "--status" }, 0, ".")]
        public void InitReadsTheShellAndChecksTheThemeFile(string[] arguments, int expected, string script) {
            var output = new StringWriter();
            var error = new StringWriter();

            int code = CmonApp.Run(arguments, output, error, "cmon");

            Assert.Equal(expected, code);
            if (expected == 0) { Assert.Contains(script, output.ToString()); } else { Assert.NotEqual(string.Empty, error.ToString()); }
        }

        [Theory]
        [InlineData("--part=full", "--config", "> ")]
        [InlineData("--part=split", "--config", "> \u001f")]
        [InlineData("--part=split", "--jobs", "> \u001f")]
        public void BrokenPromptStillLeavesAMarkerAndReportsTheProblem(string part, string broken, string marker) {
            var output = new StringWriter();
            var error = new StringWriter();
            // A missing theme file fails while drawing; a negative job count fails while parsing.
            string value = broken == "--config" ? Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".prompt.json") : "-1";

            int code = CmonApp.Run(new[] { "prompt", part, broken, value }, output, error, "cmon");

            Assert.Equal((1, marker), (code, output.ToString()));
            Assert.StartsWith("cmon: ", error.ToString());
        }

        [Theory]
        [InlineData("Bash", "'/opt/it'\\''s/cmon' prompt", " --config '/home/sam/a b.json'")]
        [InlineData("Zsh", "'/opt/it'\\''s/cmon' prompt", " --config '/home/sam/a b.json'")]
        [InlineData("Fish", "'/opt/it\\'s/cmon' prompt", " --config '/home/sam/a b.json'")]
        [InlineData("Nu", "^\"/opt/it's/cmon\" ...$arguments", " --config \"/home/sam/a b.json\"")]
        [InlineData("Cmd", "local cmon_command = \"/opt/it's/cmon\"", "local cmon_config = \" --config \\\"/home/sam/a b.json\\\"\"")]
        public void InitScriptCallsThisExecutableWithTheThemeFile(string shell, string call, string config) {
            string script = ShellInit.Script(PromptRequest.ParseShell(shell), "/opt/it's/cmon", "/home/sam/a b.json");

            Assert.DoesNotContain("::", script.Replace("::: ", string.Empty));
            Assert.Contains(call, script);
            Assert.Contains(config, script);
            Assert.DoesNotContain("\r", script);
        }

        [Theory]
        [InlineData("Bash", "bash")]
        [InlineData("Zsh", "zsh")]
        [InlineData("Fish", "fish")]
        public void InitScriptParsesInTheShell(string shell, string program) {
            string? path = FindShell(program);
            if (path == null) { return; } // The shell is not installed on this machine.
            string script = ShellInit.Script(PromptRequest.ParseShell(shell), "/opt/cmon", null);
            string name = "cmon-init-" + Guid.NewGuid().ToString("N");
            string file = Path.Combine(Path.GetTempPath(), name);
            File.WriteAllText(file, script);
            try {
                Process? process = Process.Start(new ProcessStartInfo(path, "-n " + name) { WorkingDirectory = Path.GetTempPath(), UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true });
                Assert.NotNull(process);
                string errors = process!.StandardError.ReadToEnd();
                process.WaitForExit();
                Assert.True(process.ExitCode == 0, errors);
            } finally {
                File.Delete(file);
            }
        }

        [Fact]
        public void BashKeepsAnExistingPromptCommandThatEndsWithASeparator() {
            string? path = FindShell("bash");
            if (path == null) { return; } // bash is not installed on this machine.
            string name = "cmon-init-" + Guid.NewGuid().ToString("N");
            string file = Path.Combine(Path.GetTempPath(), name);
            File.WriteAllText(file, "PROMPT_COMMAND='history -a; printf x \\;'\n" + ShellInit.Script(PromptShell.Bash, "/opt/cmon", null)
                + "\neval \"__cmon_check() { $PROMPT_COMMAND\n}\" && printf '%s' \"$PROMPT_COMMAND\"\n");
            try {
                Process? process = Process.Start(new ProcessStartInfo(path, name) { WorkingDirectory = Path.GetTempPath(), UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true });
                Assert.NotNull(process);
                string text = process!.StandardOutput.ReadToEnd();
                string errors = process.StandardError.ReadToEnd();
                process.WaitForExit();
                Assert.True(process.ExitCode == 0, errors);
                Assert.Equal("__cmon_precmd\nhistory -a; printf x \\;\n__cmon_ready", text);
            } finally {
                File.Delete(file);
            }
        }

        // The shell on PATH. Windows starts System32's bash.exe before PATH, and that is the WSL launcher, which fails
        // without an installed distribution, so it does not count.
        private static string? FindShell(string program) {
            bool windows = Path.DirectorySeparatorChar == '\\';
            string system = windows ? Environment.GetFolderPath(Environment.SpecialFolder.System) : string.Empty;
            foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator)) {
                if (folder.Length == 0 || (windows && string.Equals(folder.TrimEnd('\\'), system, StringComparison.OrdinalIgnoreCase))) { continue; }
                string candidate = Path.Combine(folder, windows ? program + ".exe" : program);
                if (File.Exists(candidate)) { return candidate; }
            }
            return null;
        }
    }
}
