using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management.Automation;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Frames;
using ConsoleMonster.Views;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell.Display;

/// <summary>A broker operation containing original objects; it never substitutes pipeline data.</summary>
public sealed class DefaultDisplayOperation {
    internal DefaultDisplayOperation(DefaultDisplayRegistration? registration, IReadOnlyList<PSObject> objects, string scope, bool streamEnd = false, long nativeCount = 0,
        Func<object, DefaultDisplayContext, IWidget>? singleBuilder = null, bool collected = false, long more = 0, bool hint = false, bool fallbackHint = false, bool openEnded = false) {
        Registration = registration; Objects = objects; Scope = scope; StreamEnd = streamEnd; NativeCount = nativeCount; SingleBuilder = singleBuilder; Collected = collected;
        More = more; Hint = hint; FallbackHint = fallbackHint; OpenEnded = openEnded;
    }
    /// <summary>Rows drawn before their batch ends; more records may follow them.</summary>
    internal bool OpenEnded { get; }
    /// <summary>A "+N more" line drawn only when the batch before it fell back to native output, whose rows lose the table's own line.</summary>
    internal bool FallbackHint { get; }
    /// <summary>Records after the row limit that the builder does not receive.</summary>
    internal long More { get; }
    /// <summary>Only the "+N more" line of a batch whose rows were already drawn.</summary>
    internal bool Hint { get; }
    internal DefaultDisplayRegistration? Registration { get; }
    internal string Scope { get; }
    internal bool StreamEnd { get; }
    internal long NativeCount { get; }
    internal Func<object, DefaultDisplayContext, IWidget>? SingleBuilder { get; }
    internal bool Collected { get; }
    /// <summary>Whether the broker may attempt a registered builder before native fallback.</summary>
    public bool IsRich => Registration != null;
    /// <summary>Unmodified input wrappers, in their original order, for native delegation.</summary>
    public IReadOnlyList<PSObject> Objects { get; }
}

/// <summary>One invocation's bounded, consecutive batch state.</summary>
public sealed partial class DefaultDisplaySession : IDisposable {
    private readonly DisplayRunspaceState _state;
    private readonly PSCmdlet _sink;
    private readonly bool _topLevel;
    private readonly bool _transcript;
    private readonly List<PSObject> _pending = new List<PSObject>();
    private readonly Stopwatch _clock = new Stopwatch();
    private DefaultDisplayRegistration? _current;
    private string _scope = string.Empty;
    private long _bytes;
    private bool _nativeBatch;
    private long _nativeCount;
    private bool _disposed;
    private CollectingStatusLine? _status;
    private DefaultDisplayStream? _stream;
    private bool _streamFailed;
    private DefaultDisplayRegistration? _failedView;
    private string _failedScope = string.Empty;
    private readonly DisplayPipelineLifetime? _lifetime;
    private Func<object, DefaultDisplayContext, IWidget>? _singleBuilder;
    private bool _streamStarted;
    private bool _separatorPending;
    private readonly bool _replayed;
    // Row-limited collection: a generic view holds at most the limit's records and counts the rest.
    private int _limit;
    private bool _bounded;
    private Func<object, object?>? _severity;
    private readonly List<double> _ranks = new List<double>();
    private readonly List<long> _sizes = new List<long>();
    private long _overflow;
    private bool _cappedOpen;
    private int _drawn;
    // The first rows of a row-limited batch went native, so the rest of the batch does too instead of being counted.
    private bool _boundedFailed;
    private bool _lastBatchRendered;
    private readonly IDefaultDisplayNativeSink? _observer;

    internal DefaultDisplaySession(DisplayRunspaceState state, PSCmdlet sink, bool topLevel, bool transcript, bool replayed = false) {
        _state = state; _sink = sink; _topLevel = topLevel; _transcript = transcript; _replayed = replayed;
        // Replayed submissions have no prompt between them: a view that follows another starts after a blank line.
        _separatorPending = replayed && state.ReplayEndedRich;
        _lifetime = DisplayPipelineLifetime.Observe(Dispose);
        _observer = state.ObserveOutput(sink, topLevel);
    }
    /// <summary>Whether this sink is the host's own output for a submitted command (typed at the prompt or replayed as such), where default views apply.</summary>
    public bool IsHostSubmission => _topLevel;
    /// <summary>Accepts one sink record. Explicit format records and unregistered types are native boundaries.</summary>
    public IReadOnlyList<DefaultDisplayOperation> Receive(PSObject? value) {
        if (_disposed) { throw new ObjectDisposedException(nameof(DefaultDisplaySession)); }
        List<DefaultDisplayOperation> output = new List<DefaultDisplayOperation>();
        if (value == null) { return output; }
        _observer?.Process(value);
        TerminalProfile profile = Terminal.GetCurrentProfile();
        string? skipped = DefaultDisplayHostGate.Reason(_sink, _topLevel, _transcript, profile);
        DefaultDisplayRegistration? view = skipped == null ? _state.Find(value) : null;
        if (skipped != null) { Explain(skipped, value); }
        if (_lifetime == null && (view?.Batch == DefaultDisplayBatch.Collect || view?.Batch == DefaultDisplayBatch.Stream)) { view = null; }
        string scope = string.Empty;
        if (view != null) {
            try { scope = view.ScopeSelector?.Invoke(value.BaseObject) ?? DisplayData.Scope(value.BaseObject, view.ScopeKey); }
            catch (Exception error) when (!(error is PipelineStoppedException)) {
                if (_state.Diagnostic(view.ViewId)) { _sink.WriteVerbose("ConsoleMonster view '" + view.ViewId + "' used native formatting: " + error.Message); }
                view = null;
            }
        }
        if (!ReferenceEquals(view, _current) || scope != _scope || view == null) {
            Flush(output);
            _current = view; _scope = scope; _nativeBatch = false; _bytes = 0; _clock.Restart();
            _streamFailed = false;
            _singleBuilder = view?.Batch == DefaultDisplayBatch.Stream ? view.SingleRecordBuilder : null;
            _streamStarted = false;
            _limit = view?.Batch == DefaultDisplayBatch.Collect ? Math.Min(DisplayRows.Limit(view.RowLimit, ViewLength() ?? FrameScale.For(profile).Length), view.Budget.Records) : 0;
            _boundedFailed = false;
            _bounded = view?.Generic != null && _limit > 0;
            _severity = view == null ? null : DisplayRows.Reader(view);
        }
        if (view != null && _boundedFailed) { output.Add(new DefaultDisplayOperation(null, new[] { value }, scope)); return output; }
        if (view == null || _nativeBatch) {
            if (_replayed) { _state.ReplayEndedRich = false; }
            if (_nativeBatch) { _nativeCount++; }
            output.Add(new DefaultDisplayOperation(null, new[] { value }, scope)); return output;
        }
        if (view.Batch == DefaultDisplayBatch.Stream && !_streamStarted) {
            Sample(value, view, output);
            return output;
        }
        if (view.Batch != DefaultDisplayBatch.Collect) {
            output.Add(new DefaultDisplayOperation(view, new[] { value }, scope));
            return output;
        }
        if (_bounded) {
            Hold(value, view, output);
            Status(view, profile);
            return output;
        }
        long estimate;
        try { estimate = DisplayData.Estimate(value.BaseObject, view.Budget.Bytes); }
        catch (Exception) { estimate = view.Budget.Bytes + 1; }
        if (_pending.Count >= view.Budget.Records || estimate > view.Budget.Bytes - _bytes) {
            _status?.Dispose(); _status = null;
            _nativeBatch = true;
            _nativeCount = _pending.Count + 1L;
            if (_pending.Count > 0) { output.Add(new DefaultDisplayOperation(null, _pending.ToArray(), _scope)); _pending.Clear(); }
            output.Add(new DefaultDisplayOperation(null, new[] { value }, scope));
            return output;
        }
        _pending.Add(value); _bytes += estimate;
        Status(view, profile);
        return output;
    }
    private void Status(DefaultDisplayRegistration view, TerminalProfile profile) {
        if (_clock.ElapsedMilliseconds < 1000) { return; }
        if (_status == null) { _status = new CollectingStatusLine(_sink); }
        long count = _pending.Count + _overflow + (_cappedOpen ? _drawn : 0);
        _status.Update((int)Math.Min(int.MaxValue, count), profile.Width, _state.Mode(view.Lease) == DefaultDisplayMode.Plain
            || profile.Mode == OutputMode.Plain || profile.ColorDepth == ColorDepth.None || Environment.GetEnvironmentVariable("NO_COLOR") != null || PlainStyle());
    }
    // Holds at most the row limit. Without a severity member the first records draw as soon as the limit is reached and
    // later ones are only counted; with one, the worst records so far are kept and draw at the end, worst first.
    private void Hold(PSObject value, DefaultDisplayRegistration view, List<DefaultDisplayOperation> output) {
        if (_severity == null) {
            if (_cappedOpen) { _overflow++; return; }
            long size = Size(value, view);
            // Held records stay within the byte budget: when the next one would not fit, the rows so far draw now.
            if (_pending.Count > 0 && size > view.Budget.Bytes - _bytes) {
                _status?.Dispose(); _status = null;
                output.Add(new DefaultDisplayOperation(view, _pending.ToArray(), _scope, openEnded: true));
                _drawn = _pending.Count; _pending.Clear(); _bytes = 0; _cappedOpen = true; _overflow++;
                return;
            }
            _pending.Add(value); _bytes += size;
            if (_pending.Count >= _limit) {
                _status?.Dispose(); _status = null;
                output.Add(new DefaultDisplayOperation(view, _pending.ToArray(), _scope, openEnded: true));
                _drawn = _pending.Count; _pending.Clear(); _bytes = 0; _cappedOpen = true;
            }
            return;
        }
        double rank = DisplayRows.Rank(DisplayRows.Read(_severity, value.BaseObject));
        long estimate = Size(value, view);
        if (_pending.Count == 0 || (_pending.Count < _limit && estimate <= view.Budget.Bytes - _bytes)) {
            _pending.Add(value); _ranks.Add(rank); _sizes.Add(estimate); _bytes += estimate;
            return;
        }
        // Counted, and kept in place of the least severe held record only when it is worse and still fits the budget.
        _overflow++;
        if (_ranks.Count == 0) { return; }
        int weakest = 0;
        for (int index = 1; index < _ranks.Count; index++) { if (_ranks[index] >= _ranks[weakest]) { weakest = index; } }
        if (rank < _ranks[weakest] && estimate <= view.Budget.Bytes - _bytes + _sizes[weakest]) {
            _bytes += estimate - _sizes[weakest];
            _pending.RemoveAt(weakest); _ranks.RemoveAt(weakest); _sizes.RemoveAt(weakest);
            _pending.Add(value); _ranks.Add(rank); _sizes.Add(estimate);
        }
    }
    private static long Size(PSObject value, DefaultDisplayRegistration view) {
        try { return DisplayData.Estimate(value.BaseObject, view.Budget.Bytes); }
        catch (Exception) { return view.Budget.Bytes + 1; }
    }
    // Explains once per reason, while verbose output is on, why a registered view stayed native.
    private void Explain(string reason, PSObject value) {
        string key = "native:" + reason;
        if (_state.HasDiagnostic(key) || !VerboseEnabled()) { return; }
        DefaultDisplayRegistration? view;
        try { view = _state.Find(value); } catch (Exception error) when (!(error is PipelineStoppedException)) { return; }
        if (view != null && _state.Diagnostic(key)) {
            _sink.WriteVerbose("ConsoleMonster view '" + view.ViewId + "' used native formatting because " + reason + ".");
        }
    }
    private bool VerboseEnabled() {
        try {
            object? preference = _sink.SessionState.PSVariable.GetValue("VerbosePreference");
            if (preference is PSObject wrapped) { preference = wrapped.BaseObject; }
            return preference is ActionPreference action ? action != ActionPreference.SilentlyContinue && action != ActionPreference.Ignore
                : preference is string text && !text.Equals("SilentlyContinue", StringComparison.OrdinalIgnoreCase) && !text.Equals("Ignore", StringComparison.OrdinalIgnoreCase);
        } catch (Exception) { return false; }
    }
    /// <summary>Whether pipeline lifecycle is observable. Independent warning, verbose and information timing remains native.</summary>
    public bool CollectionOrderingVerified => _lifetime != null;
    /// <summary>Closes a pending batch at end of output.</summary>
    public IReadOnlyList<DefaultDisplayOperation> Complete() {
        List<DefaultDisplayOperation> output = new List<DefaultDisplayOperation>(); Flush(output); return output;
    }
    private void Flush(List<DefaultDisplayOperation> output) {
        _status?.Dispose(); _status = null;
        if (_pending.Count > 0) {
            bool stream = _current?.Batch == DefaultDisplayBatch.Stream && !_nativeBatch;
            bool collected = stream && _clock.ElapsedMilliseconds < 250;
            long more = _cappedOpen ? 0 : _overflow;
            output.Add(new DefaultDisplayOperation(_nativeBatch ? null : _current, _pending.ToArray(), _scope,
                singleBuilder: collected && _pending.Count == 1 ? _singleBuilder : null, collected: collected, more: more));
            // The table counts the omitted records itself; if it falls back to native rows, this line still says so.
            if (more > 0 && !_nativeBatch) { output.Add(new DefaultDisplayOperation(_current, Array.Empty<PSObject>(), _scope, more: more, hint: true, fallbackHint: true)); }
            if (stream && !collected) { _streamStarted = true; }
            _pending.Clear();
        }
        // Records counted after the first rows drew, or before they failed and the batch went native, are reported once.
        if ((_cappedOpen || _boundedFailed) && _overflow > 0) { output.Add(new DefaultDisplayOperation(_current, Array.Empty<PSObject>(), _scope, more: _overflow, hint: true)); }
        _overflow = 0; _cappedOpen = false; _ranks.Clear(); _sizes.Clear();
        if (_nativeCount > 0) { output.Add(new DefaultDisplayOperation(_current, Array.Empty<PSObject>(), _scope, nativeCount: _nativeCount)); _nativeCount = 0; }
        if (_current?.Batch == DefaultDisplayBatch.Stream && _streamStarted && !_nativeBatch) { output.Add(new DefaultDisplayOperation(_current, Array.Empty<PSObject>(), _scope, true)); }
        _bytes = 0;
    }
    /// <summary>Builds and renders, returning false for native fallback. Diagnostics are verbose once per view/runspace.</summary>
    public bool Render(DefaultDisplayOperation operation) {
        if (operation.FallbackHint && _lastBatchRendered) { return true; }
        bool rendered = RenderOperation(operation);
        if (!operation.Hint) { _lastBatchRendered = rendered; }
        // A row-limited batch whose first rows could not draw sends its later rows native too, instead of counting them;
        // the records it had already counted are still reported when the batch ends.
        if (!rendered && _cappedOpen && !operation.Hint && operation.Objects.Count > 0 && ReferenceEquals(operation.Registration, _current)) {
            _cappedOpen = false; _boundedFailed = true;
        }
        return rendered;
    }
    private bool RenderOperation(DefaultDisplayOperation operation) {
        DefaultDisplayRegistration? view = operation.Registration;
        if (view == null) { return false; }
        TerminalProfile profile = Terminal.GetCurrentProfile();
        if (!DefaultDisplayHostGate.CanRender(_sink, _topLevel, _transcript, profile) || _state.Mode(view.Lease) == DefaultDisplayMode.Off) {
            _stream?.Dispose(); _stream = null;
            return false;
        }
        string encoded;
        try {
            DefaultDisplayMode mode = _state.Mode(view.Lease);
            bool plainStyle = PlainStyle();
            if (mode == DefaultDisplayMode.Plain || Environment.GetEnvironmentVariable("NO_COLOR") != null || plainStyle) {
                profile = profile.WithColorDepth(ColorDepth.None).WithMode(OutputMode.Plain);
            }
            if (_stream != null && !_stream.MatchesProfile(profile)) {
                _stream.Dispose(); _stream = null; _streamFailed = true; _failedView = view; _failedScope = operation.Scope;
                return operation.StreamEnd; // Never emit a stream's previous decoration/width after a route change.
            }
            // A streamed scope keeps its opening pair across native messages and its final footer.
            profile = _stream?.Profile ?? CurrentHostColors(profile);
            DefaultDisplayContext context = new DefaultDisplayContext(profile, operation.Scope, mode);
            // Frames read the session's length from this scope; without a preference they use the environment default.
            ConsoleViewLength? preference = ViewLength();
            using IDisposable? length = preference.HasValue ? FrameScale.UseLength(preference.Value) : null;
            if (operation.SingleBuilder != null) {
                encoded = DefaultDisplayRenderer.Prepare(operation.SingleBuilder(operation.Objects[0].BaseObject, context), profile, view.Budget.Bytes);
            } else if (operation.Collected) {
                object[] objects = operation.Objects.Select(value => value.BaseObject).ToArray();
                IWidget widget = view.CollectedBuilder != null ? view.CollectedBuilder(objects, context)
                    : DisplayStreamSample.BuildTable(view, context, objects);
                encoded = DefaultDisplayRenderer.Prepare(widget, profile, view.Budget.Bytes);
            } else if (operation.Hint) {
                encoded = DefaultDisplayRenderer.Prepare(new ViewHint { MoreRows = operation.More }, profile);
            } else if (operation.NativeCount > 0) {
                encoded = DefaultDisplayRenderer.Prepare(TextBlock.Plain(operation.NativeCount.ToString(context.Culture) + " rows · native output · collection budget exceeded", Styling.ThemeToken.Muted), profile);
            } else if (operation.StreamEnd) {
                encoded = _stream?.Complete() ?? string.Empty;
                _stream = null;
            } else {
                if (_streamFailed && ReferenceEquals(view, _failedView) && operation.Scope == _failedScope && view.Batch == DefaultDisplayBatch.Stream) { return false; }
                object[] objects = operation.Objects.Select(value => value.BaseObject).ToArray();
                if (view.Batch == DefaultDisplayBatch.Stream) {
                    if (_stream == null) { _stream = new DefaultDisplayStream(view, context, objects); }
                    System.Text.StringBuilder block = new System.Text.StringBuilder();
                    foreach (object value in objects) {
                        block.Append(_stream.Append(value));
                        if ((long)block.Length * 2 > view.Budget.Bytes) { throw new InvalidOperationException("The rendered stream block exceeds its output budget."); }
                    }
                    encoded = block.ToString();
                } else if (view.Batch == DefaultDisplayBatch.Collect) {
                    encoded = DefaultDisplayRenderer.Prepare(DisplayRows.Collected(view, objects, context, operation.More, preference, operation.OpenEnded), profile, view.Budget.Bytes);
                } else { encoded = DefaultDisplayRenderer.Prepare(view.Builder(objects, context), profile, view.Budget.Bytes); }
            }
            if (encoded.Length > 0) {
                // The "+N more" line belongs to the rows above it.
                if (_separatorPending && !operation.Hint) { encoded = Environment.NewLine + encoded; }
                long maximum = operation.NativeCount > 0 ? 16 * 1024 * 1024 : view.Budget.Bytes;
                if ((long)encoded.Length * 2 > maximum) { throw new InvalidOperationException("The completed frame exceeds its output budget."); }
            }
        } catch (Exception ex) when (!(ex is PipelineStoppedException)) {
            if (view.Batch == DefaultDisplayBatch.Stream) { _stream?.Dispose(); _stream = null; _streamFailed = true; _failedView = view; _failedScope = operation.Scope; }
            if (_state.Diagnostic(view.ViewId)) { _sink.WriteVerbose("ConsoleMonster view '" + view.ViewId + "' used native formatting: " + ex.Message); }
            return false;
        }
        // Recheck after user code. A builder may have started transcription or changed the route.
        if (!DefaultDisplayHostGate.CanRender(_sink, _topLevel, _transcript, Terminal.GetCurrentProfile()) || _state.Mode(view.Lease) == DefaultDisplayMode.Off) { return false; }
        // One bounded host call. Host transport errors are not renderer errors: replay could duplicate a partial write.
        if (encoded.Length > 0) {
            _sink.Host.UI.Write(encoded);
            Terminal.ViewShown?.Invoke(encoded);
            _separatorPending = operation.SingleBuilder != null || operation.Collected || operation.NativeCount > 0 || operation.StreamEnd || view.Batch != DefaultDisplayBatch.Stream;
        }
        if (operation.StreamEnd) { _separatorPending = true; }
        if (_replayed) { _state.ReplayEndedRich = true; }
        return true;
    }
    /// <summary>Erases owned transient state without writing pipeline objects.</summary>
    public void Dispose() {
        if (_disposed) { return; }
        _disposed = true; _observer?.Dispose(); _lifetime?.Dispose(); _status?.Dispose(); _status = null; _stream?.Dispose(); _stream = null; _pending.Clear();
    }
    private TerminalProfile CurrentHostColors(TerminalProfile profile) {
        if (profile.Mode == OutputMode.Plain || profile.ColorDepth == ColorDepth.None) { return profile; }
        // Read both before running a builder. An unavailable RawUI pair uses Render's native-fallback path.
        System.Management.Automation.Host.PSHostRawUserInterface raw = _sink.Host.UI.RawUI;
        ConsoleColor foreground = raw.ForegroundColor;
        ConsoleColor background = raw.BackgroundColor;
        // A Unix host reports the terminal's own default colours as -1: the encoded resets already restore those.
        if (!Enum.IsDefined(typeof(ConsoleColor), foreground) || !Enum.IsDefined(typeof(ConsoleColor), background)) { return profile; }
        return profile.WithDefaultColors(Styling.Color.FromConsoleColor(foreground), Styling.Color.FromConsoleColor(background));
    }
    /// <summary>Reads <c>$ConsoleViewLengthPreference</c> as a string or enum only; other values never run application code.</summary>
    private ConsoleViewLength? ViewLength() {
        object? value;
        try { value = _sink.SessionState.PSVariable.GetValue("ConsoleViewLengthPreference"); }
        catch (Exception) { return null; }
        if (value is PSObject wrapped) { value = wrapped.BaseObject; }
        if (value == null) { return null; }
        if (value is ConsoleViewLength typed && Enum.IsDefined(typeof(ConsoleViewLength), typed)) { return typed; }
        if (value is string text && FrameScale.TryParseLength(text, out ConsoleViewLength parsed)) { return parsed; }
        if (_state.Diagnostic("ConsoleViewLengthPreference")) { _sink.WriteVerbose("$ConsoleViewLengthPreference must be Summary, Standard or Full; ConsoleMonster views use the default length."); }
        return null;
    }
    private bool PlainStyle() {
        try {
            object? style = _sink.SessionState.PSVariable.GetValue("PSStyle");
            return style != null && string.Equals(style.GetType().GetProperty("OutputRendering")?.GetValue(style, null)?.ToString(), "PlainText", StringComparison.Ordinal);
        } catch (Exception) { return true; }
    }
}
