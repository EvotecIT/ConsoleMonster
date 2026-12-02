using System;
using System.Threading;

namespace ConsoleMonster.Output {
    /// <summary>
    /// Whether overflow footers may give PowerShell advice ("pipe to Format-Table for every row"). The PowerShell module and
    /// its display host turn it on when they load; any other host gets the neutral form ("+169 more"), since its user has no
    /// pipeline to pipe to.
    /// </summary>
    internal static class HostHints {
        private static int _powerShell;
        private static readonly AsyncLocal<bool?> Scoped = new AsyncLocal<bool?>();

        /// <summary>Whether the current output goes to a PowerShell user.</summary>
        internal static bool PowerShell => Scoped.Value ?? Volatile.Read(ref _powerShell) != 0;

        /// <summary>Marks this process as a PowerShell host (called by the module and the display host as they load).</summary>
        internal static void UsePowerShell() => Volatile.Write(ref _powerShell, 1);

        /// <summary>Sets the hint style for the current asynchronous flow, for tests and hosts that render for another audience.</summary>
        /// <param name="powerShell">Whether to give PowerShell advice.</param>
        /// <returns>A scope that restores the previous style.</returns>
        internal static IDisposable Use(bool powerShell) {
            bool? previous = Scoped.Value;
            Scoped.Value = powerShell;
            return new Scope(previous);
        }

        private sealed class Scope : IDisposable {
            private readonly bool? _previous;
            private int _disposed;
            internal Scope(bool? previous) { _previous = previous; }
            public void Dispose() {
                if (Interlocked.Exchange(ref _disposed, 1) == 0) { Scoped.Value = _previous; }
            }
        }
    }
}
