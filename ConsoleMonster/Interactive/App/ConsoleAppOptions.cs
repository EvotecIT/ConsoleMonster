using System;
using System.Collections;
using System.Collections.Generic;
using ConsoleMonster.Live;
using ConsoleMonster.Input;
using PowerForge.Fluent;

namespace ConsoleMonster.Interactive {
    /// <summary>Input, live rendering and fallback settings for one application run.</summary>
    [Fluent]
    public sealed class ConsoleAppOptions {
        /// <summary>Host navigation, cancellation and palette gestures. Set individual gestures to null to release them to the app registry.</summary>
        public AppHostKeys Keys { get; set; } = new AppHostKeys();
        /// <summary>Lets the terminal generate signals for Ctrl+C and Ctrl+backslash. False keeps signal keys as input events, including the Commander's Ctrl+backslash.</summary>
        public bool SignalKeys { get; set; }
        /// <summary>
        /// App-wide keys. A key reaches the focused input's own bindings, then the input, then the current screen's
        /// bindings, then these; the first that matches wins. The footer is built from the same bindings, so it lists
        /// exactly the keys that work: a binding hidden by a nearer one with the same key is not shown.
        /// </summary>
        public IList<KeyBinding> KeyBindings { get; } = new List<KeyBinding>();
        /// <summary>App-thread registry routing after modal and cancellation handling, before focused-input handling. Return true when consumed.</summary>
        [Fluent("InterceptInput")]
        public Func<AppState, InputEvent, bool>? HandleInput { get; set; }
        /// <summary>Optional terminal handoff service, attached only for this run.</summary>
        public TerminalHandoff? TerminalHandoff { get; set; }
        /// <summary>Optional context footer. Null uses the key hints built from the app's key bindings; a FooterBar without hints or a source shows them too.</summary>
        public Layout.IWidget? Footer { get; set; }
        /// <summary>Optional typed modal form service for this run.</summary>
        public AppDialogs? Dialogs { get; set; }
        /// <summary>Optional app-thread bridge to the shared action runner for registry and dialog callbacks.</summary>
        public AppActions? Actions { get; set; }
        /// <summary>Optional minimum terminal width; zero permits any width.</summary>
        public int MinimumWidth { get; set; }
        /// <summary>Optional minimum terminal height; zero permits any height.</summary>
        public int MinimumHeight { get; set; }
        /// <summary>Passive commands shared by the app's buttons, palette and keyboard shortcuts.</summary>
        public IList<AppCommand> Command { get; } = new List<AppCommand>();
        /// <summary>Captures action rows on the app thread before confirmation. Null supplies an empty row set.</summary>
        [Fluent("SelectionBy")]
        public Func<AppState, IReadOnlyList<object?>>? Selection { get; set; }
        /// <summary>State key supplying one selected row or a collection to commands when Selection is unset.</summary>
        public string? SelectionKey { get; set; }

        internal IReadOnlyList<object?> CaptureSelection(AppState state) {
            if (Selection != null) { return Selection(state); }
            if (SelectionKey == null || !state.TryGetValue(SelectionKey, out object? value) || value == null) { return Array.Empty<object?>(); }
            var rows = new List<object?>();
            if (value is IEnumerable items && !(value is string) && !Data.DictionaryMemberSource.IsDictionary(value) && !(value is Layout.IWidget)) { foreach (object? item in items) { rows.Add(item); } }
            else { rows.Add(value); }
            return rows;
        }
        /// <summary>Optional mailbox for this run. The host drains it on the input thread and closes it on exit; create a new dispatcher for another run.</summary>
        public AppDispatcher? Dispatcher { get; set; }
        internal ConsoleAppOptions Copy() => (ConsoleAppOptions)MemberwiseClone();

        /// <summary>Shared prompt input, capture, capability, theme and language settings.</summary>
        public InteractiveOptions? Interactive { get; set; }

        /// <summary>
        /// Runs the app below the cursor in the normal screen instead of taking the whole window: the area is as tall as the
        /// content, and dialogs and lists make room for themselves. Output written meanwhile scrolls by above it, or goes to the
        /// app's log or action output when it has one. The mouse works
        /// where the terminal tells the cursor row without being asked (Windows); every action has a key.
        /// </summary>
        public bool Inline { get; set; }

        private double _heightPercent = 100;
        /// <summary>The most of the window an inline app may take, in percent of its height (default 100). Taller content is cut there with the focused input in view. Lists, grids and a read-only <see cref="TextEditor"/> scroll with the keyboard; a <see cref="Widgets.ScrollView"/> of plain text needs the mouse.</summary>
        public double HeightPercent {
            get => _heightPercent;
            set {
                if (double.IsNaN(value) || value <= 0 || value > 100) { throw new ArgumentOutOfRangeException(nameof(value)); }
                _heightPercent = value;
            }
        }

        /// <summary>Leaves the app's last view, without its footer, in the scrollback when it ends. By default the app leaves nothing behind.</summary>
        public bool KeepView { get; set; }

        /// <summary>Optional live-session configuration, set before the run begins. <see cref="LiveMode.Inline"/> there is the same as <see cref="Inline"/>.</summary>
        public LiveSessionOptions? Live { get; set; }

        /// <summary>Enables optional terminal mouse reporting for an interactive run. Keyboard operation is always available.</summary>
        public bool Mouse { get; set; } = true;

        /// <summary>Disables animation and limits redraws to once a second. Null follows Live.ReducedMotion and CONSOLEMONSTER_MOTION; accessible mode always enables it.</summary>
        public bool? ReducedMotion { get; set; }

        /// <summary>The default width below which column layouts stack; explicitly configured column thresholds take precedence.</summary>
        public int ReflowBelow { get; set; } = 60;

        /// <summary>Called on the owning input thread before the next read, for hosts that dispatch callbacks on that thread.</summary>
        [Fluent("PumpEvents")]
        public Action<AppState>? ProcessEvents { get; set; }
    }
}
