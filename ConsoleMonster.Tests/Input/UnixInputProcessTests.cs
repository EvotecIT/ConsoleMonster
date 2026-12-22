using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using ConsoleMonster.Interactive;
using Xunit;

namespace ConsoleMonster.Tests.Input {
    /// <summary>Actual Unix TTY input and mode restoration, isolated from the test runner's terminal.</summary>
    public sealed class UnixInputProcessTests {
        [UnixFact]
        public async Task ActualTerminalHandoff_RestoresFocusOutputAndModes() {
            string directory = Path.Combine(Path.GetTempPath(), "ConsoleMonster-Handoff-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try {
                string script = Path.Combine(directory, "terminal_handoff_pty.py");
                using (Stream resource = typeof(UnixInputProcessTests).Assembly.GetManifestResourceStream("ConsoleMonster.Tests.Input.Fixtures.terminal_handoff_pty.py")!)
                using (FileStream target = File.Create(script)) { resource.CopyTo(target); }
                string host = typeof(TestHost.Program).Assembly.Location;
                string runtime = Path.ChangeExtension(typeof(UnixInputProcessTests).Assembly.Location, ".runtimeconfig.json");
                string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
                var info = new ProcessStartInfo("python3", Quote(script) + " " + Quote(dotnet) + " " + Quote(host) + " " + Quote(Path.Combine(directory, "result")) + " " + Quote(runtime)) {
                    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
                };
                using Process process = Process.Start(info)!;
                Task<string> output = process.StandardOutput.ReadToEndAsync();
                Task<string> error = process.StandardError.ReadToEndAsync();
                await Task.Run(() => process.WaitForExit());
                Assert.True(process.ExitCode == 0, await output + await error);
            } finally { Directory.Delete(directory, true); }
        }
        /// <summary>SGR mouse, Unicode and keys pass through the real backend, and disposal restores the entire termios state.</summary>
        [UnixFact]
        public async Task ActualTtyInput_RoundTripsEventsAndRestoresModeBeforeProcessExit() {
            string directory = Path.Combine(Path.GetTempPath(), "ConsoleMonster-UnixInput-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string script = Path.Combine(directory, "unix_input_pty.py");
            try {
                using (Stream resource = typeof(UnixInputProcessTests).Assembly.GetManifestResourceStream("ConsoleMonster.Tests.Input.Fixtures.unix_input_pty.py")!)
                using (FileStream target = File.Create(script)) { resource.CopyTo(target); }
                string host = typeof(TestHost.Program).Assembly.Location;
                string runtime = Path.ChangeExtension(typeof(UnixInputProcessTests).Assembly.Location, ".runtimeconfig.json");
                ProcessStartInfo info = new ProcessStartInfo("python3", Quote(script) + " " + Quote(host) +
                    " --runtimeconfig " + Quote(runtime) + " --output " + Quote(Path.Combine(directory, "receipt"))) {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (Process process = Process.Start(info)!) {
                    Task<string> output = process.StandardOutput.ReadToEndAsync();
                    Task<string> error = process.StandardError.ReadToEndAsync();
                    // The Python parent owns the child/PTY and enforces its own whole-run watchdog and cleanup.
                    await Task.Run(() => process.WaitForExit());
                    Assert.True(process.ExitCode == 0, await output + await error);
                }
            } finally { Directory.Delete(directory, true); }
        }

        [UnixTheory]
        [InlineData("background_pty.py")]
        [InlineData("palette_pty.py")]
        public async Task StartupColourProbesPreserveKeysFallbackAndTerminalMode(string fixture) {
            string directory = Path.Combine(Path.GetTempPath(), "ConsoleMonster-Background-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try {
                string script = Path.Combine(directory, fixture);
                using (Stream resource = typeof(UnixInputProcessTests).Assembly.GetManifestResourceStream("ConsoleMonster.Tests.Input.Fixtures." + fixture)!)
                using (FileStream target = File.Create(script)) { resource.CopyTo(target); }
                string host = typeof(TestHost.Program).Assembly.Location;
                string runtime = Path.ChangeExtension(typeof(UnixInputProcessTests).Assembly.Location, ".runtimeconfig.json");
                ProcessStartInfo info = new ProcessStartInfo("python3", Quote(script) + " " + Quote(host) + " " + Quote(runtime) + " " + Quote(directory)) {
                    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (Process process = Process.Start(info)!) {
                    Task<string> output = process.StandardOutput.ReadToEndAsync();
                    Task<string> error = process.StandardError.ReadToEndAsync();
                    await Task.Run(() => process.WaitForExit());
                    Assert.True(process.ExitCode == 0, await output + await error);
                }
            } finally { Directory.Delete(directory, true); }
        }

        [UnixFact]
        public async Task SignalsRestoreTheTerminalAndTypedAheadKeysReachTheNextPrompt() {
            string directory = Path.Combine(Path.GetTempPath(), "ConsoleMonster-Lifetime-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try {
                string script = Path.Combine(directory, "terminal_lifetime_pty.py");
                using (Stream resource = typeof(UnixInputProcessTests).Assembly.GetManifestResourceStream("ConsoleMonster.Tests.Input.Fixtures.terminal_lifetime_pty.py")!)
                using (FileStream target = File.Create(script)) { resource.CopyTo(target); }
                string host = typeof(TestHost.Program).Assembly.Location;
                string runtime = Path.ChangeExtension(typeof(UnixInputProcessTests).Assembly.Location, ".runtimeconfig.json");
                string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
                ProcessStartInfo info = new ProcessStartInfo("python3",
                    Quote(script) + " " + Quote(dotnet) + " " + Quote(host) + " " + Quote(runtime) + " " + Quote(Path.Combine(directory, "result"))) {
                    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (Process process = Process.Start(info)!) {
                    Task<string> output = process.StandardOutput.ReadToEndAsync();
                    Task<string> error = process.StandardError.ReadToEndAsync();
                    await Task.Run(() => process.WaitForExit());
                    Assert.True(process.ExitCode == 0, await output + await error);
                }
            } finally { Directory.Delete(directory, true); }
        }

        private static string Quote(string text) => CommandLine.Quote(text, CommandStyle.Windows);

        private sealed class UnixTheoryAttribute : TheoryAttribute {
            public UnixTheoryAttribute() {
                if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && !RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) { Skip = "A Unix PTY is required."; }
            }
        }

        private sealed class UnixFactAttribute : FactAttribute {
            public UnixFactAttribute() {
                if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && !RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) {
                    Skip = "A Linux or macOS PTY is required for the native terminal oracle.";
                }
            }
        }
    }
}
