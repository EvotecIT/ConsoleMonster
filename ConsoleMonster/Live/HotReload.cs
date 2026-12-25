using System;
using System.Diagnostics;
using System.Threading;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;

#if NET10_0_OR_GREATER
[assembly: System.Reflection.Metadata.MetadataUpdateHandler(typeof(ConsoleMonster.Live.HotReload))]
#endif

namespace ConsoleMonster.Live {
    /// <summary>
    /// Code edits applied to the running process (<c>dotnet watch</c>, an IDE's hot reload). The runtime calls
    /// <see cref="UpdateApplication"/>; live sessions, apps and prompts each keep a <see cref="Watcher"/> and redraw on their
    /// own thread, with the same widgets and state.
    /// </summary>
    internal static class HotReload {
        // dotnet watch prints its own message on the same terminal after the edit is applied, so the screen is drawn once more.
        private static readonly TimeSpan Settle = TimeSpan.FromSeconds(1);
        private static int _version;

        // Found by name through the assembly attribute; the runtime calls it after every applied edit.
        internal static void UpdateApplication(Type[]? updatedTypes) => Interlocked.Increment(ref _version);

        /// <summary>Tells one render loop when to redraw. Used by that loop's thread only.</summary>
        internal sealed class Watcher {
            private int _seen = Volatile.Read(ref _version);
            private Stopwatch? _applied;

            /// <summary>True once right after an edit and once more when the terminal has settled.</summary>
            internal bool Take() {
                int version = Volatile.Read(ref _version);
                if (version != _seen) {
                    _seen = version;
                    _applied = Stopwatch.StartNew();
                    return true;
                }
                if (_applied == null || _applied.Elapsed < Settle) { return false; }
                _applied = null;
                return true;
            }
        }

        /// <summary>Lets the typed tables in a layout read their items again, so edited column selectors show.</summary>
        internal static void RefreshTables(IWidget widget, int depth = 0) {
            if (widget is Table table) { table.OnHotReload(); }
            if (widget is IContainer container && depth < 32) {
                foreach (IWidget child in container.Children) { RefreshTables(child, depth + 1); }
            }
        }
    }
}
