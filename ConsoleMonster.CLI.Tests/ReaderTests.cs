using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Tests.FileSystem;
using Xunit;

namespace ConsoleMonster.CLI.Tests {
    public sealed class ReaderTests {
        [Fact]
        public async Task PipedMarkdownRendersThroughTheLastLineWithoutInteractiveOutput() {
            var result = await Read("# Notes\n\n**start**\n\n" + new string('x', 160) + "\n\nfinish", "-", "--width", "32");
            Assert.Equal(0, result.Code);
            Assert.Empty(result.Error);
            Assert.Contains("start", result.Output);
            Assert.DoesNotContain("**start**", result.Output);
            Assert.DoesNotContain('\u001b', result.Output);
            Assert.DoesNotContain(new string('x', 33), result.Output);
            Assert.Contains("finish", result.Output);
        }

        [Fact]
        public async Task FileExtensionSelectsMarkdownAndExplicitCodeKeepsTheOriginalSource() {
            using var temp = new TempFolder();
            string path = temp.File("sample guide.MD", "# First\n\n## Second\n\n**body**");
            var document = await Read("", path, "--toc", "--watch");
            Assert.Equal(0, document.Code);
            Assert.Empty(document.Error);
            Assert.Equal(2, document.Output.Split("Second").Length - 1);
            Assert.DoesNotContain("**body**", document.Output);

            var code = await Read("", path, "--format", "code");
            Assert.Equal(0, code.Code);
            Assert.Contains("## Second", code.Output);
            Assert.Contains("**body**", code.Output);
        }

        [Theory]
        [InlineData("--watch")]
        [InlineData("--images")]
        public async Task FileOnlyOptionsRejectStdinBeforeRendering(string option) {
            var result = await Read("", "-", option);
            Assert.Equal(2, result.Code);
            Assert.Empty(result.Output);
            Assert.Contains(option, result.Error);
        }

        [Fact]
        public async Task OversizedStdinFailsWithoutWritingAPartialDocument() {
            var result = await Read(new string('a', 4 * 1024 * 1024 + 1), "-");
            Assert.Equal(1, result.Code);
            Assert.Empty(result.Output);
            Assert.Contains("4 MiB", result.Error);
        }

        [Fact]
        public async Task ShortLinesCannotExpandIntoAnOversizedCodeFrame() {
            var result = await Read(new string('\n', 10000), "-", "--format", "code", "--width", "500");
            Assert.Equal(1, result.Code);
            Assert.Empty(result.Output);
            Assert.Contains("4,194,304 cells", result.Error);
        }

        [Fact]
        public async Task SingleSourceLineCannotExceedTheWrappedRowBudget() {
            var result = await Read(new string('x', 150000), "-", "--format", "code", "--width", "1");
            Assert.Equal(1, result.Code);
            Assert.Empty(result.Output);
            Assert.Contains("131,072 rows", result.Error);
        }

        private static async Task<(int Code, string Output, string Error)> Read(string input, params string[] arguments) {
            string root = AppContext.BaseDirectory;
            var start = new ProcessStartInfo("dotnet") {
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                ArgumentList = {
                    "exec", "--runtimeconfig", Path.Combine(root, "ConsoleMonster.CLI.Tests.runtimeconfig.json"),
                    "--depsfile", Path.Combine(root, "ConsoleMonster.CLI.Tests.deps.json"), Path.Combine(root, "cmon.dll"), "view"
                }
            };
            foreach (string arg in arguments) { start.ArgumentList.Add(arg); }
            start.Environment["CONSOLEMONSTER_COLOR"] = "none";
            start.Environment["CONSOLEMONSTER_GLYPHS"] = "ascii";
            start.Environment["CONSOLEMONSTER_CULTURE"] = "en-US";
            start.Environment["CONSOLEMONSTER_THEME"] = "dark";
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
