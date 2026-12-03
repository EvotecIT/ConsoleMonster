using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using SiteFrames.Capture;
using SiteFrames.Vt;
using Xunit;

namespace SiteFrames.Tests {
    /// <summary>Qualifies the prompt bindings against each installed PowerShell editor on an attached console.</summary>
    public sealed class PromptEditorContracts {
        /// <summary>
        /// How long an attached-console child may run. Windows PowerShell 5.1 can take most of a minute to start cold on a
        /// hosted runner, so its runs get 90 seconds and PowerShell 7's 60; SITEFRAMES_CHILD_TIMEOUT_SECONDS overrides both.
        /// </summary>
        private static TimeSpan ChildTimeout(PowerShellHost host) {
            string? configured = Environment.GetEnvironmentVariable("SITEFRAMES_CHILD_TIMEOUT_SECONDS");
            if (int.TryParse(configured, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int seconds) && seconds > 0) {
                return TimeSpan.FromSeconds(seconds);
            }
            return TimeSpan.FromSeconds(host == PowerShellHost.Desktop ? 90 : 60);
        }

        [NativeEditorTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void PromptChainsAndRestoresTheEnterBinding(bool custom) {
            string root = Repository();
            string script = Path.Combine(root, "Website", "tools", "SiteFrames", "Capture", "PromptEditorProbe.ps1");
            string module = Path.Combine(root, "Module", "ConsoleMonster.psd1");
            foreach (PowerShellHost host in PowerShellHost.Available) {
                var environment = PowerShellRunner.Environment("Dark", color: "none", mode: "interactive");
                environment["CONSOLEMONSTER_DEVELOPMENT_CONFIGURATION"] = NativeEditorTheoryAttribute.Configuration;
                string[] args = custom ? new[] { "-NoLogo", "-NoProfile", "-NoExit", "-File", script, "-ModulePath", module, "-Custom" }
                    : new[] { "-NoLogo", "-NoProfile", "-NoExit", "-File", script, "-ModulePath", module };
                const string command = "Disable-ConsoleFormatting -Feature Prompt; $e = (Get-PSReadLineKeyHandler -Bound | Where-Object Key -EQ 'Enter').Function; $s = (Get-PSReadLineKeyHandler -Bound | Where-Object Key -In 'Spacebar','Space',' ').Function; [Console]::WriteLine(('EDITOR_RESTORED={0}|SPACE_RESTORED={1}|CHAINED={2}' -f ($e -eq $global:CMOriginalEnter),($s -eq $global:CMOriginalSpace),$global:CMAcceptCount)); exit";
                var chunks = TerminalCapture.Run(host.Executable, args, 120, 25, environment, root, ChildTimeout(host),
                    inputText: command, readyMarker: "CM_PROMPT_READY", completionText: "\r");
                var output = new StringBuilder();
                foreach (OutputChunk chunk in chunks) { output.Append(Encoding.UTF8.GetString(chunk.Data)); }
                string text = output.ToString();
                Match installed = Regex.Match(text, @"CM_EDITOR:(\d+\.\d+(?:\.\d+){0,2})\|ConsoleMonster:Enter\|(\d)");
                Assert.True(installed.Success, text);
                bool hints = Version.Parse(installed.Groups[1].Value) >= new Version(2, 1);
                Assert.Equal(hints ? "1" : "0", installed.Groups[2].Value);
                Assert.Equal(hints, text.Contains("CM_TRANSIENT_MARK", StringComparison.Ordinal));
                if (custom) { Assert.Contains("CM_SPACE_RECONFIGURED:True", text); }
                Assert.Contains("EDITOR_RESTORED=True|SPACE_RESTORED=True|CHAINED=" + (custom ? "1" : "0"), text);
            }
        }

        [NativeEditorTheory]
        [InlineData("EDITOR_LOADED_BEFORE=False|AFTER=False")]
        public void InstallingThePromptLeavesAnUnloadedEditorAlone(string expected) {
            string root = Repository();
            string script = Path.Combine(root, "Website", "tools", "SiteFrames", "Capture", "PromptEditorProbe.ps1");
            string module = Path.Combine(root, "Module", "ConsoleMonster.psd1");
            foreach (PowerShellHost host in PowerShellHost.Available) {
                var environment = PowerShellRunner.Environment("Dark", color: "none", mode: "interactive");
                environment["CONSOLEMONSTER_DEVELOPMENT_CONFIGURATION"] = NativeEditorTheoryAttribute.Configuration;
                string cast = string.Empty;
                TerminalCapture.Run(host.Executable, new[] {
                    "-NoLogo", "-NoProfile", "-File", script, "-ModulePath", module, "-WithoutEditor"
                }, 120, 25, environment, root, ChildTimeout(host), recording: value => cast = value);
                Assert.Contains(expected, cast);
            }
        }

        [NativeEditorTheory]
        [InlineData("CM_ASYNC_BRANCH")]
        public void GitRefreshesOnTheEditorThreadBeforeTheFirstKey(string name) {
            string root = Repository();
            string scratch = Path.Combine(Path.GetTempPath(), "cm-prompt-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            try {
                using (Process git = Process.Start(new ProcessStartInfo {
                    FileName = "git", Arguments = "init --quiet -b " + name, WorkingDirectory = scratch, CreateNoWindow = true, UseShellExecute = false
                })!) {
                    Assert.True(git.WaitForExit(5000) && git.ExitCode == 0);
                }
                string script = Path.Combine(root, "Website", "tools", "SiteFrames", "Capture", "PromptEditorProbe.ps1");
                string module = Path.Combine(root, "Module", "ConsoleMonster.psd1");
                foreach (PowerShellHost host in PowerShellHost.Available) {
                    var environment = PowerShellRunner.Environment("Dark", color: "none", mode: "interactive");
                    environment["CONSOLEMONSTER_DEVELOPMENT_CONFIGURATION"] = NativeEditorTheoryAttribute.Configuration;
                    var chunks = TerminalCapture.Run(host.Executable, new[] {
                        "-NoLogo", "-NoProfile", "-NoExit", "-File", script, "-ModulePath", module, "-Async"
                    }, 120, 25, environment, scratch, ChildTimeout(host), inputText: "exit", readyMarker: name, completionText: "\r");
                    Assert.Contains(chunks, chunk => Encoding.UTF8.GetString(chunk.Data).Contains(name, StringComparison.Ordinal));
                }
            } finally { Directory.Delete(scratch, true); }
        }

        [NativeEditorTheory]
        [InlineData(false, "Write-Output")]
        [InlineData(true, "Write-Output")]
        [InlineData(false, "Write-Host")]
        public void ContextHintFollowsTheCommandWordWithoutReplacingTheTypedCommand(bool compact, string word) {
            bool shown = word == "Write-Output";
            string root = Repository();
            string script = Path.Combine(root, "Website", "tools", "SiteFrames", "Capture", "PromptEditorProbe.ps1");
            string module = Path.Combine(root, "Module", "ConsoleMonster.psd1");
            var environment = PowerShellRunner.Environment("Dark", color: "none", mode: "interactive");
            environment["CONSOLEMONSTER_DEVELOPMENT_CONFIGURATION"] = NativeEditorTheoryAttribute.Configuration;
            environment["AWS_PROFILE"] = "CM_HINT_PROFILE";
            var args = new System.Collections.Generic.List<string> {
                "-NoLogo", "-NoProfile", "-NoExit", "-File", script, "-ModulePath", module, "-HintDemo"
            };
            if (compact) { args.Add("-Compact"); }
            string raw = string.Empty;
            var chunks = TerminalCapture.Run(PowerShellHost.Core.Executable, args, 120, 25, environment, root,
                ChildTimeout(PowerShellHost.Core), readyText: "CM_PROMPT_READY", inputKeys: word + " ",
                readyMarker: shown ? "AWS CM_HINT_PROFILE" : null, inputText: "('CM_'+'BUFFER_OK'); exit", completionText: "\r",
                completionDelay: TimeSpan.FromSeconds(1), recording: capture => raw = capture);
            string output = Encoding.UTF8.GetString(PowerShellRunner.Bytes(chunks));
            // The hint segment is configured for Write-Output only; any other command word leaves the right area alone.
            Assert.Equal(shown, raw.Contains("AWS CM_HINT_PROFILE", StringComparison.Ordinal));
            Assert.Contains("CM_BUFFER_OK", output);
        }

        [NativeEditorTheory]
        [InlineData("CM_TRANSIENT_DONE")]
        public void TransientOnlySegmentsReadJobAndHistoryState(string completed) {
            string root = Repository();
            string script = Path.Combine(root, "Website", "tools", "SiteFrames", "Capture", "PromptEditorProbe.ps1");
            string module = Path.Combine(root, "Module", "ConsoleMonster.psd1");
            var environment = PowerShellRunner.Environment("Dark", color: "none", mode: "interactive");
            environment["CONSOLEMONSTER_DEVELOPMENT_CONFIGURATION"] = NativeEditorTheoryAttribute.Configuration;
            string raw = string.Empty;
            var chunks = TerminalCapture.Run(PowerShellHost.Core.Executable, new[] {
                "-NoLogo", "-NoProfile", "-NoExit", "-File", script, "-ModulePath", module, "-TransientData"
            }, 120, 25, environment, root, ChildTimeout(PowerShellHost.Core), readyText: "CM_PROMPT_READY",
                inputKeys: "Start-Sleep -Milliseconds 250; [Console]::WriteLine(('CM_'+'FIRST_DONE'))\r",
                readyMarker: "CM_FIRST_DONE", inputText: "('CM_'+'TRANSIENT_DONE'); Get-Job | Remove-Job -Force; exit", completionText: "\r",
                recording: capture => raw = capture);
            string output = Encoding.UTF8.GetString(PowerShellRunner.Bytes(chunks));
            Assert.Contains(completed, output);
            Assert.Matches(@"1 jobs [0-9]+\.[0-9]s", raw);
        }

        [NativeEditorTheory]
        [InlineData("idle")]
        [InlineData("typed")]
        [InlineData("erased")]
        public void OrdinaryAsyncRepaintShowsEveryResultAndLeavesTypedInputAlone(string input) {
            string root = Repository();
            string scratch = Path.Combine(Path.GetTempPath(), "cm-prompt-async-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            try {
                File.WriteAllText(Path.Combine(scratch, "global.json"), """{"sdk":{"version":"81.0.987"}}""");
                File.WriteAllText(Path.Combine(scratch, "package.json"), "{}");
                File.WriteAllText(Path.Combine(scratch, ".node-version"), "v82.0.987");
                string script = Path.Combine(root, "Website", "tools", "SiteFrames", "Capture", "PromptEditorProbe.ps1");
                string module = Path.Combine(root, "Module", "ConsoleMonster.psd1");
                var environment = PowerShellRunner.Environment("Dark", color: "none", mode: "interactive");
                environment["CONSOLEMONSTER_DEVELOPMENT_CONFIGURATION"] = NativeEditorTheoryAttribute.Configuration;
                bool idle = input == "idle";
                bool erased = input == "erased";
                const string command = "('CM_'+'TYPED_OK'); exit";
                string cast = string.Empty;
                var chunks = TerminalCapture.Run(PowerShellHost.Core.Executable, new[] {
                    "-NoLogo", "-NoProfile", "-NoExit", "-File", script, "-ModulePath", module, "-Repaint"
                }, 120, 25, environment, scratch, ChildTimeout(PowerShellHost.Core),
                    readyText: idle ? null : "CM_PROMPT_READY", inputKeys: idle ? null : erased ? "x\u007f" : "Write-Output ",
                    inputText: idle ? "exit" : erased ? string.Empty : command,
                    readyMarker: idle ? ".NET 81.0.987 Node v82.0.987" : null, completionText: erased ? command + "\r" : "\r",
                    completionDelay: TimeSpan.FromSeconds(1), recording: value => cast = value);
                if (!idle) {
                    Assert.Contains("CM_TYPED_OK", Encoding.UTF8.GetString(PowerShellRunner.Bytes(chunks)));
                    // Fast probes can finish before the first render. The keys are queued before the prompt appears, so any
                    // value drawn after the input marker would be a repaint over typed input.
                    string afterInput = cast.Substring(cast.IndexOf("> ", cast.IndexOf("CM_PROMPT_READY", StringComparison.Ordinal), StringComparison.Ordinal));
                    Assert.DoesNotContain("81.0.987", afterInput);
                    Assert.DoesNotContain("82.0.987", afterInput);
                } else {
                    // Two results take one or two repaints depending on probe timing; PromptEngineTests proves the coalescing.
                    Assert.InRange(Regex.Matches(cast, @"\.NET 81\.0\.987").Count, 1, 2);
                }
            } finally { Directory.Delete(scratch, true); }
        }

        [NativeEditorTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheHostPromptIdentifiesNestedAndDebuggerSessions(bool debugger) {
            string root = Repository();
            string script = Path.Combine(root, "Website", "tools", "SiteFrames", "Capture", "PromptEditorProbe.ps1");
            string module = Path.Combine(root, "Module", "ConsoleMonster.psd1");
            var environment = PowerShellRunner.Environment("Dark", color: "none", mode: "interactive");
            environment["CONSOLEMONSTER_DEVELOPMENT_CONFIGURATION"] = NativeEditorTheoryAttribute.Configuration;
            string cast = string.Empty;
            string start = debugger ? "$null = Set-PSBreakpoint -Command Write-Output; Write-Output 'finished'; exit"
                : "$Host.EnterNestedPrompt(); exit";
            const string nested = "function Get-CapturedPrompt { Invoke-Expression 'prompt' }; [Console]::WriteLine(('CM_NESTED_CALL_NATIVE={0}' -f ((Get-CapturedPrompt) -like 'PS *'))); exit";
            TerminalCapture.Run(PowerShellHost.Core.Executable, new[] {
                "-NoLogo", "-NoProfile", "-NoExit", "-File", script, "-ModulePath", module, "-DebugPrompt"
            }, 120, 25, environment, root, ChildTimeout(PowerShellHost.Core), readyText: "CM_PROMPT_READY", inputKeys: start + "\r",
                readyMarker: debugger ? "debug > " : "nested 1 > ", inputText: debugger ? "c" : nested, completionText: "\r",
                recording: value => cast = value);
            Assert.Contains(debugger ? "debug >" : "nested 1 >", cast);
            if (!debugger) { Assert.Contains("CM_NESTED_CALL_NATIVE=True", cast); }
        }

        private static string Repository([CallerFilePath] string source = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", ".."));
    }
}
