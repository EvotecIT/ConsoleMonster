using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading;

namespace ConsoleMonster.Prompts {
    internal static class PromptProcess {
        internal static IReadOnlyList<string>? Read(string executable, string arguments, string directory, CancellationToken cancellation) {
            cancellation.ThrowIfCancellationRequested();
            using var process = new Process { StartInfo = new ProcessStartInfo {
                FileName = executable, Arguments = arguments, WorkingDirectory = directory, UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
            }};
            var lines = new List<string>();
            var ended = new TaskSignal();
            int size = 0;
            process.OutputDataReceived += (_, args) => {
                if (args.Data == null) { ended.Signal(); }
                else if (size < 1024 * 1024) { lines.Add(args.Data); size += args.Data.Length + 1; }
            };
            process.ErrorDataReceived += (_, __) => { };
            try {
                if (!process.Start()) { return null; }
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                while (!process.WaitForExit(10)) { cancellation.ThrowIfCancellationRequested(); }
                ended.Wait(cancellation);
                return process.ExitCode == 0 ? lines : null;
            } finally {
                try { if (!process.HasExited) { process.Kill(); } }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
        }

        // Completion of the pipe may arrive just after the process exit notification.
        private sealed class TaskSignal {
            private readonly System.Threading.Tasks.TaskCompletionSource<bool> _source = new System.Threading.Tasks.TaskCompletionSource<bool>();
            internal void Signal() => _source.TrySetResult(true);
            internal void Wait(CancellationToken cancellation) => _source.Task.Wait(cancellation);
        }
    }
}
