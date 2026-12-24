using System;
using System.Collections.Generic;
using System.Management.Automation;
using ConsoleMonster.PowerShell.Display;

namespace ConsoleMonster.PowerShell {
    /// <summary>
    /// Hands a Format-* proxy's input to the last output: the proxy draws its own view, so the originals never reach Out-Default.
    /// </summary>
    internal sealed class FormattedOutput {
        private readonly LastOutputStore _store = FormattingSessionState.Current.LastOutput;

        /// <summary>Called by the proxy for each input object it is about to format for the console.</summary>
        /// <param name="value">The original object.</param>
        public void Add(PSObject? value) { if (value != null) { _store.AddFormatted(value); } }
    }

    /// <summary>
    /// The original objects the last command displayed, for Get-ConsoleLastOutput. One runspace owns it. Only the first
    /// <see cref="Limit"/> objects are referenced and the rest are counted. The references go as soon as another command
    /// displays its first object, and when the feature is turned off, the module is removed or the runspace closes.
    /// </summary>
    internal sealed class LastOutputStore {
        internal const int DefaultLimit = 1000;
        private const string FormatRecords = "Microsoft.PowerShell.Commands.Internal.Format.";
        private List<PSObject> _items = new List<PSObject>();
        private Capture? _current;

        internal int Limit { get; set; } = DefaultLimit;

        /// <summary>How many objects the command displayed, including those past the limit.</summary>
        internal long Total { get; private set; }

        internal int Count => _items.Count;

        /// <summary>A copy: showing the objects again replaces the list while it is being read.</summary>
        internal PSObject[] Snapshot() => _items.ToArray();

        internal void Clear() {
            // A capture still running (Disable-ConsoleFormatting is itself a command) must not start over.
            for (Capture? capture = _current; capture != null; capture = capture.Outer) { capture.Stop(); }
            Replace();
        }

        private void Replace() {
            _items = new List<PSObject>();
            Total = 0;
        }

        /// <summary>Observes the host's own output of one submitted command; null when there is nothing to keep for it.</summary>
        internal static IDefaultDisplayNativeSink? Observe(PSCmdlet sink, bool topLevel) {
            if (!topLevel || (ConsoleFormatting.Features & ConsoleFormattingFeature.LastOutput) == 0 || !ConsoleFormatting.Displayed(sink)) { return null; }
            return new Capture(FormattingSessionState.Current.LastOutput);
        }

        internal void AddFormatted(PSObject value) => _current?.Process(value);

        // What a viewer or the engine wrote for the host to draw, rather than a result of the command.
        private static bool IsPresentation(PSObject value) {
            object raw = value.BaseObject;
            if (raw is ErrorRecord || raw is InformationalRecord || raw is InformationRecord || raw is ProgressRecord || raw is ConsoleRendering) { return true; }
            return raw.GetType().FullName?.StartsWith(FormatRecords, StringComparison.Ordinal) == true;
        }

        private sealed class Capture : IDefaultDisplayNativeSink {
            private readonly LastOutputStore _store;
            private bool _started;
            private bool _stopped;

            internal Capture(LastOutputStore store) { _store = store; }

            // A nested prompt submits commands while the outer one is still running.
            internal Capture? Outer { get; private set; }

            internal void Stop() => _stopped = true;

            public void Begin() {
                Outer = _store._current;
                _store._current = this;
            }

            public void Process(PSObject value) {
                if (_stopped || value == null || IsPresentation(value)) { return; }
                if (!_started) {
                    _started = true;
                    _store.Replace();
                }
                _store.Total++;
                if (_store._items.Count < _store.Limit) { _store._items.Add(value); }
            }

            public void End() => Dispose();

            public void Dispose() {
                _stopped = true;
                if (ReferenceEquals(_store._current, this)) { _store._current = Outer; }
                Outer = null;
            }
        }
    }
}
