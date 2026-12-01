using System;
using System.Threading;
using System.Threading.Tasks;

namespace ConsoleMonster.Prompts {
    /// <summary>Delays a repaint briefly so results that arrive close together share it; a later result gets its own.</summary>
    internal sealed class PromptRepaintGate {
        /// <summary>How long the first result waits for others before the repaint is requested.</summary>
        internal static readonly TimeSpan Window = TimeSpan.FromMilliseconds(75);
        private readonly Action<TimeSpan, Action> _schedule;
        private int _requested;

        internal PromptRepaintGate(Action<TimeSpan, Action>? schedule = null) {
            _schedule = schedule ?? ((due, repaint) => _ = Task.Delay(due).ContinueWith(_ => repaint(), TaskScheduler.Default));
        }

        /// <summary>Schedules <paramref name="repaint"/> unless one is already waiting to run.</summary>
        internal bool Request(Action repaint) {
            if (Interlocked.Exchange(ref _requested, 1) != 0) { return false; }
            _schedule(Window, () => {
                // Re-arm before drawing: a result that lands after this repaint reads its values needs another one.
                Interlocked.Exchange(ref _requested, 0);
                repaint();
            });
            return true;
        }

        /// <summary>Opens the gate for a new prompt.</summary>
        internal void Reset() => Interlocked.Exchange(ref _requested, 0);
    }
}
