using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using ConsoleMonster.Sessions;
using SiteFrames.Vt;

namespace SiteFrames.Capture {
    /// <summary>
    /// Records the shell prompt as a reader meets it: an interactive PowerShell 7 with PSReadLine, in a throwaway Git
    /// repository, after the shown script configured and enabled the prompt. The recording types each command a key at a
    /// time, so hints appear while a command word is typed and the previous prompt collapses to its transient form after
    /// Enter. The repository, the home folder and PowerShell's history live in a temporary folder that is removed afterwards;
    /// nothing from the machine (user, host, real paths) reaches the prompt.
    /// </summary>
    internal static class PromptSession {
        /// <summary>One typed command: its text, an optional pause after a prefix (to show a hint), and output that marks it done.</summary>
        internal sealed class Step {
            public Step(string text, string? done, string? hintAfter = null) { Text = text; Done = done; HintAfter = hintAfter; }
            public string Text { get; }
            /// <summary>Output that only the finished command prints (never part of <see cref="Text"/>), or null to wait a few seconds.</summary>
            public string? Done { get; }
            public string? HintAfter { get; }
        }

        private static readonly TimeSpan KeyDelay = TimeSpan.FromMilliseconds(60);

        public static List<OutputChunk> Record(Site site, string script, int width, int height, IReadOnlyList<Step> steps, string readyText) {
            string root = Path.Combine(Path.GetTempPath(), "cmsite-prompt-" + Guid.NewGuid().ToString("N").Substring(0, 12));
            string home = Path.Combine(root, "home");
            string repository = Path.Combine(home, "orion");
            try {
                Directory.CreateDirectory(repository);
                foreach (string name in new[] { "AppData", "LocalAppData", "tmp" }) { Directory.CreateDirectory(Path.Combine(home, name)); }
                File.WriteAllText(Path.Combine(home, ".gitconfig"), "[user]\n\tname = Sam\n\temail = sam@example.com\n[init]\n\tdefaultBranch = main\n[core]\n\tautocrlf = false\n", new UTF8Encoding(false));
                Dictionary<string, string?> environment = PowerShellRunner.Environment("dark");
                environment["HOME"] = home;
                environment["USERPROFILE"] = home;
                environment["APPDATA"] = Path.Combine(home, "AppData");
                environment["LOCALAPPDATA"] = Path.Combine(home, "LocalAppData");
                environment["XDG_CONFIG_HOME"] = Path.Combine(home, ".config");
                environment["TEMP"] = Path.Combine(home, "tmp");
                environment["TMP"] = Path.Combine(home, "tmp");
                environment["TMPDIR"] = Path.Combine(home, "tmp");
                environment["GIT_CONFIG_NOSYSTEM"] = "1";
                // An invented repository: a project file, a committed README and a change on a feature branch.
                File.WriteAllText(Path.Combine(repository, "README.md"), "# Orion\n\nInventory tools.\n", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(repository, "Orion.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n", new UTF8Encoding(false));
                File.Copy(Path.Combine(site.Repository, "global.json"), Path.Combine(repository, "global.json"));
                Git(repository, environment, "init", "--quiet");
                Git(repository, environment, "add", ".");
                Git(repository, environment, "commit", "--quiet", "-m", "Start the inventory tools");
                Git(repository, environment, "checkout", "--quiet", "-b", "feature/prompt");
                File.AppendAllText(Path.Combine(repository, "README.md"), "\nRun `Get-Inventory` to list the servers.\n");

                string runner = Path.Combine(home, "tmp", "runner.ps1");
                StringBuilder sb = new StringBuilder("$ErrorActionPreference = 'Stop'\n");
                PowerShellRunner.AppendPreamble(sb, site, PowerShellHost.Core, repository);
                // Nothing the session types reaches a history file, the temporary one included.
                sb.Append("if (Get-Command Set-PSReadLineOption -ErrorAction SilentlyContinue) { Set-PSReadLineOption -HistorySaveStyle SaveNothing }\n");
                sb.Append("$ErrorActionPreference = 'Continue'\n");
                sb.Append(". '").Append(script.Replace("'", "''")).Append("'\n");
                File.WriteAllText(runner, sb.ToString(), new UTF8Encoding(true));

                string folder = Path.Combine(root, "session");
                Directory.CreateDirectory(folder);
                var options = new SessionRecordingOptions {
                    Shell = PowerShellHost.Core.Executable, Width = width, Height = height, WorkingDirectory = repository,
                    Timeout = TimeSpan.FromMinutes(3), SessionTimeout = TimeSpan.FromMinutes(3), RecordingPath = Path.Combine(folder, "capture.cast"), RespondToCursorQueries = true
                };
                foreach (string argument in new[] { "-NoLogo", "-NoProfile", "-NoExit", "-ExecutionPolicy", "Bypass", "-File", runner }) { options.Arguments.Add(argument); }
                foreach (var entry in environment) { options.Environment[entry.Key] = entry.Value; }
                CapturePins.Apply(options.Environment);
                using (SessionRecorder recorder = SessionRecorder.Start(options)) {
                    recorder.WaitForOutput(readyText, TimeSpan.FromSeconds(60));
                    // The Git segment refreshes in the background; the first hold starts once its branch is on screen.
                    recorder.WaitForOutput("feature/prompt", TimeSpan.FromSeconds(60));
                    Thread.Sleep(500);
                    recorder.AddMarker(TimeSpan.FromMilliseconds(1500));
                    foreach (Step step in steps) {
                        Type(recorder, step.HintAfter ?? step.Text);
                        if (step.HintAfter != null) {
                            // The hint draws after the segment's background check.
                            Thread.Sleep(2500);
                            recorder.AddMarker(TimeSpan.FromMilliseconds(1600));
                            Type(recorder, step.Text.Substring(step.HintAfter.Length));
                        }
                        recorder.SendInputAfter(KeyDelay, "\r");
                        if (step.Done != null) {
                            try { recorder.WaitForOutput(step.Done, TimeSpan.FromSeconds(60)); }
                            catch (TimeoutException error) {
                                string seen = Encoding.UTF8.GetString(PowerShellRunner.Bytes(TerminalCapture.Read(options.RecordingPath)));
                                throw new TimeoutException(error.Message + " Waiting for '" + step.Done + "' after '" + step.Text + "'. Output:" + Environment.NewLine + (seen.Length > 6000 ? seen[^6000..] : seen), error);
                            }
                        }
                        else { Thread.Sleep(4000); }
                        Thread.Sleep(2000);
                        recorder.AddMarker(TimeSpan.FromMilliseconds(1400));
                    }
                    recorder.AddMarker(TimeSpan.FromMilliseconds(1500));
                    // The session ends on the last prompt: stopping the recorder ends the shell without an "exit" on screen.
                    recorder.Stop();
                    List<OutputChunk> chunks = TerminalCapture.Normalize(TerminalCapture.Read(options.RecordingPath), width, height);
                    CaptureRun.Observe(PowerShellRunner.Bytes(chunks), width, height);
                    return chunks;
                }
            } finally {
                // Git writes its objects read-only.
                if (Directory.Exists(root)) {
                    foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) { File.SetAttributes(file, FileAttributes.Normal); }
                }
                Site.RemoveTemporary(root);
            }
        }

        private static void Type(SessionRecorder recorder, string text) {
            foreach (char key in text) { recorder.SendInputAfter(KeyDelay, key.ToString()); }
        }

        private static void Git(string repository, Dictionary<string, string?> environment, params string[] arguments) {
            ProcessStartInfo info = new ProcessStartInfo("git") { WorkingDirectory = repository, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in arguments) { info.ArgumentList.Add(argument); }
            foreach (var entry in environment) { info.Environment[entry.Key] = entry.Value; }
            using (Process process = Process.Start(info)!) {
                string error = process.StandardError.ReadToEnd();
                process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0) { throw new InvalidOperationException("git " + string.Join(" ", arguments) + " failed: " + error); }
            }
        }
    }
}
