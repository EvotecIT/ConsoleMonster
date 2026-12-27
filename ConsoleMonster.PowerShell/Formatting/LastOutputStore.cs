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
        private ShownOutput? _shown;
        // What the command before showed, for the error that stopped it.
        private ShownOutput? _before;
        private int _limit = DefaultLimit;

        /// <summary>How many objects to keep. A lower limit also drops those already kept past it.</summary>
        internal int Limit {
            get => _limit;
            set {
                _limit = value;
                _output.Trim(value);
                _shown?.Trim(value);
                for (Capture? capture = _current; capture != null; capture = capture.Outer) { capture.Trim(value); }
            }
        }

        /// <summary>How many objects the command displayed, including those past the limit.</summary>
        internal long Total => _output.Total;

        internal int Count => _output.Items.Count;

        /// <summary>What the last command that showed anything put on the screen, errors and drawn views included; null when there is nothing.</summary>
        internal ShownOutput? Shown => _shown;

        /// <summary>A copy: showing the objects again replaces the list while it is being read.</summary>
        internal PSObject[] Snapshot() => _output.Items.ToArray();

        internal void Clear() {
            // A capture still running (Disable-ConsoleFormatting is itself a command) must not start over.
            for (Capture? capture = _current; capture != null; capture = capture.Outer) { capture.Stop(); }
            _output = new Output();
            _shown = _before = null;
            Terminal.ViewShown = null;
        }

        /// <summary>Observes the host's own output of one submitted command; null when there is nothing to keep for it.</summary>
        internal static IDefaultDisplayNativeSink? Observe(PSCmdlet sink, bool topLevel) {
            if (!topLevel || (ConsoleFormatting.Features & ConsoleFormattingFeature.LastOutput) == 0 || !ConsoleFormatting.Displayed(sink)) { return null; }
            return new Capture(FormattingSessionState.Current.LastOutput, PromptLevel(sink), sink.MyInvocation.PipelineLength == 1);
        }

        private static int PromptLevel(PSCmdlet sink) =>
            LanguagePrimitives.TryConvertTo(sink.SessionState.PSVariable.GetValue("NestedPromptLevel"), out int level) ? level : 0;

        internal void AddFormatted(PSObject value) => _current?.Process(value);

        /// <summary>Called for each object that PowerShell itself draws for the running command.</summary>
        internal void AddShown(PSObject value) => _current?.Show(value);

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
            private readonly bool _alone;
            private Output? _output;
            private ShownOutput? _shown;
            private bool _stopped;

            /// <param name="store">The store.</param>
            /// <param name="level">The nested prompt level.</param>
            /// <param name="alone">Whether nothing is before Out-Default: the host then reports what stopped the command before.</param>
            internal Capture(LastOutputStore store, int level, bool alone) {
                _store = store;
                _level = level;
                _alone = alone;
            }

            // A nested prompt submits commands while the outer one is still running. Each keeps its own output, and the one
            // that displayed something last is the last output.
            internal Capture? Outer { get; private set; }

            internal void Trim(int limit) {
                _output?.Trim(limit);
                _shown?.Trim(limit);
            }

            internal void Stop() {
                _stopped = true;
                _output = null;
                _shown = null;
            }

            public void Begin() {
                // A prompt runs one command at a time, so an earlier capture of this level is over: a command that fails
                // upstream may never end its own, and keeping the link would keep its objects.
                Outer = _store._current;
                // The error that stopped a command comes in a pipeline of its own; it belongs to what that command showed.
                ShownOutput? before = Outer?._level == _level ? Outer._shown : _store._before;
                _store._before = null;
                if (_alone) { _shown = before; }
                while (Outer != null && Outer._level >= _level) { Outer = Outer.Outer; }
                _store._current = this;
                Terminal.ViewShown = Show;
            }

            private ShownOutput? Text() {
                if (_stopped) { return null; }
                return _store._shown = _shown ??= new ShownOutput();
            }

            internal void Show(PSObject value) => Text()?.Add(value, _store.Limit);

            private void Show(string view) => Text()?.Add(view);

            // The host reports a line it could not parse in the same way as an error that stopped a command, but the line
            // never ran. A parser error from a command or a script names it.
            private static bool IsUnparsedLine(PSObject value) => value.BaseObject is ErrorRecord error
                && error.CategoryInfo.Category == ErrorCategory.ParserError
                && error.FullyQualifiedErrorId.IndexOf(',') < 0
                && string.IsNullOrEmpty(error.InvocationInfo?.ScriptName);

            public void Process(PSObject value) {
                if (_alone && value != null && IsUnparsedLine(value)) { _shown = null; }
                if (_stopped || value == null || IsPresentation(value)) { return; }
                _output ??= new Output();
                _store._output = _output;
                _output.Add(value, _store.Limit);
            }

            public void End() => Dispose();

            public void Dispose() {
                if (_shown != null) { _store._before = _shown; }
                Stop();
                if (ReferenceEquals(_store._current, this)) {
                    _store._current = Outer;
                    Terminal.ViewShown = null;
                    if (Outer != null) { Terminal.ViewShown = Outer.Show; }
                }
                Outer = null;
            }
        }
    }
}
