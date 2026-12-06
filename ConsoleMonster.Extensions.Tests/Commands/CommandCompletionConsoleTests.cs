using System;
using System.IO;
using System.Threading.Tasks;
using ConsoleMonster.Commands;
using Xunit;

namespace ConsoleMonster.Extensions.Tests.Commands {
    [CollectionDefinition(nameof(ProcessConsoleCollection), DisableParallelization = true)]
    public sealed class ProcessConsoleCollection {
    }

    // These tests replace the process's standard output, so nothing else may run beside them.
    [Collection(nameof(ProcessConsoleCollection))]
    public sealed class CommandCompletionConsoleTests {
        [Fact]
        public async Task AnAppWithoutItsOwnOutputWritesTheScriptAndAnswersToStandardOutput() {
            var app = new CommandApp("tool") { new Command("load", "Loads a file.") };
            app.ShellCompletion = true;
            app.HandleCancelKey = false;
            TextWriter original = Console.Out;
            var captured = new StringWriter();
            Console.SetOut(captured);
            try {
                Assert.Equal(ExitCode.Success, await app.RunAsync(new[] { "completion", "zsh" }));
                Assert.Contains("compdef _tool_complete tool", captured.ToString());
                captured.GetStringBuilder().Clear();

                Assert.Equal(ExitCode.Success, await app.RunAsync(new[] { "__complete", "lo" }));
                Assert.Equal("load\tLoads a file.\n", captured.ToString());
            } finally {
                Console.SetOut(original);
            }
        }
    }
}
