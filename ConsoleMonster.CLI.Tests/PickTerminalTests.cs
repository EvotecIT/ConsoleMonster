using System;
using System.IO;
using System.Text;
using System.Threading;
using ConsoleMonster.Sessions;
using ConsoleMonster.Tests.FileSystem;
using Xunit;

namespace ConsoleMonster.Tests.Apps {
    /// <summary>The picker as scripts use it: standard output is captured, so it draws and reads on the terminal itself.</summary>
    public sealed class PickTerminalTests {
        [Theory]
        [InlineData(false, "\u001b[B\r", "0 beta")]
        [InlineData(true, "ga\r", "0 gamma")]
        [InlineData(false, "\u0003", "130 ")]
        public void CapturedPickAsksOnTheTerminalAndReturnsOnlyTheAnswer(bool piped, string keys, string expected) {
            using var temp = new TempFolder();
            string result = temp.Combine("result.txt");
            string root = AppContext.BaseDirectory;
            string[] command = {
                "exec", "--runtimeconfig", Path.Combine(root, "ConsoleMonster.CLI.Tests.runtimeconfig.json"),
                "--depsfile", Path.Combine(root, "ConsoleMonster.CLI.Tests.deps.json"), Path.Combine(root, "cmon.dll"), "pick"
            };
            // Inside single quotes PowerShell doubles an apostrophe; sh closes the string around it.
            string Quote(string text) => "'" + text.Replace("'", OperatingSystem.IsWindows() ? "''" : "'\\''") + "'";
            string cmon = "dotnet " + string.Join(" ", Array.ConvertAll(command, Quote)) + (piped ? "" : " alpha beta gamma");
            var options = new SessionRecordingOptions {
                WorkingDirectory = temp.Path, RecordingPath = temp.Combine("session.cast"), Width = 80, Height = 24, Timeout = TimeSpan.FromSeconds(60)
            };
            if (OperatingSystem.IsWindows()) {
                string script = temp.File("pick.ps1", "$x = " + (piped ? "'alpha', 'beta', 'gamma' | " : "") + "& " + cmon + "\r\n[IO.File]::WriteAllText(" + Quote(result) + ", \"$LASTEXITCODE $x\")");
                // Windows PowerShell reads a script without a byte order mark in the legacy code page.
                File.WriteAllText(script, File.ReadAllText(script), new UTF8Encoding(true));
                options.Shell = "powershell.exe";
                foreach (string item in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script }) { options.Arguments.Add(item); }
            } else {
                options.Shell = "/bin/sh";
                options.Arguments.Add(temp.File("pick.sh", "x=$(" + (piped ? "printf 'alpha\\nbeta\\ngamma\\n' | " : "") + cmon + ")\nprintf '%s' \"$? $x\" > " + Quote(result) + "\n"));
            }
            // A test run in CI must not look like CI to the picker, which then refuses to ask.
            foreach (string name in new[] { "CI", "GITHUB_ACTIONS", "TF_BUILD", "BUILD_BUILDID", "JENKINS_URL", "GITLAB_CI", "TEAMCITY_VERSION", "CONSOLEMONSTER_NONINTERACTIVE", "CONSOLEMONSTER_ACCESSIBLE", "CONSOLEMONSTER_MODE" }) { options.Environment[name] = ""; }
            options.Environment["TERM"] = "xterm-256color";
            options.Environment["CONSOLEMONSTER_SETTINGS"] = "none";
            var output = new StringBuilder();
            string Screen() { lock (output) { return output.ToString(); } }
            using (SessionRecorder recorder = SessionRecorder.Start(options, text => { lock (output) { output.Append(text); } })) {
                Assert.True(SpinWait.SpinUntil(() => Screen().Contains("gamma"), TimeSpan.FromSeconds(40)), Screen());
                recorder.SendInput(keys);
                recorder.WaitForExit();
            }
            Assert.True(File.Exists(result), Screen());
            Assert.Equal(expected, File.ReadAllText(result));
        }
    }
}
