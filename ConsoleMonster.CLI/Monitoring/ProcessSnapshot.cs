using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;

namespace ConsoleMonster.CLI.Monitoring {
    internal sealed record ProcessSnapshot(int Id, string Name, long? WorkingSet, TimeSpan? CpuTime) {
        internal static IReadOnlyList<ProcessSnapshot> Read(CancellationToken token) {
            Process[] processes = Process.GetProcesses();
            try {
                var rows = new List<ProcessSnapshot>(processes.Length);
                foreach (Process process in processes) {
                    token.ThrowIfCancellationRequested();
                    // A process may exit or deny access between any two property reads.
                    try {
                        int id = process.Id;
                        if (id == 0) { continue; } // The system idle task is not a consumer of CPU time.
                        string name = process.ProcessName;
                        long? memory = null;
                        TimeSpan? cpu = null;
                        try { memory = process.WorkingSet64; } catch (Exception ex) when (Unavailable(ex)) { }
                        try { cpu = process.TotalProcessorTime; } catch (Exception ex) when (Unavailable(ex)) { }
                        rows.Add(new ProcessSnapshot(id, name, memory, cpu));
                    } catch (Exception ex) when (Unavailable(ex)) { }
                }
                return rows;
            } finally {
                foreach (Process process in processes) { process.Dispose(); }
            }
        }

        private static bool Unavailable(Exception ex) =>
            ex is InvalidOperationException or Win32Exception or NotSupportedException or UnauthorizedAccessException;
    }
}
