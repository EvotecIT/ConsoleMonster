using System;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Input;
using ConsoleMonster.Output;
using ConsoleMonster.Styling;
using PowerForge.Fluent;

namespace ConsoleMonster.Interactive {
    /// <summary>
    /// Settings shared by prompts, menus and forms: how to interact (detected by default), where input comes from, the
    /// terminal profile, theme and labels. Every property is optional.
    /// </summary>
    [Fluent]
    public sealed class InteractiveOptions {
        private static InteractiveOptions _default = new InteractiveOptions();

        /// <summary>Process-wide defaults used when a prompt gets no options.</summary>
        public static InteractiveOptions Default {
            get => _default;
            set => _default = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Forces an interaction mode; null detects it (see <see cref="ResolveMode"/>).</summary>
        public InteractionMode? Mode { get; set; }

        /// <summary>Treats the session as non-interactive (PowerShell's <c>-NonInteractive</c>): prompts use defaults or fail.</summary>
        public bool NonInteractive { get; set; }

        internal bool IsNonInteractive => NonInteractive || IsSet("CONSOLEMONSTER_NONINTERACTIVE");

        /// <summary>
        /// Whether prompts, menus, pagers and apps take mouse input where the terminal reports it (default true). False,
        /// or <c>CONSOLEMONSTER_NOMOUSE=1</c>, leaves the mouse to the terminal (selection, scrollback); every action keeps
        /// its key.
        /// </summary>
        public bool Mouse { get; set; } = true;

        internal bool ResolveMouse() => Mouse && !IsSet("CONSOLEMONSTER_NOMOUSE");

        /// <summary>An input source instead of the console (a script in tests and demos).</summary>
        public IInputSource? Input {
            get {
                if (_input != null) {
                    return _input;
                }
                ITerminalTarget target = ResolveTarget();
                return target is ConsoleTarget ? null : target.Input;
            }
            set => _input = value;
        }

        /// <summary>
        /// Optional monotonic clock for grid and app action-log timestamps, relative to each action's start.
        /// Null uses real elapsed time. Simulations and capture recipes can supply a thread-safe clock such as
        /// <see cref="Live.SimulatedClock.Read"/>; the action worker may sample it from another thread.
        /// This does not replace action delays, cancellation, or input pacing.
        /// </summary>
        [NoFluent]
        public Func<TimeSpan>? ActionClock { get; set; }

        private IInputSource? _input;

        /// <summary>The terminal profile; null uses <see cref="Terminal.GetCurrentProfile"/>.</summary>
        public TerminalProfile? Profile { get; set; }

        /// <summary>The theme; null uses <see cref="Terminal.Theme"/>.</summary>
        public ITheme? Theme { get; set; }

        /// <summary>The built-in words; null uses <see cref="PromptLabels.Default"/>.</summary>
        public PromptLabels? Labels { get; set; }

        /// <summary>Line input and output for the line-based and accessible modes; null uses the console.</summary>
        public ILineConsole? LineConsole { get; set; }

        /// <summary>The most rows an inline prompt may take (default: the window height minus two, at most 20).</summary>
        public int? MaxInlineHeight { get; set; }

        /// <summary>
        /// Where prompts draw in <see cref="InteractionMode.Rich"/> mode (tests use a recording surface). Null picks the
        /// right one: inline below the cursor, or an overlay over a running live dashboard.
        /// </summary>
        /// <summary>
        /// Draws into memory instead of the terminal (with a scripted <see cref="Input"/>): every frame is kept on the capture,
        /// and the terminal profile defaults to the capture's size.
        /// </summary>
        public ScreenCapture? Capture { get; set; }

        private IPromptSurface? _surface;

        internal IPromptSurface? Surface {
            get => _surface ?? Capture?.Surface ?? (Input != null && ResolveTarget() is RecordingTarget recording ? recording.Screens.Surface : null);
            set => _surface = value;
        }

        internal PromptLabels ResolveLabels() {
            TerminalProfile profile = ResolveProfile();
            return Labels?.InTier(profile.Language, profile.Glyphs) ?? PromptLabels.For(profile.Language, profile.Glyphs);
        }

        internal ILineConsole ResolveLineConsole() => LineConsole ?? ConsoleLineConsole.Instance;

        internal TerminalProfile ResolveProfile() {
            TerminalProfile profile = Profile != null ? Terminal.ApplyProfilePolicy(Profile)
                : Capture != null ? Terminal.ApplyProfilePolicy(TerminalProfile.Fixed(Capture.Width, Capture.Height))
                : Terminal.GetTargetProfile(ResolveTarget());
            return Mode == InteractionMode.Accessible ? profile.WithAccessibility(true, true) : profile;
        }

        /// <summary>
        /// Where the prompt runs (see <see cref="ITerminalTarget"/>), or null for <see cref="Terminal.Target"/>. A target
        /// other than the console supplies the input (null input: nobody can answer, so defaults apply), the profile, and
        /// for a <see cref="RecordingTarget"/> the screen capture. <see cref="Input"/>, <see cref="Profile"/> and
        /// <see cref="Capture"/> still win when set.
        /// </summary>
        public ITerminalTarget? Target { get; set; }

        internal ITerminalTarget ResolveTarget() => Target ?? Terminal.Target;

        // Menus, forms and prompts that draw themselves use the target's writer and window; null keeps the process console.
        internal ITerminalWriter? ResolveSurfaceWriter() {
            ITerminalTarget target = ResolveTarget();
            return target is ConsoleTarget ? null : target.Writer;
        }

        internal Func<int[]?>? ResolveSurfaceSize() {
            ITerminalTarget target = ResolveTarget();
            if (target is ConsoleTarget) { return null; }
            if (target is IConsoleDriver driver) { return () => driver.TryGetWindow(out _, out _, out int width, out int height) ? new[] { width, height } : null; }
            return () => { TerminalProfile profile = Terminal.GetTargetProfile(target); return new[] { profile.Width, profile.Height }; };
        }

        internal ITheme ResolveTheme() => Theme ?? Terminal.Theme;

        // Host adapters keep static fallback on their ordinary output channel (for example PowerShell information records).
        internal Action<Layout.IWidget>? SnapshotOutput { get; set; }

        /// <summary>Writes one static view through the configured target, theme and capture without acquiring input.</summary>
        internal void PrintSnapshot(Layout.IWidget widget) {
            TerminalProfile profile = ResolveProfile();
            Canvas.RenderContext context = Terminal.CreateContext(profile, ResolveTheme());
            if (Capture != null) {
                Capture.Surface.Present(Rendering.FrameComposer.RenderBlock(widget, profile.Width, context), null);
                return;
            }
            if (SnapshotOutput != null && ResolveTarget() is ConsoleTarget) {
                using (Terminal.Use(ResolveTarget())) SnapshotOutput(widget);
                return;
            }
            using (Rendering.ITerminalOutput output = Terminal.CreateOutput(profile, ResolveTarget().Writer)) {
                foreach (Canvas.CellBuffer block in Terminal.RenderChunks(widget, profile.Width, context)) output.WriteBlock(block);
            }
            ResolveTarget().Writer?.Flush();
        }

        /// <summary>
        /// Picks the interaction mode: snapshot and non-interactive guards apply first; accessible environment/defaults precede a requested rich mode; then
        /// non-interactive sessions (the
        /// <see cref="NonInteractive"/> flag, <c>CONSOLEMONSTER_NONINTERACTIVE=1</c>, CI, redirected input without an input
        /// source) get <see cref="InteractionMode.None"/>; <c>CONSOLEMONSTER_ACCESSIBLE=1</c> gets
        /// <see cref="InteractionMode.Accessible"/>; consoles without VT get <see cref="InteractionMode.Line"/>; everything
        /// else <see cref="InteractionMode.Rich"/>.
        /// </summary>
        /// <returns>The mode.</returns>
        public InteractionMode ResolveMode() {
            if (Mode == InteractionMode.Snapshot) return InteractionMode.Snapshot;
            if (IsNonInteractive || Mode == InteractionMode.None) {
                return InteractionMode.None;
            }
            TerminalProfile profile = ResolveProfile();
            if (Input == null && ConsoleInput.Override == null && LineConsole == null
                && (profile.IsContinuousIntegration || profile.IsOutputRedirected || profile.Mode != OutputMode.Interactive)) {
                return InteractionMode.None;
            }
            bool accessible = profile.IsAccessible || Mode == InteractionMode.Accessible;
            if (Mode.HasValue) return accessible ? InteractionMode.Accessible : Mode.Value;
            if (accessible && LineConsole != null) return InteractionMode.Accessible;
            if (_input == null && Capture == null && !(ResolveTarget() is ConsoleTarget)) {
                // Another target answers with its own input, or nobody can answer.
                return Input != null ? (accessible ? InteractionMode.Accessible : InteractionMode.Rich) : InteractionMode.None;
            }
            if (Input != null || ConsoleInput.Override != null) {
                return accessible ? InteractionMode.Accessible : InteractionMode.Rich;
            }
            if (profile.IsContinuousIntegration) {
                return InteractionMode.None;
            }
            bool redirected;
            try {
                redirected = Console.IsInputRedirected;
            } catch (System.IO.IOException) {
                redirected = true;
            }
            if (redirected) {
                return LineConsole != null ? InteractionMode.Line : InteractionMode.None;
            }
            if (accessible) {
                return InteractionMode.Accessible;
            }
            if (profile.Mode != OutputMode.Interactive || !profile.SupportsVirtualTerminal || profile.IsOutputRedirected) {
                return InteractionMode.Line;
            }
            return InteractionMode.Rich;
        }

        /// <summary>Returns a copy.</summary>
        /// <returns>The copy.</returns>
        public InteractiveOptions Clone() {
            return (InteractiveOptions)MemberwiseClone();
        }

        private static bool IsSet(string name) {
            string? value = ConsoleSettings.Variable(name);
            return value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase);
        }
    }
}
