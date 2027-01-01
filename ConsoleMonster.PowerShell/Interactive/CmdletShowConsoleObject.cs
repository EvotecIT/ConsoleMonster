using System;
using System.Collections.Generic;
using System.Management.Automation;
using System.Threading;
using ConsoleMonster.Data;
using ConsoleMonster.Interactive;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>Explores an object's members with the keyboard.</summary>
    /// <remarks>
    /// <para>Nested values are read lazily. The explorer limits recursion, collection sizes and the number of members read. Objects from ConvertFrom-Json use the same PowerShell member adapter as other objects.</para>
    /// <para>Object explorer
    /// ---------------</para>
    /// <para>Use the arrows to move, expand or collapse. Enter drills into the focused member and Backspace returns to its parent. Press / to search the displayed names and values. Press F10 or Ctrl+Enter to accept the focused node, or Escape to cancel.</para>
    /// <para>With PassThru, accepting a selectable node returns its value to PowerShell. Set SelectionOutput to Path to receive the PowerShell expression instead. RootPath supplies the start of that expression.</para>
    /// <para>Static inspector
    /// ----------------</para>
    /// <para>Redirected, CI, line and non-interactive sessions print an inspector view and return no selection.</para>
    /// </remarks>
    /// <example><para>Browse a nested configuration</para><code>$config = [pscustomobject]@{ Name = 'example'; Settings = @{ Port = 443 } }; $config | Show-ConsoleObject</code></example>
    /// <example><para>Return a selected member value</para><code>$config = [pscustomobject]@{ Name = 'example'; Settings = @{ Port = 443 } }; $config | Show-ConsoleObject -PassThru</code></example>
    /// <example><para>Return its PowerShell path</para><code>
    /// $config = [pscustomobject]@{ Name = 'example'; Settings = @{ Port = 443 } }
    /// $config | Show-ConsoleObject -PassThru -RootPath '$config' -SelectionOutput 'Path'</code></example>
    [Cmdlet(VerbsCommon.Show, "ConsoleObject", HelpUri = "https://consolemonster.dev/powershell/commands/show-consoleobject/")]
    [OutputType(typeof(object), typeof(string))]
    public sealed class CmdletShowConsoleObject : PSCmdlet, IDynamicParameters {
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly List<PSObject?> _items = new List<PSObject?>();
        private RuntimeDefinedParameterDictionary? _piped;

        /// <summary><para type="description">The object to browse, supplied directly or through the pipeline.</para></summary>
        [Parameter(Mandatory = true, ValueFromPipeline = true, Position = 0)]
        [AllowNull]
        public PSObject? InputObject { get; set; }

        /// <summary><para type="description">Returns the selected value after F10 or Ctrl+Enter. Add the positional word Path to return its expression instead.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter PassThru { get; set; }

        /// <summary><para type="description">Value (default) or Path. The positional form supports -PassThru Path.</para></summary>
        [Parameter(Position = 1)]
        [ValidateSet("Value", "Path")]
        [PSDefaultValue(Help = "Value")]
        public string SelectionOutput { get; set; } = "Value";

        /// <summary><para type="description">The variable expression at the start of returned paths; default $x. It is displayed, never evaluated.</para></summary>
        [Parameter]
        [ValidateNotNullOrEmpty]
        [PSDefaultValue(Help = "$x")]
        public string RootPath { get; set; } = "$x";

        /// <summary><para type="description">The heading above the object browser and its current property path.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "Object explorer")]
        public string Title { get; set; } = "Object explorer";

        /// <summary><para type="description">Maximum member depth below the root; default 8.</para></summary>
        [Parameter]
        [ValidateRange(0, 64)]
        [PSDefaultValue(Help = "8")]
        public int Depth { get; set; } = 8;

        /// <summary><para type="description">Maximum items read from each collection (default 100).</para></summary>
        [Parameter]
        [ValidateRange(1, 10000)]
        [PSDefaultValue(Help = "100")]
        public int MaxItems { get; set; } = 100;

        /// <summary><para type="description">Maximum visible members in an expansion; default 5000.</para></summary>
        [Parameter]
        [ValidateRange(1, 100000)]
        [PSDefaultValue(Help = "5000")]
        public int MaxNodes { get; set; } = 5000;

        /// <summary><para type="description">Member names to include, supporting wildcards.</para></summary>
        [Parameter]
        public string[]? Include { get; set; }

        /// <summary><para type="description">Member names to skip without invoking their getters, supporting wildcards.</para></summary>
        [Parameter]
        public string[]? Exclude { get; set; }

        /// <inheritdoc />
        public object? GetDynamicParameters() => _piped = PositionalData.PipedParameter(InputObject);

        /// <inheritdoc />
        protected override void BeginProcessing() {
            // With a piped object the first word says what to return: $x | Show-ConsoleObject -PassThru Path.
            if (_piped == null || !MyInvocation.ExpectingInput) { return; }
            if (PSText.Unwrap(InputObject) is string word && !MyInvocation.BoundParameters.ContainsKey(nameof(SelectionOutput))
                && (string.Equals(word, "Path", StringComparison.OrdinalIgnoreCase) || string.Equals(word, "Value", StringComparison.OrdinalIgnoreCase))) {
                SelectionOutput = word;
                return;
            }
            ThrowTerminatingError(new ErrorRecord(new PSArgumentException("Show-ConsoleObject got an object both as an argument and from the pipeline. Give it once; the word after a piped object is Value or Path."),
                "ConsoleMonsterPositionalData", ErrorCategory.InvalidArgument, InputObject));
        }

        /// <inheritdoc />
        protected override void ProcessRecord() {
            _items.Add(_piped != null && MyInvocation.ExpectingInput ? PositionalData.Piped(_piped) : InputObject);
        }

        /// <inheritdoc />
        protected override void EndProcessing() {
            try { ShowCollected(); } finally { _stop.Dispose(); }
        }

        private void ShowCollected() {
            if (_items.Count == 0) { return; }
            object? rootValue = _items.Count == 1 ? _items[0] : _items.ToArray();
            PSOutputExport.Validate(this);
            InspectorOptions options = PSFormatting.InspectorOptions(Depth, MaxItems, Include, Exclude, MaxNodes, rootValue);
            InteractiveOptions interactive = PSInteractive.Options(this, null);
            string rootLabel = RootPath;
            if (!MyInvocation.BoundParameters.ContainsKey(nameof(RootPath))) {
                rootLabel = "input";
                if (_items.Count == 1 && rootValue != null) {
                    var budget = new Values.ShapeBudget(options.TimeBudget, options.MaxNodes);
                    rootLabel = (Include == null || Include.Length == 0) && (Exclude == null || Exclude.Length == 0)
                        ? Binding.PSShaping.IdentityTitle(PSObject.AsPSObject(rootValue), Binding.PSShaping.Options(), budget)
                        : Binding.PSShaping.DepthLabel(rootValue, Include, Exclude, budget) ?? "input";
                }
            }
            ObjectExplorer explorer = new ObjectExplorer(rootValue, options, RootPath, rootLabel) { Title = Title };
            try {
                ExplorerNode? selected = explorer.Show(interactive, _stop.Token);
                if (PassThru.IsPresent && selected != null && selected.Error == null) {
                    WriteObject(string.Equals(SelectionOutput, "Path", StringComparison.OrdinalIgnoreCase) ? selected.Path : selected.Value, false);
                }
            } catch (Exception ex) when (ex is PromptUnavailableException || ex is PromptCanceledException || ex is Input.InputClosedException) {
                PSInteractive.Fail(this, ex, Title);
            }
        }

        /// <inheritdoc />
        protected override void StopProcessing() => _stop.Cancel();

    }
}
