using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Input;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;

namespace ConsoleMonster.Interactive {
    /// <summary>Runs reactive input widgets in an ordinary layout, with callbacks on the input thread and live cell diffing.</summary>
    public static partial class ConsoleApp {
        /// <summary>Runs until Escape, input completion, cancellation or a requested exit, and returns the final state.</summary>
        /// <param name="layout">A layout containing named inputs and dependent display bindings.</param>
        /// <param name="state">Shared values, or null to create an empty state.</param>
        /// <param name="options">Input and rendering configuration.</param>
        /// <param name="cancellationToken">Cancels input and restores the terminal before returning control.</param>
        /// <returns>The final state, including every named input's committed value.</returns>
        /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
        public static AppState Run(IWidget layout, AppState? state = null, ConsoleAppOptions? options = null, CancellationToken cancellationToken = default) {
            if (layout == null) { throw new ArgumentNullException(nameof(layout)); }
            ConsoleAppOptions settings = options ?? new ConsoleAppOptions();
            if (settings.ReflowBelow < 1) { throw new ArgumentOutOfRangeException(nameof(options), AppMessages.Get("ReflowWidth")); }
            if (settings.Live?.Mode == LiveMode.Inline) {
                // A copy: the caller may choose another mode for the next app it starts with these options.
                settings = settings.Copy();
                settings.Inline = true;
                if (settings.Live!.InlineHeightFraction < 1) { settings.HeightPercent = settings.Live.InlineHeightFraction * 100; }
            }
            // Capability detection may enable Windows VT on Terminal's very first use. The session's
            // own guard starts later, so retain the entry mode across initialization and all exit paths.
            using TerminalGuard outputMode = new TerminalGuard(() => { }, false);
            InteractiveOptions interactive = (settings.Interactive ?? InteractiveOptions.Default).Clone();
            if (settings.Live?.Live != false && interactive.Capture == null && interactive.ResolveMode() == InteractionMode.Rich && interactive.ResolveTarget() is RecordingTarget recording) {
                interactive.Capture = recording.Screens;
            }
            TerminalProfile profile = AccessibilityPolicy.Resolve(interactive.ResolveProfile(), settings.ReducedMotion ?? settings.Live?.ReducedMotion);
            interactive.Profile = profile;
            bool snapshot = settings.Live?.Live == false || IsSnapshot(interactive);
            cancellationToken.ThrowIfCancellationRequested();
            AppState values = state ?? new AppState();
            values.BeginRun();
            using InputLease? lease = snapshot ? null : ConsoleInput.Acquire(interactive.Input);
            if (settings.SignalKeys) {
                if (lease?.Source is WindowsConsoleInput windows) { windows.EnableCancelKeyProcessing(); }
                else if (lease?.Source is ConsoleKeyInput console) { console.EnableCancelKeyProcessing(); }
            } else if (lease?.Source is ConsoleKeyInput console) {
                // The initial frame and ProcessEvents callback can run before the first Read.
                console.Activate();
            }
            RenderContext context = Terminal.CreateContext(profile, interactive.ResolveTheme());
            using (AppController app = new AppController(layout, values, context, settings.ReflowBelow, settings, cancellationToken, interactive.ActionClock, staticView: snapshot)) {
                if (snapshot) {
                    if (settings.Live?.Output != null && interactive.Capture == null) {
                        settings.Live.Output.WriteBlock(FrameComposer.RenderBlock(app.Root, profile.Width, context));
                    } else { interactive.PrintSnapshot(app.Root); }
                    return values;
                }
                CellBuffer initial = app.PrepareFrame(profile.Width, profile.Height);
                if (interactive.Capture != null) { interactive.Capture.Surface.Present(initial, null); }
                // A copy: what this run fills in must not reach the next app the caller starts with the same options.
                LiveSessionOptions live = settings.Live?.Copy() ?? new LiveSessionOptions {
                    CaptureConsole = interactive.Capture == null, TaskbarProgress = interactive.Capture == null
                };
                live.Profile ??= profile;
                live.ReducedMotion = settings.ReducedMotion ?? live.ReducedMotion;
                live.Theme ??= context.Theme;
                live.Target ??= interactive.ResolveTarget();
                // A capture or an output of the host's own shows the app somewhere else than the process's terminal, so
                // copied text leaves the editor only when the host named a target.
                app.CopyTo((live.Output == null && interactive.Capture == null) || settings.Live?.Target != null || interactive.Target != null ? live.Target : null);
                live.PrintFinalState = false;
                live.Mode = settings.Inline ? LiveMode.Inline : LiveMode.FullScreen;
                live.InlineHeightFraction = settings.HeightPercent / 100;
                if (settings.KeepView) { live.Summary ??= app.FinalView(); }
                // Output written during the app goes into the app (its action output or log), never below the footer. An inline
                // app without either lets the session print it above the area.
                bool ownsLog = !settings.Inline || app.Log.HasPlace;
                if (ownsLog) { live.LogTarget ??= AppLog.Id; }
                int[] captureWindow = new[] { 0, 0, profile.Width, profile.Height };
                if (interactive.Capture != null) {
                    live.Output = new AppCaptureOutput(interactive.Capture, profile) { Inline = settings.Inline };
                    live.WindowSource = () => Volatile.Read(ref captureWindow);
                }
                bool pointer = settings.Mouse && interactive.ResolveMouse();
                // Pointer reports count window rows, so an inline area takes the mouse only where its first row can be found.
                using (MouseReporting? mouse = MouseReporting.Open(pointer && (!settings.Inline || ConsoleCursor.CanQuery), interactive, profile, lease!.Source, live.Output != null))
                // The session guard owns screen output. This scope owns input and mouse state on
                // process exit too, when normal stack unwinding cannot be relied upon.
                using (TerminalGuard inputGuard = new TerminalGuard(() => {
                    try { mouse?.Dispose(); }
                    finally { lease.Dispose(); }
                }, false))
                using (LiveSession session = new LiveSession(app.Root, live)) {
                    if (ownsLog) { session.Register(app.Log); }
                    session.Start();
                    using IDisposable? handoff = settings.TerminalHandoff?.Attach(lease.Source, session, profile, cancellationToken);
                    bool eventsProcessed = false;
                    HotReload.Watcher hotReload = new HotReload.Watcher();
                    try {
                        AppEventLoop.Run(lease.Source, () => values.ExitRequested || !session.IsRunning, () => {
                            using IDisposable frameUpdate = session.UpdateFrame();
                            if (hotReload.Take()) { app.Rebuild(); }
                            app.Refresh(session, processEvents: !eventsProcessed);
                            eventsProcessed = false;
                        }, input => {
                                using IDisposable frameUpdate = session.UpdateFrame();

                                if (interactive.Capture != null && input.Kind == InputEventKind.Resize && input.Width > 0 && input.Height > 0) {
                                    Interlocked.Exchange(ref captureWindow, new[] { 0, 0, input.Width, input.Height });
                                }
                                if (input.Kind == InputEventKind.Mouse && settings.Inline && interactive.Capture == null) {
                                    int? origin = session.InlineOrigin();
                                    // A press above the area is not for the app; a drag that leaves it stays at its first row.
                                    if (origin == null || input.Row < origin.Value && input.MouseAction != MouseAction.Move && input.MouseAction != MouseAction.Up) { return; }
                                    input = input.WithPosition(input.Column, Math.Max(0, input.Row - origin.Value));
                                }
                                // A pointer aims at what is on screen. Where nothing draws between inputs (a recording that
                                // skips delays), lay the frame out first, so a click finds controls where the last input left them.
                                if (input.Kind == InputEventKind.Mouse && pointer && interactive.Capture != null && !session.DrawsBetweenUpdates) {
                                    int[] window = Volatile.Read(ref captureWindow);
                                    app.PrepareFrame(window[2], window[3]);
                                }
                                // A redraw can publish a different heading between keys in the same burst.
                                if (app.CommitLayoutValues()) { settings.ProcessEvents?.Invoke(values); }
                                app.Handle(input, pointer);
                                // Drain pipeline-owned callbacks before another event can capture an action's selection.
                                app.Refresh(session, processEvents: true);
                                eventsProcessed = true;
                        }, cancellationToken, endOnInputClosed: true);
                        if (session.Failure == null) {
                            using IDisposable frameUpdate = session.UpdateFrame();
                            app.Refresh(session, processEvents: !eventsProcessed);
                        }
                    } finally {
                        session.Dispose();
                        // A view that stays was already drawn as the last frame.
                        if (session.Failure == null && interactive.Capture != null && !settings.KeepView) {
                            int[] finalWindow = Volatile.Read(ref captureWindow);
                            interactive.Capture.Surface.Present(app.PrepareFrame(finalWindow[2], finalWindow[3]), null);
                        }
                        // Lines that had nowhere to show print once the screen is restored, also after a failure.
                        if (interactive.Capture == null) {
                            ITerminalWriter? writer = interactive.ResolveTarget().Writer;
                            foreach (string line in app.Log.Kept()) { writer?.Write(TextSanitizer.CleanOutput(line) + Environment.NewLine); }
                            writer?.Flush();
                        }
                    }
                    if (session.Failure is Exception failure) { ExceptionDispatchInfo.Capture(failure).Throw(); }
                    return values;
                }
            }
        }

        /// <summary>Runs the same input loop on a worker thread, preserving callback and input-lease thread affinity.</summary>
        /// <param name="layout">The layout.</param>
        /// <param name="state">Shared values, or null.</param>
        /// <param name="options">Input and rendering options.</param>
        /// <param name="cancellationToken">Cancels the application.</param>
        /// <returns>The final application state.</returns>
        public static Task<AppState> RunAsync(IWidget layout, AppState? state = null, ConsoleAppOptions? options = null, CancellationToken cancellationToken = default) =>
            Task.Run(() => Run(layout, state, options, cancellationToken), cancellationToken);

        // Whether a run with these options prints one static view because nobody can answer it.
        internal static bool IsSnapshot(InteractiveOptions interactive) =>
            interactive.ResolveMode() != InteractionMode.Rich || (SnapshotRequested() && interactive.Input == null && ConsoleInput.Override == null);

        private static bool SnapshotRequested() {
            string? value = Environment.GetEnvironmentVariable("CONSOLEMONSTER_SNAPSHOT");
            return value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase);
        }

    }
}
