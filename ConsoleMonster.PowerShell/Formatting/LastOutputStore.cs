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
        private Output _output = new Output();
        private Capture? _current;
        private int _limit = DefaultLimit;

        /// <summary>How many objects to keep. A lower limit also drops those already kept past it.</summary>
        internal int Limit {
            get => _limit;
            set {
                _limit = value;
                _output.Trim(value);
                for (Capture? capture = _current; capture != null; capture = capture.Outer) { capture.Trim(value); }
            }
        }

        /// <summary>How many objects the command displayed, including those past the limit.</summary>
        internal long Total => _output.Total;

        internal int Count => _output.Items.Count;

        /// <summary>A copy: showing the objects again replaces the list while it is being read.</summary>
        internal PSObject[] Snapshot() => _output.Items.ToArray();

        internal void Clear() {
            // A capture still running (Disable-ConsoleFormatting is itself a command) must not start over.
            for (Capture? capture = _current; capture != null; capture = capture.Outer) { capture.Stop(); }
            _output = new Output();
        }

        /// <summary>Observes the host's own output of one submitted command; null when there is nothing to keep for it.</summary>
        internal static IDefaultDisplayNativeSink? Observe(PSCmdlet sink, bool topLevel) {
            if (!topLevel || (ConsoleFormatting.Features & ConsoleFormattingFeature.LastOutput) == 0 || !ConsoleFormatting.Displayed(sink)) { return null; }
            return new Capture(FormattingSessionState.Current.LastOutput, PromptLevel(sink));
        }

        private static int PromptLevel(PSCmdlet sink) =>
            LanguagePrimitives.TryConvertTo(sink.SessionState.PSVariable.GetValue("NestedPromptLevel"), out int level) ? level : 0;

        internal void AddFormatted(PSObject value) => _current?.Process(value);

        // What a viewer or the engine wrote for the host to draw, rather than a result of the command.
        private static bool IsPresentation(PSObject value) {
            object raw = value.BaseObject;
            if (raw is ErrorRecord || raw is InformationalRecord || raw is InformationRecord || raw is ProgressRecord || raw is ConsoleRendering) { return true; }
            return raw.GetType().FullName?.StartsWith(FormatRecords, StringComparison.Ordinal) == true;
        }

        /// <summary>What one command displayed.</summary>
        private sealed class Output {
            internal readonly List<PSObject> Items = new List<PSObject>();
            internal long Total;

            internal void Add(PSObject value, int limit) {
                // Only the first objects are kept, so a limit raised after some were left out adds no later ones.
                if (Items.Count == Total && Items.Count < limit) { Items.Add(value); }
                Total++;
            }

            internal void Trim(int limit) {
                if (Items.Count > limit) { Items.RemoveRange(limit, Items.Count - limit); }
            }
        }

        private sealed class Capture : IDefaultDisplayNativeSink {
            private readonly LastOutputStore _store;
            private readonly int _level;
            private Output? _output;
            private bool _stopped;

            internal Capture(LastOutputStore store, int level) {
                _store = store;
                _level = level;
            }

            // A nested prompt submits commands while the outer one is still running. Each keeps its own output, and the one
            // that displayed something last is the last output.
            internal Capture? Outer { get; private set; }

            internal void Trim(int limit) => _output?.Trim(limit);

            internal void Stop() {
                _stopped = true;
                _output = null;
            }

            public void Begin() {
                // A prompt runs one command at a time, so an earlier capture of this level is over: a command that fails
                // upstream may never end its own, and keeping the link would keep its objects.
                Outer = _store._current;
                while (Outer != null && Outer._level >= _level) { Outer = Outer.Outer; }
                _store._current = this;
            }

            public void Process(PSObject value) {
                if (_stopped || value == null || IsPresentation(value)) { return; }
                _output ??= new Output();
                _store._output = _output;
                _output.Add(value, _store.Limit);
            }

            public void End() => Dispose();

            public void Dispose() {
                Stop();
                if (ReferenceEquals(_store._current, this)) { _store._current = Outer; }
                Outer = null;
            }
        }
    }
}
