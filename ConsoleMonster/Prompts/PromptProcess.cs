using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ConsoleMonster.Prompts {
    internal static class PromptProcess {
        internal static IReadOnlyList<string>? Read(string executable, string arguments, string directory, CancellationToken cancellation, bool acceptNoMatches = false) {
            cancellation.ThrowIfCancellationRequested();
            string? path = FindExecutable(executable);
            if (path == null) { return null; }
            using var process = new Process { StartInfo = new ProcessStartInfo {
                FileName = path, Arguments = arguments, WorkingDirectory = directory, UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
            }};
            var lines = new List<string>();
            var ended = new TaskSignal();
            int size = 0;
            bool overflow = false;
            process.OutputDataReceived += (_, args) => {
                if (args.Data == null) { ended.Signal(); }
                else if (args.Data.Length < 1024 * 1024 - size) { lines.Add(args.Data); size += args.Data.Length + 1; }
                else { overflow = true; }
            };
            process.ErrorDataReceived += (_, __) => { };
            try {
                if (!process.Start()) { return null; }
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                while (!process.WaitForExit(10)) { cancellation.ThrowIfCancellationRequested(); }
                ended.Wait(cancellation);
                return !overflow && (process.ExitCode == 0 || acceptNoMatches && process.ExitCode == 1) ? lines : null;
            } finally {
                try { if (!process.HasExited) { process.Kill(); } }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
        }

        internal static string? FindExecutable(string executable) {
            if (IsFullyQualified(executable)) { return File.Exists(executable) ? executable : null; }
            string name = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? executable + ".exe" : executable;
            string[] directories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator);
            foreach (string entry in directories) {
                string directory = entry.Trim().Trim('"');
                // Resolve only configured absolute search locations. Project directories can be untrusted.
                if (!IsFullyQualified(directory)) { continue; }
                string candidate = Path.Combine(directory, name);
                if (File.Exists(candidate)) { return candidate; }
            }
            return null;
        }

        internal static bool IsFullyQualified(string path) {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) { return path.StartsWith("/", StringComparison.Ordinal); }
            string normalized = path.Replace('/', '\\');
            if (normalized.StartsWith("\\\\", StringComparison.Ordinal)) { return normalized.Length > 2; }
            return normalized.Length >= 3 && char.IsLetter(normalized[0]) && normalized[1] == ':' && normalized[2] == '\\';
        }

        // Completion of the pipe may arrive just after the process exit notification.
        private sealed class TaskSignal {
            private readonly System.Threading.Tasks.TaskCompletionSource<bool> _source = new System.Threading.Tasks.TaskCompletionSource<bool>();
            internal void Signal() => _source.TrySetResult(true);
            internal void Wait(CancellationToken cancellation) => _source.Task.Wait(cancellation);
        }
    }
}
