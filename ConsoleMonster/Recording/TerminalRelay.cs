using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using ConsoleMonster.Output;

namespace ConsoleMonster.Sessions {
    /// <summary>Connects a child's pseudo-terminal to the physical terminal until the child exits.</summary>
    internal sealed class TerminalRelay {
        private readonly IPseudoTerminal _terminal;
        private readonly Action<string> _output;

        /// <param name="terminal">The child's terminal. The caller owns it.</param>
        /// <param name="output">Receives the child's output on a thread of its own, in order.</param>
        internal TerminalRelay(IPseudoTerminal terminal, Action<string> output) {
            _terminal = terminal;
            _output = output;
        }

        /// <summary>How long the child may run.</summary>
        internal TimeSpan Timeout { get; set; } = System.Threading.Timeout.InfiniteTimeSpan;

        /// <summary>Whether the physical terminal still turns a line feed into a new line.</summary>
        internal bool PreserveOutputProcessing { get; set; }

        /// <summary>Called on the calling thread before the child learns its new size.</summary>
        internal Action<int, int>? Resizing { get; set; }

        /// <summary>Relays until the child exits and its output is drained. Cancellation stops the child.</summary>
        /// <returns>The child's exit code.</returns>
        internal int Run(int width, int height, CancellationToken cancellation) {
            Exception? readerError = null;
            var reader = new Thread(() => {
                try { ReadOutput(); }
                catch (Exception error) { Interlocked.Exchange(ref readerError, error); }
            }) { IsBackground = true, Name = "ConsoleMonster child output" };
            reader.Start();
            try {
                using var input = new TerminalInputRelay(PreserveOutputProcessing);
                Stopwatch elapsed = Stopwatch.StartNew();
                using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                if (Timeout >= TimeSpan.Zero && Timeout.TotalMilliseconds < int.MaxValue) { limit.CancelAfter(Timeout); }
                while (!_terminal.HasExited) {
                    cancellation.ThrowIfCancellationRequested();
                    Exception? failure = Interlocked.CompareExchange(ref readerError, null, null);
                    if (failure != null) { throw new IOException("Child terminal output failed.", failure); }
                    if (Timeout >= TimeSpan.Zero && elapsed.Elapsed > Timeout) { throw TimedOut(); }
                    string keys = input.ReadAvailable();
                    // Resize may arrive with the same input batch. Apply it before delivering that batch.
                    if (TerminalSize.TryGet(out int nextWidth, out int nextHeight) && nextWidth > 1 && nextHeight > 1 && (nextWidth != width || nextHeight != height)) {
                        Resizing?.Invoke(nextWidth, nextHeight);
                        _terminal.Resize(nextWidth, nextHeight); width = nextWidth; height = nextHeight;
                    }
                    if (keys.Length > 0) {
                        try { _terminal.Write(Encoding.UTF8.GetBytes(keys), limit.Token); }
                        catch (IOException) when (_terminal.HasExited) { break; }
                        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { throw TimedOut(); }
                    }
                    input.Wait(10);
                }
                _terminal.Complete();
                if (!reader.Join(TimeSpan.FromSeconds(10))) { _terminal.Dispose(); if (!reader.Join(TimeSpan.FromSeconds(2))) { throw new IOException("Child output did not drain."); } }
                if (readerError != null) { throw new IOException("Child terminal output failed.", readerError); }
                return _terminal.ExitCode;
            } finally {
                _terminal.Stop();
                _terminal.Complete();
                if (reader.IsAlive && !reader.Join(TimeSpan.FromSeconds(10))) { _terminal.Dispose(); reader.Join(TimeSpan.FromSeconds(2)); }
            }
        }

        private static TimeoutException TimedOut() => new TimeoutException("The child terminal exceeded its time limit.");

        private void ReadOutput() {
            Decoder decoder = new UTF8Encoding(false).GetDecoder();
            var bytes = new byte[8192];
            var chars = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length)];
            while (true) {
                int length;
                try { length = _terminal.Read(bytes); }
                catch (IOException) when (_terminal.HasExited) {
                    // Windows reports a closed ConPTY output pipe as EOF after the child exits.
                    return;
                }
                if (length <= 0) { return; }
                _output(new string(chars, 0, decoder.GetChars(bytes, 0, length, chars, 0, false)));
            }
        }
    }
}
