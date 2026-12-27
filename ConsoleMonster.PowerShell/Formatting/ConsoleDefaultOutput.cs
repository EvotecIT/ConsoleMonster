using System;
using System.Collections.Generic;
using System.Management.Automation;
using ConsoleMonster.PowerShell.Display;
using ConsoleMonster.Layout;
using ConsoleMonster.Values;
using ConsoleMonster.Views;
using ConsoleMonster.Widgets;
using PowerForge.Fluent;

namespace ConsoleMonster.PowerShell {
    /// <summary>Native output routing policy; the provenance fields are supplied only by a PowerShell host adapter.</summary>
    [Fluent]
    public sealed class ConsoleDefaultOutputOptions {
        /// <summary>Renders registered views even outside a direct console.</summary>
        public bool Force { get; set; }
        /// <summary>Retains native transcript routing.</summary>
        public bool Transcript { get; set; }
        /// <summary>Applies only the features enabled for the installed default-output adapter.</summary>
        public bool Shim { get; set; }
        /// <summary>The host added this sink to a top-level submission.</summary>
        public bool TopLevel { get; set; }
        /// <summary>The native help producer whose output provenance the host already verified.</summary>
        public PSCmdlet? HelpSink { get; set; }
    }

    /// <summary>Owns registered-view batching and the native Out-Default pipeline in a C# PowerShell host. Use it on the owning pipeline thread, call Complete for normal completion and Dispose for cancellation.</summary>
    public sealed class ConsoleDefaultOutput : IDisposable {
        private readonly PSCmdlet _host;
        private readonly ConsoleDefaultOutputOptions _options;
        private readonly List<PSObject> _batch = new List<PSObject>();
        private ConsoleViewRegistration? _batchView;
        private readonly List<PSObject> _comparison = new List<PSObject>();
        private string? _comparisonShape;
        private readonly List<PSObject> _registryValues = new List<PSObject>();
        private int _omittedRegistryValues;
        private int _omittedRows;
        private SteppablePipeline? _inner;
        private bool _active;
        private AnnotationBatch? _ciAnnotations;


        /// <summary>Starts output routing for one pipeline.</summary>
        /// <param name="host">The owning host cmdlet.</param>
        /// <param name="options">Routing and verified host provenance.</param>
        public ConsoleDefaultOutput(PSCmdlet host, ConsoleDefaultOutputOptions? options = null) {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _options = options ?? new ConsoleDefaultOutputOptions();
            Begin();
        }

        private bool _types = true;
        private readonly Dictionary<string, bool> _xmlViews = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private bool _errors;
        private bool _compactErrors;
        private bool _progress;
        private bool _help;

        /// <summary>Starts native routing. Called once by the constructor.</summary>
        private void Begin() {
            ConsoleModuleViews.Discover(_host);

            _active = _options.Force || (!_options.Transcript && ConsoleFormatting.Displayed(_host) && FormatCommandRouter.IsUntranscribed(_host)
                && (!_options.Shim || Display.DefaultDisplayHostGate.CanRender(_host, _options.TopLevel, _options.Transcript, Terminal.GetCurrentProfile())));
            if (_options.Shim) {
                ConsoleFormattingFeature features = ConsoleFormatting.Features;
                // Help proves its native producer and direct output pipe in Handle, including a script's
                // explicit Out-Default. Automatic-only provenance remains required for default object views.
                _help = (features & ConsoleFormattingFeature.Help) != 0 && !_options.Transcript
                    && ConsoleFormatting.Displayed(_host) && FormatCommandRouter.IsUntranscribed(_host)
                    && Display.DefaultDisplayHostGate.CanRender(_host, true, _options.Transcript, Terminal.GetCurrentProfile());
                _types = (features & ConsoleFormattingFeature.Output) != 0;
                _errors = _active && (features & ConsoleFormattingFeature.Errors) != 0 && !FormattingSessionState.Current.CompactErrors
                    && (_options.Force || !ErrorRedirected());
                _compactErrors = _active && (features & ConsoleFormattingFeature.Errors) != 0 && FormattingSessionState.Current.CompactErrors && _options.TopLevel
                    && !_options.Transcript && !ErrorRedirected() && FormatCommandRouter.IsUnrecordedHost(_host);
                _progress = (features & ConsoleFormattingFeature.Progress) != 0;
                if (_progress && _options.TopLevel) {
                    // A new pipeline: an area left by an interrupted one (Ctrl+C) goes.
                    SessionProgress.EndPipeline();
                }
            }
            StartNative();
        }

        private void StartNative() {
            ScriptBlock inner = ScriptBlock.Create(_options.Transcript ? "Microsoft.PowerShell.Core\\Out-Default -Transcript" : "Microsoft.PowerShell.Core\\Out-Default");
            _inner = inner.GetSteppablePipeline(CommandOrigin.Internal);
            _inner.Begin(_host);
        }

        /// <summary>Routes one pipeline item through the registered view or native output.</summary>
        /// <param name="inputObject">The item, preserving its PowerShell wrapper.</param>
        public void Write(PSObject? inputObject) { Handle(inputObject, true); }

        // A collection that arrives as one object (Write-Output -NoEnumerate, an array of arrays) is shown one level
        // unrolled, as PowerShell's Out-Default shows it, using PowerShell's own rule for what is enumerable (not strings,
        // dictionaries or XML nodes).
        private void Handle(PSObject? item, bool unroll) {
            if (item?.BaseObject is ErrorRecord error && _options.Shim && _options.TopLevel && !_options.Transcript
                && (ConsoleFormatting.Features & ConsoleFormattingFeature.Errors) != 0
                && ContinuousIntegration.Provider != ContinuousIntegrationProvider.None && !string.IsNullOrEmpty(error.InvocationInfo?.ScriptName)
                && FormatCommandRouter.IsUntranscribed(_host)) {
                _ciAnnotations ??= new AnnotationBatch(text => HostOutput.WriteHostLine(_host, text));
                _ciAnnotations.Error(error.ErrorDetails?.Message ?? error.Exception.Message, null, error.InvocationInfo!.ScriptName,
                    error.InvocationInfo.ScriptLineNumber, error.InvocationInfo.OffsetInLine);
            }
            if (_progress) {
                // Output goes where the progress area was; the next Write-Progress draws it again below.
                SessionProgress.Suspend();
            }
            if (item == null) {
                Flush();
                _inner?.Process(item);
                return;
            }
            if (_help && _options.HelpSink != null
                && HelpHostFormatting.FindSource(_options.HelpSink) is PSCmdlet source) {
                if (HelpHostFormatting.IsQuit(source)) { return; }
                if (HelpHostFormatting.CreateView(source, item) is IWidget help) {
                    // Finish native output before drawing or pausing: help must not overtake a buffered table.
                    _inner!.End();
                    _inner.Dispose();
                    _inner = null;
                    Flush();
                    if (!HelpPager.Write(_host, help, HelpHostFormatting.IsPaged(source))) { HelpHostFormatting.Quit(source); }
                    StartNative();
                    return;
                }
            }
            // Get-Error's detailed records (PSExtendedError) keep PowerShell's view.
            if ((_errors || _compactErrors) && item.BaseObject is ErrorRecord record && !IsExtended(item) && WriteErrorView(record)) {
                return;
            }
            // Compare-Object results: a built-in view of PSCustomObjects with SideIndicator, ahead of generic structured data.
            string? comparison = _active && _types && ConsoleFormatting.TakeOverBuiltIns ? CompareObjectView.Shape(item) : null;
            if (comparison != null) {
                if (_comparisonShape != comparison) { Flush(); }
                _comparisonShape = comparison;
                _comparison.Add(item);
                return;
            }
            FlushComparison();
            // Get-ItemProperty on a registry key: the values with their types, ahead of generic structured data.
            if (_active && _types && ConsoleFormatting.TakeOverBuiltIns && RegistryValues.IsItemProperty(item)) {
                if (_registryValues.Count == 0) { Flush(); }
                if (_registryValues.Count >= EverydayDataView.RowLimit) { _omittedRegistryValues++; } else { _registryValues.Add(item); }
                return;
            }
            FlushRegistryValues();
            ConsoleViewRegistration? view = _active && _types ? ConsoleFormatting.Find(item, ConsoleFormatting.TakeOverBuiltIns) ?? DictionaryView(item) : null;
            // Generic structured data must not replace an explicit native type table view.
            if (view?.IsBuiltIn == true && view.IsStructuredData && Binding.FormatViews.HasNativeView(item, _host, _xmlViews)) {
                view = null;
            }
            if (view != null) {
                if (_batchView != null && (!string.Equals(_batchView.Group, view.Group, StringComparison.OrdinalIgnoreCase)
                    || _batchView.IsStructuredData != view.IsStructuredData)) {
                    Flush();
                }
                _batchView ??= view;
                if (view.IsStructuredData && _batch.Count >= EverydayDataView.RowLimit) { _omittedRows++; }
                else { _batch.Add(item); }
                return;
            }
            System.Collections.IEnumerable? elements = unroll ? LanguagePrimitives.GetEnumerable(item.BaseObject) : null;
            if (elements != null) {
                foreach (object? element in elements) {
                    Handle(element == null ? null : PSObject.AsPSObject(element), false);
                }
                return;
            }
            Flush();
            Native(item);
        }

        // PowerShell draws these, so their text is made again when it is asked for.
        private void Native(PSObject item) {
            FormattingSessionState.Current.LastOutput.AddShown(item);
            _inner!.Process(item);
        }

        /// <summary>Flushes buffered views and completes native output.</summary>
        public void Complete() {
            HelpHostFormatting.EndSink(_options.HelpSink);
            if (_progress && _options.TopLevel) {
                SessionProgress.EndPipeline();
            }
            Flush();

            _inner?.End();
            _ciAnnotations?.Dispose();
        }

        // The error view of Enable-ConsoleFormatting -Feature Errors: the type, the message, the category and id, the
        // position in the script (and the stack with $ErrorView = 'DetailedView'). CategoryView keeps PowerShell's view.
        private bool WriteErrorView(ErrorRecord record) {
            // Upstream commands can start transcription or disable the feature after _host pipeline's BeginProcessing.
            if ((ConsoleFormatting.Features & ConsoleFormattingFeature.Errors) == 0 || _options.Transcript
                || (!_options.Force && (ErrorRedirected() || !FormatCommandRouter.IsUntranscribed(_host)))
                || (_compactErrors && (!FormattingSessionState.Current.CompactErrors || !FormatCommandRouter.IsUnrecordedHost(_host)))) { return false; }
            string view = Convert.ToString(_host.SessionState.PSVariable.GetValue("ErrorView"), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            if (string.Equals(view, "CategoryView", StringComparison.OrdinalIgnoreCase)) {
                return false;
            }
            Flush();
            ExceptionView widget = new ExceptionView(PSErrors.Describe(record, _compactErrors)) {
                Compact = _compactErrors,
                ShowStack = _compactErrors ? FormattingSessionState.Current.DetailedErrors : string.Equals(view, "DetailedView", StringComparison.OrdinalIgnoreCase),
                BasePath = _host.SessionState.Path.CurrentFileSystemLocation.ProviderPath,
                DetailsHint = _compactErrors && _host.InvokeCommand.GetCommand("Get-Error", CommandTypes.Cmdlet) != null
                    ? Localization.WidgetLabels.For(Terminal.GetCurrentProfile().Language).GetErrorDetails : null
            };
            // Through PowerShell's Out-Default as a rendering (drawn by ConsoleMonster's out-of-band view), so it stays in
            // order with the table rows PowerShell may still be holding.
            Native(PSObject.AsPSObject(new ConsoleRendering(widget, 0, null) { DisplayOnly = true }));
            return true;
        }

        private static bool IsExtended(PSObject item) {
            foreach (string name in item.TypeNames) {
                if (name.EndsWith("#PSExtendedError", StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }
            }
            return false;
        }

        // Errors written to a redirected stderr (2> file) keep PowerShell's route, so they land in the file.
        private static bool ErrorRedirected() {
            try {
                return Console.IsErrorRedirected;
            } catch (System.IO.IOException) {
                return true;
            }
        }

        /// <summary>Stops the native pipeline and releases its help paging marker.</summary>
        public void Dispose() {
            _ciAnnotations?.Dispose();
            HelpHostFormatting.EndSink(_options.HelpSink);
            _inner?.Dispose();
            _inner = null;
        }

        // Dictionaries (@{ }, [ordered]) are shown as ConsoleMonster records (one) or tables of their keys (several), like
        // every other taken-over type, instead of PowerShell's Name/Value table.
        private static readonly ConsoleViewRegistration Dictionaries = ConsoleViewRegistration.Define("System.Collections.IDictionary", ConsoleViewKind.Table, null, null, "Dictionary", null, true);

        private static ConsoleViewRegistration? DictionaryView(PSObject item) =>
            ConsoleFormatting.TakeOverBuiltIns && item.BaseObject is System.Collections.IDictionary ? Dictionaries : null;

        private void FlushRegistryValues() {
            if (_registryValues.Count == 0) { return; }
            using (SecretValues.Scope(SecretMasking.Enabled(_host))) {
                PSFormatting.Write(_host, RegistryValues.Build(_registryValues, _omittedRegistryValues), 0);
            }
            _registryValues.Clear();
            _omittedRegistryValues = 0;
        }

        private void FlushComparison() {
            if (_comparison.Count == 0) { return; }
            PSFormatting.Write(_host, CompareObjectView.Build(_comparison), 0);
            _comparison.Clear();
            _comparisonShape = null;
        }

        private void Flush() {
            FlushComparison();
            FlushRegistryValues();
            if (_batch.Count == 0 || _batchView == null) {
                return;
            }
            // Values that look like secrets are masked while the batch is built (display only; the objects are unchanged).
            using (SecretValues.Scope(SecretMasking.Enabled(_host))) {
                FlushBatch(_batchView);
            }
        }

        private void FlushBatch(ConsoleViewRegistration batchView) {
            if (batchView.IsStructuredData) {
                PSFormatting.Write(_host, EverydayDataView.Build(_batch, _omittedRows), 0);
                _batch.Clear();
                _omittedRows = 0;
                _batchView = null;
                return;
            }
            IWidget widget;
            // A recursive file listing is one tree; a single folder keeps its table.
            IWidget? files = batchView.IsBuiltIn && batchView.View == ConsoleViewKind.Table && string.Equals(batchView.Group, "FileSystem", StringComparison.Ordinal)
                ? FileTreeView.Build(_batch) : null;
            if (files != null) {
                widget = files;
            } else switch (batchView.View) {
                case ConsoleViewKind.Table:
                case ConsoleViewKind.Cards:
                    bool cards = batchView.View == ConsoleViewKind.Cards;
                    // The same columns, titles and cell values as Show-ConsoleTable: the registered view is found again
                    // by the column resolver, so its columns, its title ("Directory: ...") and its grouping apply.
                    List<IWidget> tables = PSFormatting.BuildTables(_batch, null, null, new TableBuildOptions { AutoPresenters = true, Cmdlet = _host, MaskSecrets = ReferenceEquals(batchView, Dictionaries) }, table => {
                        if (batchView.NativePresentation && !batchView.SingleRecord) { table.RecordViewRows = 0; }
                        if (cards) {
                            table.AlwaysCards = true;
                        }
                    });
                    widget = PSFormatting.Combine(tables);
                    break;
                default:
                    ConsoleViewOptions options = new ConsoleViewOptions { View = batchView.View };
                    options.Sources.Add(new Binding.DirectoryEntryMemberSource());
                    options.Sources.Add(new Binding.PSObjectMemberSource());
                    widget = ConsoleView.Auto(new List<object?>(_batch), options);
                    break;
            }
            if (batchView.Summary != null && ViewSummary.Build(batchView.Summary, _batch) is ViewFacts facts) {
                widget = new Rows(widget, facts);
            }
            PSFormatting.Write(_host, widget, 0);
            _batch.Clear();
            _batchView = null;
        }


    }
}
