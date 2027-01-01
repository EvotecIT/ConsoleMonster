using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ConsoleMonster.CLI.Tests {
    internal static class CmonProcess {
        internal static Task<(int Code, string Output, string Error)> Run(string input, params string[] arguments)
            => RunWithSettings("none", input, arguments);

        internal static async Task<(int Code, string Output, string Error)> RunWithSettings(string settings, string input, params string[] arguments)
            => await RunWith("CONSOLEMONSTER_SETTINGS", settings, input, arguments);

        internal static async Task<(int Code, string Output, string Error)> RunWith(string variable, string value, string input, params string[] arguments) {
            string root = AppContext.BaseDirectory;
            var start = new ProcessStartInfo("dotnet") {
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                ArgumentList = {
                    "exec", "--runtimeconfig", Path.Combine(root, "ConsoleMonster.CLI.Tests.runtimeconfig.json"),
                    "--depsfile", Path.Combine(root, "ConsoleMonster.CLI.Tests.deps.json"), Path.Combine(root, "cmon.dll")
                }
            };
            foreach (string arg in arguments) { start.ArgumentList.Add(arg); }
            start.Environment["CONSOLEMONSTER_COLOR"] = "none";
            start.Environment["CONSOLEMONSTER_GLYPHS"] = "ascii";
            start.Environment["CONSOLEMONSTER_CULTURE"] = "en-US";
            start.Environment["CONSOLEMONSTER_THEME"] = "dark";
            start.Environment["CONSOLEMONSTER_SETTINGS"] = "none";
            // The build server of the tests must not decide how the output looks.
            start.Environment.Remove("GITHUB_ACTIONS");
            start.Environment[variable] = value;
            start.Environment.Remove("CONSOLEMONSTER_HEADLESS");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using Process process = Process.Start(start)!;
            try {
                Task<string> output = process.StandardOutput.ReadToEndAsync();
                Task<string> error = process.StandardError.ReadToEndAsync();
                await process.StandardInput.WriteAsync(input.AsMemory(), timeout.Token);
                process.StandardInput.Close();
                await process.WaitForExitAsync(timeout.Token);
                return (process.ExitCode, await output, await error);
            } finally {
                if (!process.HasExited) { process.Kill(entireProcessTree: true); }
            }
        }
    }
}
