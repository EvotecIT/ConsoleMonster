using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Interop;

namespace ConsoleMonster.Sessions {
    /// <summary>
    /// Answers the recorded shell's questions about its last output. Only the same user can connect, and a question must
    /// carry a secret. The shell's environment only has a ticket for it that works once: programs that the profile starts
    /// inherit the environment, and what they have is worthless as soon as the shell connected.
    /// </summary>
    internal sealed class ShellOutputServer : IDisposable {
        private const int MaximumQuestion = 256;
        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
        private readonly string _secret;
        private readonly string _pipe;
        private string? _ticket = Guid.NewGuid().ToString("N");
        private readonly ShellTranscript _transcript;
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly Task _serving;

        internal ShellOutputServer(string secret, ShellTranscript transcript) {
            _secret = secret;
            _transcript = transcript;
            string name = "cm-shell-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            // A full path stays right when a profile gives the shell another temporary folder. Socket paths are short.
            _pipe = Path.DirectorySeparatorChar != '/' ? name
                : Encoding.UTF8.GetByteCount(Path.GetTempPath()) + name.Length < 100 ? Path.Combine(Path.GetTempPath(), name) : "/tmp/" + name;
            NamedPipeServerStream first = Create();
            _serving = Task.Run(() => Serve(first));
        }

        /// <summary>What the shell needs to connect.</summary>
        internal string Address => _ticket + ";" + _pipe;

        private NamedPipeServerStream Create() {
#if NET10_0_OR_GREATER
            return new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
#elif NET472
            PipeSecurity security = new PipeSecurity();
            using (System.Security.Principal.WindowsIdentity user = System.Security.Principal.WindowsIdentity.GetCurrent()) {
                security.AddAccessRule(new PipeAccessRule(user.User!, PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
            }
            return new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
#else
            return new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
#endif
        }

        private async Task Serve(NamedPipeServerStream pipe) {
            using (pipe) {
                while (!_stop.IsCancellationRequested) {
                    try {
                        await pipe.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                        using (CancellationTokenSource patience = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token)) {
                            patience.CancelAfter(Patience);
                            await Answer(pipe, patience.Token).ConfigureAwait(false);
                        }
                    } catch (OperationCanceledException) {
                        if (_stop.IsCancellationRequested) { return; }
                    } catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) {
                        // The other side went away, or belongs to someone else.
                    } catch (TimeoutException) {
                        // No answer is better than one from before the question; the shell reports it.
                    } catch (ObjectDisposedException) { return; }
                    try { if (pipe.IsConnected) { pipe.Disconnect(); } }
                    catch (Exception error) when (error is IOException || error is InvalidOperationException) { return; }
                }
            }
        }

        // Question: ticket;name;connect or secret;name;copy|read, and a line feed. Answer: none|whole|cut, a line feed and the text.
        private async Task Answer(NamedPipeServerStream pipe, CancellationToken cancellation) {
            byte[] bytes = new byte[MaximumQuestion];
            int length = 0;
            while (length == 0 || bytes[length - 1] != (byte)'\n') {
                if (length == bytes.Length) { return; }
                int count = await pipe.ReadAsync(bytes, length, bytes.Length - length, cancellation).ConfigureAwait(false);
                if (count == 0) { return; }
                length += count;
            }
            string[] question = Encoding.UTF8.GetString(bytes, 0, length - 1).Split(';');
            if (question.Length != 3) { return; }
            bool connect = question[2] == "connect" && _ticket != null && question[0] == _ticket;
            if (connect) { _ticket = null; }
            else if (question[0] != _secret) { return; }
            ShellOutput? output = connect ? new ShellOutput(_secret, false) : _transcript.Answer(question[1], question[2] == "copy", TimeSpan.FromSeconds(3));
            byte[] answer = Encoding.UTF8.GetBytes((output == null ? "none" : output.Cut ? "cut" : "whole") + "\n" + output?.Text);
            await pipe.WriteAsync(answer, 0, answer.Length, cancellation).ConfigureAwait(false);
            await pipe.FlushAsync(cancellation).ConfigureAwait(false);
            // Disconnecting on Windows drops what the shell has not read yet.
            if (Path.DirectorySeparatorChar != '/') {
                // Waits no longer than the question may take. Disconnecting then ends the drain with an error of no interest.
                Task drain = Task.Run(() => { try { pipe.WaitForPipeDrain(); } catch (Exception error) when (error is IOException || error is InvalidOperationException) { } });
                await Task.WhenAny(drain, Task.Delay(Timeout.Infinite, cancellation)).ConfigureAwait(false);
            }
        }

        public void Dispose() {
            _stop.Cancel();
            try { _serving.Wait(TimeSpan.FromSeconds(2)); } catch (AggregateException) { }
        }
    }

    /// <summary>The recorded shell's side: marks its commands and reads back what the last one showed.</summary>
    internal sealed class ShellOutputClient {
        internal const string Variable = "CONSOLEMONSTER_SHELL";
        private readonly string _secret;
        private readonly string _pipe;

        private ShellOutputClient(string secret, string pipe) { _secret = secret; _pipe = pipe; }

        /// <summary>The connection of this process, when it is a recorded shell.</summary>
        internal static ShellOutputClient? Current { get; private set; }

        /// <summary>Takes the connection from the environment. Throws when the recorded shell does not answer.</summary>
        internal static ShellOutputClient? Connect() {
            string? address = Environment.GetEnvironmentVariable(Variable);
            Environment.SetEnvironmentVariable(Variable, null);
            int end = address?.IndexOf(';') ?? -1;
            if (end <= 0) { return Current; }
            string ticket = address!.Substring(0, end), pipe = address.Substring(end + 1);
            ShellOutput? secret = Send(pipe, ticket + ";;connect");
            return Current = secret == null ? null : new ShellOutputClient(secret.Text, pipe);
        }

        /// <summary>Forgets the connection of a session that cannot mark its commands.</summary>
        internal static void Disconnect() => Current = null;

        /// <summary>Marks the output at this point.</summary>
        internal void Mark(string mark) {
            byte[] bytes = Encoding.ASCII.GetBytes(ShellTranscript.Mark(_secret, mark));
            Console.Out.Flush();
            // Straight to the terminal, also while something else receives Console.Out.
            using (new WindowsOutputModeScope(true))
            using (Stream output = Console.OpenStandardOutput()) {
                output.Write(bytes, 0, bytes.Length);
                output.Flush();
            }
        }

        /// <summary>What the last command showed, or null when there is nothing.</summary>
        /// <param name="copy">Whether what follows is a message about this text; <see cref="ShellTranscript.Resume"/> marks its end.</param>
        internal ShellOutput? Read(bool copy) {
            string question = Guid.NewGuid().ToString("N");
            Mark(ShellTranscript.Ask + question);
            return Send(_pipe, _secret + ";" + question + ";" + (copy ? "copy" : "read"));
        }

        private static ShellOutput? Send(string address, string question) {
#if NET10_0_OR_GREATER
            const PipeOptions options = PipeOptions.CurrentUserOnly;
#else
            const PipeOptions options = PipeOptions.None;
#endif
            using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", address, PipeDirection.InOut, options)) {
                try { pipe.Connect(5000); }
                catch (TimeoutException error) { throw new IOException("The recorded shell did not answer.", error); }
                byte[] bytes = Encoding.UTF8.GetBytes(question + "\n");
                pipe.Write(bytes, 0, bytes.Length);
                pipe.Flush();
                using (StreamReader reader = new StreamReader(pipe, new UTF8Encoding(false))) {
                    string? state = reader.ReadLine();
                    if (state == null) { throw new IOException("The recorded shell did not answer."); }
                    string text = reader.ReadToEnd();
                    return state == "none" ? null : new ShellOutput(text, state == "cut");
                }
            }
        }
    }
}
