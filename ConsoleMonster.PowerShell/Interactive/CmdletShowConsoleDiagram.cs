using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Threading;
using ConsoleMonster.Graphics;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using DiagramWidget = ConsoleMonster.Widgets.Diagram;

namespace ConsoleMonster.PowerShell {
    /// <summary>Shows a diagram from connection rows, a Diagram widget or a ChartForgeX file, with use case playback.</summary>
    /// <remarks>
    /// <para>Pipe connection rows with From, To, Label, Status and Group, or select other columns with property names or script blocks using $_. New-ConsoleDiagram builds the same widget from nodes, links, groups and use cases. Path reads one Markdown file with ChartForgeX visual fences or one plain architecture file. Errors in the selected diagram stop the command with the file line and diagnostic code. Other visual-fence errors and markup warnings use the warning stream.</para>
    /// <para>Interactive diagram
    /// -------------------</para>
    /// <para>The diagram shows boxes, routed connections, dashed groups and a legend. Nodes keep their subtitle and live value on separate lines. Use Up and Down to move between nodes or scroll a diagram taller than the viewport. Press D to inspect the focused node. The diagram starts on the first use case unless Scenario selects another. Left and Right step through its payloads and steps, Space plays it, and Tab switches use cases. The app footer shows the exit key.</para>
    /// <para>Static diagram
    /// --------------</para>
    /// <para>Redirected, CI, line and non-interactive sessions, or StaticSnapshot, print one view at the selected step. A narrow view becomes a grouped wrapping tree, retaining the connection labels. The Needs attention list shows non-Pass nodes and links. Use NoSummary to hide it.</para>
    /// </remarks>
    /// <example><para>Explore a diagram and its use cases with the keyboard.</para><code>Show-ConsoleDiagram -Path ./ad-replication.md</code></example>
    /// <example><para>Print one step of a use case without reading keys.</para><code>
    /// Show-ConsoleDiagram -StaticSnapshot -Path './ad-replication.md' -Scenario 'replicate' -Step 6</code></example>
    /// <example><para>Capture the diagram as plain text for a log or a ticket.</para><code>
    /// Show-ConsoleDiagram -AsString -Path './tierbridge.md' -Scenario 'blocked' -Step 7 -Width 120</code></example>
    /// <example><para>Show connection rows using their standard columns.</para><code>
    /// $rows = @(
    ///     [pscustomobject]@{ From = 'DC01'; To = 'DC02'; Status = 'Pass' }
    ///     [pscustomobject]@{ From = 'DC02'; To = 'DC03'; Status = 'Warn' }
    /// )
    /// $rows | Show-ConsoleDiagram -StaticSnapshot -Title 'Replication'</code></example>
    /// <example><para>Select columns and calculate connection labels.</para><code>
    /// $rows = @(
    ///     [pscustomobject]@{ Source = 'DC01'; Destination = 'DC02'; Lag = 2; Health = 'Pass'; Site = 'HQ' }
    ///     [pscustomobject]@{ Source = 'DC02'; Destination = 'DC03'; Lag = 95; Health = 'Warn'; Site = 'Branch' }
    /// )
    /// $diagramOptions = @{
    ///     AsString = $true
    ///     From = 'Source'
    ///     To = 'Destination'
    ///     Label = { $_.Lag.ToString() + ' min' }
    ///     Status = 'Health'
    ///     Group = 'Site'
    /// }
    /// $rows | Show-ConsoleDiagram @diagramOptions</code></example>
    [Cmdlet(VerbsCommon.Show, "ConsoleDiagram", DefaultParameterSetName = "Rows", HelpUri = "https://consolemonster.dev/powershell/commands/show-consolediagram/")]
    [OutputType(typeof(DiagramWidget), typeof(string))]
    public sealed class CmdletShowConsoleDiagram : DiagramContentCmdlet {
        private CancellationTokenSource? _stop;
        private int _stopping;

        /// <summary><para type="description">The Markdown or architecture file to read. A file without visual fences is read as one ChartForgeX architecture diagram.</para></summary>
        [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Path")]
        [ValidateNotNullOrEmpty]
        public string Path { get; set; } = string.Empty;

        /// <summary><para type="description">The diagram id to show when the file has more than one architecture, topology or flow diagram.</para></summary>
        [Parameter]
        [ValidateNotNullOrEmpty]
        public string? Diagram { get; set; }

        /// <summary><para type="description">The use case id to select. Defaults to the diagram's first use case.</para></summary>
        [Parameter]
        [ValidateNotNullOrEmpty]
        public string? Scenario { get; set; }

        /// <summary><para type="description">The one-based step to highlight in the selected use case. Interactive views start there; static views show that step.</para></summary>
        [Parameter]
        [ValidateRange(1, int.MaxValue)]
        [PSDefaultValue(Help = "0")]
        public int Step { get; set; }

        /// <summary><para type="description">Rich runs the keyboard view. Line, Accessible, None and Snapshot print the static view.</para></summary>
        [Parameter]
        public InteractionMode? Mode { get; set; }

        /// <summary><para type="description">Width used by the static view; zero detects the host width.</para></summary>
        [Parameter]
        [ValidateRange(0, 32767)]
        [PSDefaultValue(Help = "0")]
        public int Width { get; set; }

        /// <summary><para type="description">Prints a static view without reading keys.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter StaticSnapshot { get; set; }
        /// <summary><para type="description">Returns the static view as one plain-text string.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter AsString { get; set; }
        /// <summary><para type="description">Returns the diagram widget without drawing it, for static display or live updates in Show-ConsoleApp layouts. The consumer must handle keys to enable diagram navigation and playback. Cannot be combined with -AsString or -StaticSnapshot.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter AsWidget { get; set; }

        /// <inheritdoc />
        protected override void BeginProcessing() {
            if (ParameterSetName == "Path" && MyInvocation.ExpectingInput) {
                throw Failure("-Path reads one diagram file and cannot be combined with pipeline input. Pipe connection rows without -Path.",
                    "DiagramPathPipelineInput", ErrorCategory.InvalidArgument, Path);
            }
        }

        /// <inheritdoc />
        protected override void EndProcessing() {
            var stop = new CancellationTokenSource();
            Volatile.Write(ref _stop, stop);
            try {
                if (Volatile.Read(ref _stopping) != 0) stop.Cancel();
                Show(stop.Token);
            } catch (OperationCanceledException) when (stop.IsCancellationRequested) {
                // Stop before or during preparation ends without emitting a partial snapshot or widget.
            } finally { stop.Dispose(); }
        }
        private void Show(CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();
            if (AsWidget.IsPresent && (AsString.IsPresent || StaticSnapshot.IsPresent)) {
                throw Failure("-AsWidget cannot be combined with -AsString or -StaticSnapshot.", "DiagramOutputModeInvalid", ErrorCategory.InvalidArgument, nameof(AsWidget));
            }
            PSOutputExport.Validate(this);
            DiagramRendererProvider.Register();
            DiagramWidget diagram;
            if (ParameterSetName == "Path") {
                string path = ResolvePath();
                diagram = Load(path);
                Configure(diagram);
            } else {
                diagram = BuildDiagram();
            }
            Select(diagram);
            cancellationToken.ThrowIfCancellationRequested();

            if (AsWidget.IsPresent) { WriteObject(diagram); return; }
            InteractiveOptions interactive = PSInteractive.Options(this, Mode);
            if (StaticSnapshot.IsPresent || AsString.IsPresent || interactive.ResolveMode() != InteractionMode.Rich) {
                PSFormatting.Emit(this, diagram, Width, null, AsString.IsPresent);
                return;
            }

            try {
                diagram.Run(new ConsoleAppOptions { Interactive = interactive }, cancellationToken);
            } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
                // Ctrl+C ends the view like Esc.
            } catch (Exception ex) when (ex is PromptUnavailableException || ex is PromptCanceledException || ex is InputClosedException) {
                PSInteractive.Fail(this, ex, MyInvocation.MyCommand.Name);
            }
        }

        private string ResolvePath() {
            string path;
            ProviderInfo provider;
            try {
                path = SessionState.Path.GetUnresolvedProviderPathFromPSPath(Path, out provider, out PSDriveInfo _);
            } catch (Exception ex) when (ex is System.Management.Automation.DriveNotFoundException || ex is ProviderNotFoundException || ex is ArgumentException) {
                throw Failure(ex.Message, "DiagramPathInvalid", ErrorCategory.InvalidArgument, Path);
            }
            if (!string.Equals(provider.Name, "FileSystem", StringComparison.OrdinalIgnoreCase)) {
                throw Failure("Path must name a FileSystem path.", "DiagramPathNotFileSystem", ErrorCategory.InvalidArgument, Path);
            }
            if (Directory.Exists(path)) {
                throw Failure("Path names a folder; pass the diagram file: " + path, "DiagramPathIsFolder", ErrorCategory.InvalidArgument, Path);
            }
            if (!File.Exists(path)) {
                throw Failure("The diagram file was not found: " + path, "DiagramFileNotFound", ErrorCategory.ObjectNotFound, Path);
            }
            return path;
        }

        private DiagramWidget Load(string path) {
            try {
                return DiagramFileReader.Load(path, Diagram, WriteWarning);
            } catch (DiagramFileReader.ImportException ex) {
                ErrorCategory category = ex.ErrorId == "DiagramMarkupInvalid" ? ErrorCategory.InvalidData
                    : ex.ErrorId == "DiagramNotFound" ? ErrorCategory.ObjectNotFound : ErrorCategory.InvalidArgument;
                throw Failure(ex.Message, ex.ErrorId, category, ex.Target);
            } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
                throw Failure("The diagram file cannot be read: " + ex.Message, "DiagramFileUnreadable", ErrorCategory.ReadError, Path);
            }
        }

        private void Select(DiagramWidget diagram) {
            if (Scenario != null) {
                if (!diagram.UseCases.Any(item => item.Id == Scenario)) {
                    string known = string.Join(", ", diagram.UseCases.Select(item => item.Id));
                    throw Failure("No use case has id '" + Scenario + "'. Use cases: " + (known.Length == 0 ? "none" : known) + ".", "DiagramScenarioNotFound", ErrorCategory.ObjectNotFound, Scenario);
                }
                try { diagram.SelectScenario(Scenario); }
                catch (ArgumentException ex) {
                    throw Failure("Use case '" + Scenario + "' cannot be shown: " + Reason(ex), "DiagramScenarioInvalid", ErrorCategory.InvalidData, Scenario);
                }
            } else if (diagram.UseCases.Count > 0 && diagram.ScenarioId == null) {
                WriteWarning("None of the diagram's use cases can be shown; they name nodes or connections the diagram does not have.");
            } else if (diagram.UseCases.Count > 0 && diagram.ScenarioId != diagram.UseCases[0].Id) {
                WriteWarning("Use case '" + diagram.UseCases[0].Id + "' names nodes or connections the diagram does not have; showing '" + diagram.ScenarioId + "'.");
            }
            if (!MyInvocation.BoundParameters.ContainsKey(nameof(Step))) return;
            string? selected = diagram.ScenarioId;
            if (selected == null) throw Failure("The diagram has no use case that can be stepped through.", "DiagramStepUnavailable", ErrorCategory.InvalidArgument, Step);
            int count = diagram.UseCases.First(item => item.Id == selected).Steps.Count;
            if (count == 0) throw Failure("Use case '" + selected + "' has no steps.", "DiagramStepUnavailable", ErrorCategory.InvalidArgument, Step);
            if (Step > count) throw Failure("Step accepts a number from 1 to " + count.ToString(CultureInfo.InvariantCulture) + " for use case '" + selected + "'.", "DiagramStepOutOfRange", ErrorCategory.InvalidArgument, Step);
            diagram.Step(Step - 1);
        }

        // ArgumentException appends the parameter name ("Parameter name: x" on .NET Framework, " (Parameter 'x')" on .NET); people only need the reason.
        private static string Reason(ArgumentException ex) {
            string message = ex.Message;
            int newline = message.IndexOf('\n');
            if (newline >= 0) { message = message.Substring(0, newline).TrimEnd('\r'); }
            return ex.ParamName == null ? message : message.Replace(" (Parameter '" + ex.ParamName + "')", string.Empty);
        }

        // ThrowTerminatingError always throws; returning an exception lets callers write `throw Failure(...)` so the compiler sees the exit.
        private PipelineStoppedException Failure(string message, string errorId, ErrorCategory category, object target) {
            ThrowTerminatingError(new ErrorRecord(new InvalidOperationException(message), errorId, category, target));
            return new PipelineStoppedException();
        }

        /// <inheritdoc />
        protected override void StopProcessing() {
            Volatile.Write(ref _stopping, 1);
            try { Volatile.Read(ref _stop)?.Cancel(); } catch (ObjectDisposedException) { }
        }
    }
}
