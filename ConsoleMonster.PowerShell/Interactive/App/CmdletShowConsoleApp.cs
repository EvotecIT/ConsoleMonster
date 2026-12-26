using System;
using System.Collections;
using System.Management.Automation;
using ConsoleMonster.Widgets;
using System.Threading;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;

namespace ConsoleMonster.PowerShell {
    /// <summary>Runs native input controls and dependent displays in a console application.</summary>
    /// <remarks>
    /// <para>Show-ConsoleApp builds the layout once. Input, control callbacks, dependent builders and key bindings run on the caller's PowerShell thread.</para>
    /// <para>App screens
    /// -----------</para>
    /// <para>Adjacent New-ConsoleScreen commands form a screen stack. The footer shows keys available to the focused control, the current screen and the app, including keys supplied through KeyBinding. Escape exits from the first screen. Cancellation restores the terminal. Use PassThru to receive the final app state as one ordinary hashtable when the app exits.</para>
    /// <para>Static snapshot
    /// ---------------</para>
    /// <para>Redirected output, CI and non-interactive sessions render the initialized app once. Mode Snapshot requests that view explicitly. CONSOLEMONSTER_SNAPSHOT=1 also selects it when there is no input source. CONSOLEMONSTER_INPUT supplies scripted keys for an app run.</para>
    /// </remarks>
    /// <example>
    /// <para>Filter application data without leaving PowerShell</para>
    /// <code>
    /// $servers = @(
    ///     [pscustomobject]@{ Name = 'web01'; Status = 'Pass' }
    ///     [pscustomobject]@{ Name = 'web02'; Status = 'Warn' }
    /// )
    /// $appOptions = @{
    ///     PassThru = $true
    ///     Content = {
    ///         $textInputOptions = @{
    ///             Key = 'Query'
    ///             OnChange = { param($Value, $State) $State.Edits = 1 + $State.Edits }
    ///         }
    ///         New-ConsoleTextInput @textInputOptions
    ///         $tableOptions = @{
    ///             Bind = { $servers | Where-Object Name -Like "*$($State.Query)*" }
    ///             Property = @('Name', 'Status')
    ///         }
    ///         New-ConsoleTable @tableOptions
    ///         New-ConsoleBinding -Content { "Edits: $($State.Edits)" }
    ///     }
    /// }
    /// Show-ConsoleApp @appOptions</code>
    /// </example>
    /// <example>
    /// <para>Add app-wide keys; the footer lists them</para>
    /// <code>
    /// $appOptions = @{
    ///     PassThru = $true
    ///     Title = 'Counter'
    ///     KeyBinding = ([ordered]@{
    ///             '+' = 'add', { param($State) $State.Count = 1 + $State.Count }
    ///             r = 'reset', { param($State) $State.Count = 0 }
    ///         })
    ///     Content = {
    ///         New-ConsoleBinding -Content { "Count: $([int] $State.Count)" }
    ///     }
    /// }
    /// Show-ConsoleApp @appOptions</code>
    /// </example>
    /// <example>
    /// <para>Filter servers below the prompt and keep the scrollback in view</para>
    /// <code>
    /// $appOptions = @{
    ///     Inline = $true
    ///     PassThru = $true
    ///     Content = {
    ///         New-ConsoleTextInput -Key 'Query' -Placeholder 'Server name'
    ///         New-ConsoleBinding -Content { 'web01', 'web02', 'sql01' -like "*$($State.Query)*" }
    ///     }
    /// }
    /// Show-ConsoleApp @appOptions</code>
    /// </example>
    /// <example>
    /// <para>Print initialized values without reading keyboard input</para>
    /// <code>
    /// $appOptions = @{
    ///     PassThru = $true
    ///     Mode = 'Snapshot'
    ///     Content = {
    ///         $textInputOptions = @{
    ///             Key = 'Query'
    ///             Value = 'web'
    ///         }
    ///         New-ConsoleTextInput @textInputOptions
    ///         New-ConsoleBinding -Content { "Query: $($State.Query)" }
    ///     }
    /// }
    /// Show-ConsoleApp @appOptions</code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see Show-ConsoleApp in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'chart-table' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'help-sections' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.Show, "ConsoleApp", HelpUri = "https://consolemonster.dev/powershell/commands/show-consoleapp/")]
    [OutputType(typeof(Hashtable))]
    public sealed class CmdletShowConsoleApp : NoPipelineInputCmdlet {
        /// <summary><para type="description">Host focus, cancel and palette gestures. Set a gesture to null to release it to the app registry.</para></summary>
        [Parameter] public AppHostKeys Keys { get; set; } = new AppHostKeys();
        /// <summary><para type="description">Allows the terminal to generate Ctrl+C and Ctrl+backslash signals instead of app input events.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter SignalKeys { get; set; }
        /// <summary><para type="description">App-wide keys, as an ordered dictionary of key to 'label', { action }. They work after the focused input and the current screen; the action receives $State. '1-12' opens numbered items and passes the number first: param($Number, $State).</para></summary>
        [Parameter] public object? KeyBinding { get; set; }
        /// <summary><para type="description">Child-terminal and last-output service attached for this app run.</para></summary>
        [Parameter] public TerminalHandoff? TerminalHandoff { get; set; }
        /// <summary><para type="description">Typed modal form service attached for this app run.</para></summary>
        [Parameter] public AppDialogs? Dialogs { get; set; }
        /// <summary><para type="description">App-thread action service for starting the shared worker from registry and dialog callbacks.</para></summary>
        [Parameter] public AppActions? Actions { get; set; }
        /// <summary><para type="description">A custom footer widget instead of the key hints built from the app's key bindings.</para></summary>
        [Parameter] public object? Footer { get; set; }
        /// <summary><para type="description">Optional heading above the application content.</para></summary>
        [Parameter] public object? Title { get; set; }
        /// <summary><para type="description">Text qualifying the application title.</para></summary>
        [Parameter] public object? Subtitle { get; set; }
        /// <summary><para type="description">Current detail beside the application heading.</para></summary>
        [Parameter] public object? Detail { get; set; }
        /// <summary><para type="description">Semantic status in the application heading.</para></summary>
        [Parameter, Binding.StatusKindTransformation] public Styling.StatusKind? Status { get; set; }
        /// <summary><para type="description">Minimum terminal width; smaller windows show a resize message without losing focus.</para></summary>
        [Parameter, ValidateRange(0, 10000)] [PSDefaultValue(Help = "0")]
        public int MinimumWidth { get; set; }
        /// <summary><para type="description">Minimum terminal height; zero permits any height.</para></summary>
        [Parameter, ValidateRange(0, 10000)] [PSDefaultValue(Help = "0")]
        public int MinimumHeight { get; set; }
        /// <summary><para type="description">Runs the app below the prompt instead of taking the whole window. The area is as tall as the content and disappears when the app ends; earlier output stays on screen. New output scrolls by above, or goes to the app's log or action output when it has one. On macOS and Linux an inline app has no mouse.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter Inline { get; set; }
        /// <summary><para type="description">The most of the window an inline app may take, in percent of its height. Taller content is cut there with the focused input in view. Lists, grids and a read-only New-ConsoleTextEditor scroll with the keyboard; plain text in New-ConsoleScrollView needs the mouse, which inline apps have on Windows only.</para></summary>
        [Parameter, ValidateRange(1, 100)] [PSDefaultValue(Help = "100")]
        public int HeightPercent { get; set; } = 100;
        /// <summary><para type="description">Leaves the app's last view, without its footer, in the scrollback when the app ends.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter KeepView { get; set; }
        private readonly object _stopGate = new object();
        private CancellationTokenSource? _stop;
        private bool _stopping;

        /// <summary><para type="description">Layout script emitting stable inputs and widgets. Invoked once on the caller's thread.</para></summary>
        [Parameter(Mandatory = true, Position = 0)]
        public ScriptBlock Content { get; set; } = null!;

        /// <summary><para type="description">Returns final named values as one ordinary hashtable. Callback output is discarded.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter PassThru { get; set; }

        /// <summary><para type="description">Disables optional terminal mouse reporting while retaining keyboard operation.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoMouse { get; set; }

        /// <summary><para type="description">Shared command definitions for shortcuts and the in-app palette.</para></summary>
        [Parameter]
        public AppCommand[] Command { get; set; } = Array.Empty<AppCommand>();

        /// <summary><para type="description">App-state key containing the selected row or row collection supplied to commands.</para></summary>
        [Parameter]
        public string? SelectionKey { get; set; }

        /// <summary><para type="description">Interaction mode override, as in Read-ConsoleText. Rich runs interactively when input is available; other modes print initialized values once.</para></summary>
        [Parameter]
        public InteractionMode? Mode { get; set; }

        /// <summary><para type="description">Input source, including ScriptedInput for examples and tests. Uses the existing core input lease.</para></summary>
        [Parameter]
        public IInputSource? InputSource { get; set; }

        /// <summary><para type="description">Memory capture instead of terminal output; also supplies default screen dimensions.</para></summary>
        [Parameter]
        public ScreenCapture? Capture { get; set; }

        /// <summary><para type="description">Terminal capabilities and dimensions; defaults to the existing interactive profile resolution.</para></summary>
        [Parameter]
        public TerminalProfile? Profile { get; set; }

        /// <summary><para type="description">Core theme used to render controls and dependent widgets.</para></summary>
        [Parameter]
        public ITheme? Theme { get; set; }

        /// <summary><para type="description">Default width below which columns stack; explicit column thresholds take precedence.</para></summary>
        [Parameter, ValidateRange(0, int.MaxValue)] [PSDefaultValue(Help = "60")]
        public int ReflowBelow { get; set; } = 60;

        /// <summary><para type="description">Disables animation and limits live redraws to once a second without changing the layout. Accessible mode always enables reduced motion.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter ReducedMotion { get; set; }

        /// <inheritdoc />
        protected override void EndProcessing() {
            CancellationTokenSource stop;
            lock (_stopGate) {
                stop = _stop = new CancellationTokenSource();
                if (_stopping) { stop.Cancel(); }
            }
            try {
                stop.Token.ThrowIfCancellationRequested();
                IWidget layout;
                using (PSAppContent.Enter()) { layout = new Rows(PSWidgets.Collect(Content).ToArray()); }
                if (Title != null || Subtitle != null || Detail != null || Status.HasValue) {
                    var header = new HeaderBar(PSText.Markup(Title) ?? string.Empty) { Subtitle = PSText.Markup(Subtitle), Detail = PSText.Markup(Detail), Status = Status };
                    layout = new Rows(header, PSWidgets.WithSize(layout, 0, 0, true));
                }
                IWidget? footer = PSWidgets.AsWidget(Footer);
                if (Footer != null && footer == null) { throw new PSArgumentException("Footer must be text or a widget."); }
                InteractiveOptions interactive = PSInteractive.Options(this, Mode);
                if (InputSource != null) {
                    interactive.Input = InputSource;
                    // The canonical helper may choose Line for a non-console PowerShell host.
                    // An explicitly injected input is the interactive device for this run.
                    if (!Mode.HasValue) { interactive.Mode = InteractionMode.Rich; }
                }
                if (Capture != null) { interactive.Capture = Capture; }
                if (Profile != null) { interactive.Profile = Profile; }
                if (Theme != null) { interactive.Theme = Theme; }
                AppState state = new AppState();
                using (PSAppCallbacks callbacks = new PSAppCallbacks(this, state)) {
                    callbacks.Attach(layout);
                    ConsoleAppOptions options = new ConsoleAppOptions {
                        ReducedMotion = MyInvocation.BoundParameters.ContainsKey(nameof(ReducedMotion)) ? (bool?)ReducedMotion.IsPresent : null,
                        Interactive = interactive,
                        Mouse = !NoMouse.IsPresent,
                        ReflowBelow = ReflowBelow,
                        ProcessEvents = callbacks.Drain,
                        SelectionKey = SelectionKey,
                        Keys = Keys, SignalKeys = SignalKeys.IsPresent,
                        TerminalHandoff = TerminalHandoff, Dialogs = Dialogs, Actions = Actions, Footer = footer,
                        Inline = Inline.IsPresent, HeightPercent = HeightPercent, KeepView = KeepView.IsPresent,
                        MinimumWidth = MinimumWidth, MinimumHeight = MinimumHeight
                    };
                    foreach (AppCommand command in Command) { options.Command.Add(command); }
                    foreach (KeyBinding binding in PSKeyBindings.Read(KeyBinding)) { options.KeyBindings.Add(binding); }
                    callbacks.AttachKeys(options.KeyBindings);
                    ConsoleApp.Run(layout, state, options, stop.Token);
                    if (PassThru.IsPresent) { WriteObject(PSAppScript.Snapshot(state), false); }
                }
            } catch (Exception ex) when (ex is PromptUnavailableException || ex is PromptCanceledException || ex is InputClosedException) {
                PSInteractive.Fail(this, ex, MyInvocation.MyCommand.Name);
                throw;
            } finally {
                lock (_stopGate) {
                    _stop = null;
                    stop.Dispose();
                }
            }
        }

        /// <inheritdoc />
        protected override void StopProcessing() {
            lock (_stopGate) {
                _stopping = true;
                _stop?.Cancel();
            }
            base.StopProcessing();
        }
    }
}
