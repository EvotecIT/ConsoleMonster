using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using ConsoleMonster.Sessions;
using Xunit;

namespace ConsoleMonster.Tests.Sessions {
    public sealed class RecordedShellSafetyTests {
        [Fact]
        public void TheTicketFromTheEnvironmentOpensTheOutputOnlyOnce() {
            ShellTranscript transcript = new ShellTranscript("secret", 20, 5, 100);
            transcript.Accept(ShellTranscript.Mark("secret", ShellTranscript.Run) + "private" + ShellTranscript.Mark("secret", ShellTranscript.End)
                + ShellTranscript.Mark("secret", ShellTranscript.Ask + "q"), text => { });
            using (ShellOutputServer server = new ShellOutputServer("secret", transcript)) {
                string[] address = server.Address.Split(new[] { ';' }, 2);
                Assert.DoesNotContain("secret", server.Address);

                Assert.Equal(string.Empty, Send(address[1], address[0] + ";q;read"));
                Assert.Equal("whole\nsecret", Send(address[1], address[0] + ";;connect"));
                Assert.Equal(string.Empty, Send(address[1], address[0] + ";;connect"));
                Assert.Equal("whole\nprivate", Send(address[1], "secret;q;read"));
            }
        }

        private static string Send(string address, string question) {
            using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", address, PipeDirection.InOut)) {
                pipe.Connect(5000);
                byte[] bytes = Encoding.UTF8.GetBytes(question + "\n");
                pipe.Write(bytes, 0, bytes.Length);
                using (StreamReader reader = new StreamReader(pipe)) { return reader.ReadToEnd(); }
            }
        }

        [UnixFact]
        public void CancellationEndsInputThatTheProgramDoesNotRead() {
            SessionRecordingOptions options = new SessionRecordingOptions { Shell = "/bin/sh", WorkingDirectory = "/" };
            options.Arguments.Add("-c");
            options.Arguments.Add("stty raw -echo; printf ready; sleep 60");
            using (UnixPseudoTerminal terminal = new UnixPseudoTerminal(options))
            using (CancellationTokenSource limit = new CancellationTokenSource()) {
                StringBuilder shown = new StringBuilder();
                byte[] bytes = new byte[256];
                while (shown.ToString().IndexOf("ready", StringComparison.Ordinal) < 0) {
                    int count = terminal.Read(bytes);
                    Assert.True(count > 0, shown.ToString());
                    shown.Append(Encoding.UTF8.GetString(bytes, 0, count));
                }
                limit.CancelAfter(200);

                Assert.Throws<OperationCanceledException>(() => terminal.Write(new byte[1024 * 1024], limit.Token));
                Assert.False(terminal.HasExited);
            }
        }

        private sealed class UnixFactAttribute : FactAttribute {
            public UnixFactAttribute() {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) { Skip = "Uses a Unix pseudo-terminal."; }
            }
        }
    }
}
