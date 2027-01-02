using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;

namespace ConsoleMonster.Live {
    /// <summary>
    /// Single-use live renderer. Producers only enqueue; one background thread owns widget updates.
    /// Stop closes admission, joins that thread, drains accepted events and restores the terminal.
    /// </summary>
    public sealed partial class LiveSession : IWidgetUpdateDispatcher, IDisposable {
        private static readonly object CurrentGate = new object();
        private static readonly List<LiveSession> Running = new List<LiveSession>();
        private static LiveSession? _captureOwner;
        private readonly IWidget _root;
        private readonly LiveSessionOptions _options;
        private readonly ConcurrentDictionary<string, ILiveTarget> _targets = new ConcurrentDictionary<string, ILiveTarget>(StringComparer.Ordinal);
        private readonly List<ILiveTarget> _logTargets = new List<ILiveTarget>();
        private readonly ConcurrentQueue<LiveEvent> _queue = new ConcurrentQueue<LiveEvent>();
        // Whole writes applied by the dispatcher, then printed above an inline area or after a full-screen session.
        private readonly ConcurrentQueue<ConsoleWriteBlock> _unroutedLines = new ConcurrentQueue<ConsoleWriteBlock>();
        // Writes that came too late for the event queue. They go out after everything still in it.
        private readonly ConcurrentQueue<ConsoleWriteBlock> _lateLines = new ConcurrentQueue<ConsoleWriteBlock>();
        private readonly object _lifecycle = new object();
        private readonly object _finishGate = new object();
        private readonly object _outputGate = new object();
        private readonly ManualResetEvent _wake = new ManualResetEvent(false);
        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
        private readonly Stopwatch _watch = new Stopwatch();
        private Thread? _thread;
        private TerminalGuard? _guard;
        private CancellationTokenRegistration _guardRegistration;
        private ConsoleCapture? _capture;
        private ITerminalOutput? _output;
        private RenderContext? _context;
        private LiveRecorder? _recorder;
        private ILiveTarget? _logTarget;
        private CellBuffer? _frame;
        private TimeSpan _clockStart;
        private TimeSpan _stoppedElapsed;
        private double _timelineScale = 1.0; // Replay runs the displayed clock on the recorded timeline.
        private bool _streamTimestamps;
        private readonly ResizeCoalescer _resizeCoalescer = new ResizeCoalescer(TimeSpan.FromMilliseconds(100));
        private int _windowLeft;
        private int _windowTop;
        private long _resizes;
        private long _renderErrors;
        private Output.ConsoleFontWatcher? _fontWatcher;
        private readonly HotReload.Watcher _hotReload = new HotReload.Watcher();
        private bool _began; // Output initialization succeeded, including append-only sessions: stopping can print the final state.
        private Exception? _failure; // The first fatal rendering, required-recording or output exception.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> _unknownTargets = new System.Collections.Concurrent.ConcurrentDictionary<string, long>(StringComparer.Ordinal);
        private int _state; // 0: new, 1: running, 2: stopping, 3: stopped
        // How many of them this thread is in: a callback that stops the session must not wait for its own caller.
        private readonly ThreadLocal<int> _ownAdmissions = new ThreadLocal<int>();
        private int _admission; // Sign bit closes admission; the remaining bits count admitted publications.
        private int _invalidate;
        private bool _callerStopping;
        private bool _renderExited;
        private bool _cleanupDeferred; // Protected by _lifecycle, including the final render-thread handoff.
        private bool _restored;
        private bool _finishing;
        private volatile bool _interrupted; // Ctrl+C or Cancel before the session stopped: the last frame says it was stopped.
        private long _eventsPosted;
        private int _queued;
        private long _eventsApplied;
        private long _eventsDropped;
        private long _framesRendered;
        private long _applyErrors;
        private Exception? _lastError;

        /// <summary>Discovers targets in the widget tree. Definitions must remain stable after construction.</summary>
        /// <param name="root">Dashboard root.</param>
        /// <param name="options">Optional configuration, fixed when Start is called.</param>
        public LiveSession(IWidget root, LiveSessionOptions? options = null) {
            _root = root ?? throw new ArgumentNullException(nameof(root));
            _options = options ?? new LiveSessionOptions();
            Discover(root);
            _updateTargets = new Dictionary<string, ILiveTarget>(_targets, StringComparer.Ordinal);
            foreach (Phases phases in _updateTargets.Values.OfType<Phases>()) { PhaseKeys(phases); }
            _discovered = true;
        }

        /// <summary>The root widget the session renders.</summary>
        public IWidget Root => _root;

        /// <summary>The most recently started running session that draws on a target (a headless terminal's app), or null.</summary>
        internal static LiveSession? CurrentFor(ITerminalTarget target) {
            lock (CurrentGate) {
                for (int i = Running.Count - 1; i >= 0; i--) {
                    if (Running[i].IsRunning && ReferenceEquals(Running[i]._target, target)) { return Running[i]; }
                }
            }
            return null;
        }

        /// <summary>The most recently started session that is still running, across all runspaces.</summary>
        public static LiveSession? Current {
            get {
                lock (CurrentGate) {
                    for (int i = Running.Count - 1; i >= 0; i--) {
                        if (Running[i].IsRunning) { return Running[i]; }
                    }
                    return null;
                }
            }
        }

        /// <summary>Whether the session is accepting live work.</summary>
        public bool IsRunning => Volatile.Read(ref _state) == 1;

        /// <summary>Cancelled by Stop or the first intercepted Ctrl+C.</summary>
        public CancellationToken Cancellation => _cancellation.Token;

        /// <summary>The number of size changes the session redrew for (coalesced: rapid drags count once per redraw).</summary>
        public long Resizes => Interlocked.Read(ref _resizes);

        /// <summary>Frames where the layout threw and a one-line note was shown instead (the session keeps running).</summary>
        public long RenderErrors => Interlocked.Read(ref _renderErrors);

        /// <summary>
        /// The terminal width probe result for this session ("width probe (cursor report, 12 ms): ..."), the reason it was
        /// skipped, or null when probing was not applicable (Stream/Plain output, a borrowed output, or explicit width settings).
        /// </summary>
        public string? WidthDecision { get; private set; }

        /// <summary>
        /// Time since Start, frozen after shutdown. During <see cref="Replay(IWidget, System.IO.TextReader, LiveSessionOptions, double, CancellationToken)"/> it follows the recorded timeline
        /// (real time multiplied by the replay speed), so the header clock agrees with recorded timestamps.
        /// With a recording target's SkipDelays enabled and no explicit clock, it advances only as <see cref="Delay"/> completes.
        /// </summary>
        public TimeSpan Elapsed {
            get {
                int state = Volatile.Read(ref _state);
                if (state == 0) {
                    return TimeSpan.Zero;
                }
                if (state == 3) {
                    return _stoppedElapsed;
                }
                return Scale(ReadElapsed());
            }
        }

        private TimeSpan RealElapsed {
            get {
                int state = Volatile.Read(ref _state);
                return state == 1 || state == 2 ? ReadElapsed() : TimeSpan.Zero;
            }
        }

        private TimeSpan Scale(TimeSpan real) {
            return _timelineScale == 1.0 ? real : TimeSpan.FromTicks((long)(real.Ticks * _timelineScale));
        }

        /// <summary>Number of events accepted before shutdown closed admission.</summary>
        public long EventsPosted => Interlocked.Read(ref _eventsPosted);

        /// <summary>Number of events successfully applied.</summary>
        public long EventsApplied => Interlocked.Read(ref _eventsApplied);

        /// <summary>Number of events ignored because the target was unknown, or admission had closed.</summary>
        public long EventsDropped => Interlocked.Read(ref _eventsDropped);

        /// <summary>Number of frames rendered, including the final frame.</summary>
        public long FramesRendered => Interlocked.Read(ref _framesRendered);

        /// <summary>Number of target Apply calls that threw.</summary>
        public long ApplyErrors => Interlocked.Read(ref _applyErrors);

        /// <summary>Most recent target, rendering, recording or cleanup exception.</summary>
        public Exception? LastError => Volatile.Read(ref _lastError);

        /// <summary>The first fatal rendering, required-recording or output exception, including failed shutdown draining, flushing or summary output, or null.</summary>
        public Exception? Failure => Volatile.Read(ref _failure);

        // Read after Start: the selected output, including host policy and explicit overrides, owns this capability.
        // A menu can lend a real live surface while its detected process profile is stream/redirected.
        // Keep that explicit host contract; accessibility and Live=false still require append-only output.
        internal Capabilities.GlyphTier GlyphTier => _context?.Glyphs.Tier ?? Capabilities.GlyphTier.Full;

        internal bool SupportsLiveFrames => !_options.AppendOnly && _context?.Profile.IsAccessible != true && _output?.SupportsLiveFrames == true;

        /// <summary>
        /// A snapshot of the session's counters, the target names that received updates but do not exist, and the errors,
        /// so hosts can report problems that would otherwise disappear behind the live screen.
        /// </summary>
        /// <returns>The snapshot.</returns>
        public LiveSessionCounters GetCounters() {
            return new LiveSessionCounters(EventsPosted, EventsApplied, EventsDropped, ApplyErrors, RenderErrors, FramesRendered, Resizes,
                new Dictionary<string, long>(_unknownTargets, StringComparer.Ordinal), LastError, Failure);
        }

        /// <summary>A snapshot of registered target names.</summary>
        public IReadOnlyCollection<string> TargetNames => new List<string>(_targets.Keys);

        /// <summary>Registers an additional target, rejecting duplicate names and the reserved log alias.</summary>
        /// <param name="target">Target to register.</param>
        public void Register(ILiveTarget target) => Add(target, true);

        // An independent target stays in the update lookup whatever the tree holds; a joined one is found in the tree.
        private void Add(ILiveTarget target, bool independent) {
            if (target == null) { throw new ArgumentNullException(nameof(target)); }
            lock (_lifecycle) {
                if (_state >= 2) { throw new InvalidOperationException("The session has stopped."); }
                if (string.IsNullOrEmpty(target.WidgetId)) { throw new ArgumentException("A live widget needs a nonempty WidgetId.", nameof(target)); }
                if (target.WidgetId == "$log") { throw new ArgumentException("'$log' is reserved for the session log; give the widget another WidgetId.", nameof(target)); }
                if (!_targets.TryAdd(target.WidgetId, target)) {
                    throw new ArgumentException(DuplicateWidgetId(target.WidgetId, _targets.TryGetValue(target.WidgetId, out ILiveTarget? existing) ? existing : null, target), nameof(target));
                }
                if (_discovered) {
                    lock (_updateGate) {
                        if (independent) { _additionalTargets[target.WidgetId] = target; }
                        _updateTargets[target.WidgetId] = target;
                        if (target is Phases phases) { PhaseKeys(phases); }
                    }
                }
                if (target is ILogTarget) { lock (_logTargets) { _logTargets.Add(target); } }
                if (_logTarget == null && target is ILogTarget && (_options.LogTarget == null || _options.LogTarget == target.WidgetId)) {
                    Volatile.Write(ref _logTarget, target);
                }
            }
        }

        /// <summary>
        /// A handle to the <see cref="Widgets.RegionWidget"/> named <paramref name="widgetId"/>: <c>session.Region("main").Set(widget)</c>
        /// replaces its content between frames, from any thread.
        /// </summary>
        /// <param name="widgetId">The slot name.</param>
        /// <returns>The handle.</returns>
        /// <exception cref="ArgumentException">No slot has that name.</exception>
        public Widgets.RegionHandle Region(string widgetId) {
            if (widgetId == null) { throw new ArgumentNullException(nameof(widgetId)); }
            if (!TryGetUpdateTarget(widgetId, out ILiveTarget? target) || !(target is Widgets.RegionWidget slot)) {
                throw new ArgumentException("The session has no region (RegionWidget) named '" + widgetId + "'.", nameof(widgetId));
            }
            return slot.Handle(this);
        }

        // Live widgets a host adds to a running layout (a run board's stage track or panels) join the session. A name already
        // used by another widget is rejected, as Register does. The widget being replaced (an older stage track) leaves unless
        // the layout still draws it elsewhere, so its names pass to the new one and updates reach what is drawn. Joined widgets are found through the layout,
        // so a region inside them can still replace its content. The layout makes its change through apply once the names
        // are accepted, under the update gate, so a region update that rebuilds the update lookup from the layout sees
        // either the old layout and registrations or the new ones, never the new widgets without their names.
        internal void Join(IWidget? widget, IWidget? replaces, Action apply) {
            if (apply == null) { throw new ArgumentNullException(nameof(apply)); }
            lock (_lifecycle) {
                if (_state >= 2) { apply(); return; }
                List<ILiveTarget> leaving = LiveTargets(replaces);
                List<ILiveTarget> joining = LiveTargets(widget);
                Dictionary<string, ILiveTarget> names = new Dictionary<string, ILiveTarget>(StringComparer.Ordinal);
                lock (_updateGate) {
                    // Names come from the drawn widgets and from region content accepted but not yet drawn, so a queued
                    // replacement cannot later take over a name a joined widget was given.
                    foreach (ILiveTarget target in joining) {
                        ILiveTarget? existing = names.TryGetValue(target.WidgetId, out ILiveTarget? sibling) ? sibling
                            : _targets.TryGetValue(target.WidgetId, out ILiveTarget? registered) && !leaving.Contains(registered) ? registered
                            : _updateTargets.TryGetValue(target.WidgetId, out ILiveTarget? accepted) && !leaving.Contains(accepted) ? accepted : null;
                        if (existing != null && !ReferenceEquals(existing, target)) {
                            throw new ArgumentException(DuplicateWidgetId(target.WidgetId, existing, target), nameof(widget));
                        }
                        names[target.WidgetId] = target;
                    }
                    apply();
                    // A replaced widget the layout still draws elsewhere (the same widget in a panel, say) keeps its registration.
                    List<ILiveTarget> drawn = leaving.Count == 0 ? leaving : LiveTargets(_root);
                    foreach (ILiveTarget target in leaving.Where(t => !joining.Contains(t) && !drawn.Contains(t))) { Leave(target); }
                    foreach (ILiveTarget target in joining) {
                        if (!(_targets.TryGetValue(target.WidgetId, out ILiveTarget? current) && ReferenceEquals(current, target))) { Add(target, false); }
                    }
                    // Queued content of a region the layout no longer draws leaves the lookup with it.
                    RebuildUpdateTargets();
                }
            }
        }

        private static List<ILiveTarget> LiveTargets(IWidget? widget) {
            List<ILiveTarget> found = new List<ILiveTarget>();
            void Visit(IWidget item) {
                if (item is ILiveTarget target && !string.IsNullOrEmpty(target.WidgetId) && target.WidgetId != "$log" && !found.Contains(target)) { found.Add(target); }
                if (item is IContainer container) { foreach (IWidget child in container.Children) { Visit(child); } }
            }
            if (widget != null) { Visit(widget); }
            return found;
        }

        // Removes a widget that is no longer drawn from event delivery, the log alias and the update lookup.
        private void Leave(ILiveTarget target) {
            ((ICollection<KeyValuePair<string, ILiveTarget>>)_targets).Remove(new KeyValuePair<string, ILiveTarget>(target.WidgetId, target));
            lock (_logTargets) { _logTargets.Remove(target); }
            if (ReferenceEquals(Volatile.Read(ref _logTarget), target)) { Volatile.Write(ref _logTarget, null); }
            if (_discovered) {
                lock (_updateGate) {
                    if (_updateTargets.TryGetValue(target.WidgetId, out ILiveTarget? update) && ReferenceEquals(update, target)) { _updateTargets.Remove(target.WidgetId); }
                    if (_additionalTargets.TryGetValue(target.WidgetId, out ILiveTarget? additional) && ReferenceEquals(additional, target)) { _additionalTargets.Remove(target.WidgetId); }
                }
            }
        }

        // Live widgets inside newly shown content join the session, replacing older widgets with the same names.
        private void Adopt(IWidget widget) {
            if (widget is ILiveTarget target && !string.IsNullOrEmpty(target.WidgetId) && target.WidgetId != "$log") {
                lock (_logTargets) {
                    if (_targets.TryGetValue(target.WidgetId, out ILiveTarget? previous)) { _logTargets.Remove(previous); }
                    if (target is ILogTarget) { _logTargets.Add(target); }
                }
                _targets[target.WidgetId] = target;
            }
            if (widget is IContainer container) {
                foreach (IWidget child in container.Children) { Adopt(child); }
            }
        }

        // A region shows other content. Its old live widgets stop receiving updates, unless the layout still draws them
        // elsewhere or they were registered on their own.
        private void SwapTargets(IWidget? previous, RegionWidget slot) {
            // Joined widgets change the layout under the same gate, so none can leave between reading the layout and
            // registering what it draws.
            lock (_updateGate) {
                List<ILiveTarget> live = LiveTargets(_root);
                foreach (ILiveTarget additional in _additionalTargets.Values) {
                    if (additional is IWidget widget) { live.AddRange(LiveTargets(widget)); }
                    else { live.Add(additional); }
                }
                if (previous != null) { Detach(previous, live); }
                foreach (IWidget child in slot.Children) { Adopt(child); }
                // A widget whose name the old content had taken over gets it back.
                foreach (ILiveTarget target in live) {
                    if (_targets.TryAdd(target.WidgetId, target) && target is ILogTarget) { lock (_logTargets) { _logTargets.Add(target); } }
                }
                ResolveLogTarget();
            }
        }

        // Removed content must stop receiving both named updates and the reserved log alias.
        private void Detach(IWidget widget, List<ILiveTarget> live) {
            if (widget is ILiveTarget target && !live.Contains(target)) {
                ((ICollection<KeyValuePair<string, ILiveTarget>>)_targets).Remove(new KeyValuePair<string, ILiveTarget>(target.WidgetId, target));
                lock (_logTargets) { _logTargets.Remove(target); }
            }
            if (widget is IContainer container) {
                foreach (IWidget child in container.Children) { Detach(child, live); }
            }
        }

        /// <summary>Looks up a registered target, including the reserved log alias.</summary>
        /// <param name="widgetId">Target name.</param>
        /// <param name="target">Matching target, or null.</param>
        /// <returns>Whether the target exists.</returns>
        public bool TryGetTarget(string widgetId, out ILiveTarget? target) {
            if (widgetId == null) { throw new ArgumentNullException(nameof(widgetId)); }
            if (widgetId == "$log") { target = Volatile.Read(ref _logTarget); return target != null; }
            return _targets.TryGetValue(widgetId, out target);
        }

        /// <inheritdoc />
        public void Update(string widgetId, WidgetUpdate update) => ConsoleUpdate.Apply(this, widgetId, update);

        /// <summary>Enqueues without per-event signaling. Topology and cell-capacity operations share the update gate. Events may be queued before Start.</summary>
        /// <param name="liveEvent">Event; zero timestamps are stamped relative to Start.</param>
        public void Post(LiveEvent liveEvent) {
            if (liveEvent == null) { throw new ArgumentNullException(nameof(liveEvent)); }
            if (!TryPost(liveEvent)) { Interlocked.Increment(ref _eventsDropped); }
        }

        // The console-write caller can fall back when admission closes, without counting that write as a dropped update.
        private bool TryPost(LiveEvent liveEvent, bool reserved = false) {
            while (true) {
                int admission = Volatile.Read(ref _admission);
                if (admission < 0) {
                    if (reserved) { Interlocked.Decrement(ref _queued); }
                    return false;
                }
                if (Interlocked.CompareExchange(ref _admission, admission + 1, admission) == admission) { break; }
            }
            bool published = false;
            _ownAdmissions.Value++;
            try {
                if (!reserved && !(reserved = TryReserve(liveEvent))) { return false; }
                if (liveEvent.Operation == "set" || liveEvent.Operation == "add" || liveEvent.Operation == "count" || liveEvent.Operation == "clear" || liveEvent.Operation == "state" || liveEvent.Operation == "insert") {
                    lock (_updateGate) {
                        // A failed caller clock must not leave the projected tree ahead of the queue.
                        liveEvent = Stamp(liveEvent);
                        if (liveEvent.Operation == "clear" || (liveEvent.Operation == "set" && (liveEvent.Payload is IWidget || liveEvent.Text != null))) {
                            ProjectContent(liveEvent);
                        }
                        ProjectCellCount(liveEvent);
                        ProjectPhaseKey(liveEvent);
                        published = TryPublish(liveEvent);
                    }
                } else { published = TryPublish(Stamp(liveEvent)); }
            } finally {
                // A projection that throws must hand back the slot it reserved.
                if (reserved && !published) { Interlocked.Decrement(ref _queued); }
                _ownAdmissions.Value--;
                Interlocked.Decrement(ref _admission);
            }
            return published;
        }

        // A clock that stopped the session leaves nothing that could still take the event.
        private bool TryPublish(LiveEvent liveEvent) {
            if (Volatile.Read(ref _state) == 3) { return false; }
            Publish(liveEvent);
            return true;
        }

        /// <summary>Enqueues a line for the session log target.</summary>
        /// <param name="line">Text.</param>
        /// <param name="level">Stream or severity, default out.</param>
        public void Write(string line, string level = "out") => Post(new LiveEvent("$log", "write", text: line, status: level));

        /// <summary>Begins an ambient progress scope for this session.</summary>
        /// <param name="widgetId">Target name.</param>
        /// <param name="key">Optional item key.</param>
        /// <returns>The scope lifetime.</returns>
        public IDisposable Scope(string widgetId, string? key = null) => TerminalScope.Begin(this, widgetId, key);

        /// <summary>Forces the next live tick to redraw fully.</summary>
        public void Invalidate() => Interlocked.Exchange(ref _invalidate, 1);

        /// <summary>Runs work inside a session, restoring the terminal even when work throws.</summary>
        /// <param name="work">Work to execute.</param>
        public void Run(Action<LiveSession> work) {
            if (work == null) { throw new ArgumentNullException(nameof(work)); }
            Start();
            try { work(this); }
            finally { Dispose(); }
        }

        /// <summary>Runs asynchronous work with linked caller and session cancellation.</summary>
        /// <param name="work">Work to execute.</param>
        /// <param name="ct">Caller cancellation.</param>
        /// <returns>Completion, preserving work exceptions after restoration.</returns>
        public async Task RunAsync(Func<LiveSession, CancellationToken, Task> work, CancellationToken ct = default) {
            if (work == null) { throw new ArgumentNullException(nameof(work)); }
            Start();
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct, Cancellation))
            using (ct.Register(RequestCancellation)) {
                try { await work(this, linked.Token).ConfigureAwait(false); }
                finally {
                    Stop();
                    if (Thread.CurrentThread != _thread && !Monitor.IsEntered(_finishGate)) {
                        await _outputStopped.Task.ConfigureAwait(false);
                    }
                }
            }
        }

        /// <summary>Stops the session and waits for final output and terminal restoration. A dispatcher callback requests its own loop to finish.</summary>
        public void Dispose() {
            Stop();
            // Stop can hand blocked callbacks back to the dispatcher after its bounded join.
            // A completed public lifetime must wait for its last write and terminal restoration.
            if (Thread.CurrentThread != _thread && !Monitor.IsEntered(_finishGate)) {
                _outputStopped.Task.GetAwaiter().GetResult();
            }
        }

        // Default ids are per kind (a bar chart is "bars"), so two widgets of one kind in a live tree need their own ids.
        internal static string DuplicateWidgetId(string widgetId, ILiveTarget? first, ILiveTarget second) =>
            "Two live widgets use the WidgetId '" + widgetId + "' (" + (first?.GetType().Name ?? "another widget") + " and " + second.GetType().Name
            + "). Give each its own WidgetId (-WidgetId in PowerShell, the widgetId argument in C#), for example '" + widgetId + "-2'; a widget's default id comes from its kind.";

        /// <summary>Checks a widget tree before it goes live: every live widget needs its own WidgetId.</summary>
        /// <param name="root">The tree a session or dashboard will own.</param>
        /// <exception cref="ArgumentException">Two live widgets share an id, or one uses the reserved '$log'.</exception>
        internal static void ValidateWidgetIds(IWidget root) {
            if (root == null) { throw new ArgumentNullException(nameof(root)); }
            var seen = new Dictionary<string, ILiveTarget>(StringComparer.Ordinal);
            var visited = new HashSet<IWidget>();
            void Visit(IWidget widget) {
                if (!visited.Add(widget)) { return; }
                if (widget is ILiveTarget target && !string.IsNullOrEmpty(target.WidgetId)) {
                    if (target.WidgetId == "$log") { throw new ArgumentException("'$log' is reserved for the session log; give the widget another WidgetId.", nameof(root)); }
                    if (seen.TryGetValue(target.WidgetId, out ILiveTarget? first)) { throw new ArgumentException(DuplicateWidgetId(target.WidgetId, first, target), nameof(root)); }
                    seen.Add(target.WidgetId, target);
                }
                if (widget is IContainer container) { foreach (IWidget child in container.Children) { Visit(child); } }
            }
            Visit(root);
        }

        private void Discover(IWidget widget) {
            if (widget is ILiveTarget target) { Register(target); }
            if (widget is IContainer container) {
                foreach (IWidget child in container.Children) { Discover(child); }
            }
        }

        private TimeSpan ReadElapsed() {
            if (_context == null) { return TimeSpan.Zero; }
            TimeSpan elapsed = _options.Clock != null ? _options.Clock() - _clockStart
                : _delayClock ? TimeSpan.FromTicks(Interlocked.Read(ref _playbackTicks)) : _watch.Elapsed;
            return elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed;
        }

        private LiveEvent Stamp(LiveEvent item) => item.Time == 0 ? item.WithTime((long)Elapsed.TotalMilliseconds) : item;

        // Publishes an event whose queue slot TryReserve already counted.
        private void Publish(LiveEvent liveEvent) {
            _queue.Enqueue(liveEvent);
            Interlocked.Increment(ref _eventsPosted);
        }

        private bool TryDequeue(out LiveEvent liveEvent) {
            if (!_queue.TryDequeue(out LiveEvent? item)) { liveEvent = null!; return false; }
            Interlocked.Decrement(ref _queued);
            liveEvent = item;
            return true;
        }

        // Widget and log updates, captured console lines included, obey MaxQueuedEvents, whatever their ids (widgets such
        // as $progress included); console writes and the session's own control events ($frame, $flush, $checkpoint,
        // $console, markers) are always admitted, so a full queue cannot strand a pause or a waiting writer. The slot is
        // counted before the check, so concurrent producers cannot all see room for one more and overfill the queue.
        // Events that belong together get their slots together, and an empty queue takes them whatever the limit.
        private bool TryReserve(LiveEvent liveEvent, int count = 1) {
            int queued = Interlocked.Add(ref _queued, count);
            int limit = _options.MaxQueuedEvents;
            if (limit <= 0 || queued <= limit || queued == count) { return true; }
            switch (liveEvent.WidgetId) {
                case "$frame":
                case "$flush":
                case "$checkpoint":
                case "$console":
                case MarkerTarget:
                    return true;
                default:
                    Interlocked.Add(ref _queued, -count);
                    return false;
            }
        }

        private void Error(Exception error) => Volatile.Write(ref _lastError, error);

        private void Fail(Exception error) {
            Interlocked.CompareExchange(ref _failure, error, null);
            Error(error);
            // A failure is reported as an error, not as a stop the user asked for.
            RequestCancellation(true, interrupted: false);
        }

        private void CloseAdmission() {
            while (true) {
                int admission = Volatile.Read(ref _admission);
                if (admission < 0 || Interlocked.CompareExchange(ref _admission, admission | int.MinValue, admission) == admission) { return; }
            }
        }

        private void ResolveLogTarget() {
            ILiveTarget? selected = null;
            lock (_logTargets) {
                foreach (ILiveTarget candidate in _logTargets) {
                    if (_options.LogTarget == null || candidate.WidgetId == _options.LogTarget) { selected = candidate; break; }
                }
                Volatile.Write(ref _logTarget, selected);
            }
        }
    }
}
