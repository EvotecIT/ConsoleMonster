using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ConsoleMonster.Prompts {
    /// <summary>A segment's last observation and probe diagnostics.</summary>
    public sealed class PromptSegmentReading {
        internal PromptSegmentReading(string name, PromptSegmentValue? value, TimeSpan duration, TimeSpan? age, bool stale) {
            Name = name; Value = value; Duration = duration; Age = age; IsStale = stale;
        }
        /// <summary>The provider's name.</summary>
        public string Name { get; }
        /// <summary>The last available value.</summary>
        public PromptSegmentValue? Value { get; }
        /// <summary>The most recent evaluation duration.</summary>
        public TimeSpan Duration { get; }
        /// <summary>Time since the last successful observation, if any.</summary>
        public TimeSpan? Age { get; }
        /// <summary>Whether no fresh answer is available: the refresh failed or missed its budget, or the value expired with no refresh in flight.</summary>
        public bool IsStale { get; }
    }

    /// <summary>Evaluates prompt providers and owns the asynchronous cache for one shell session.</summary>
    public sealed class PromptEngine : IDisposable {
        private readonly object _gate = new object();
        private readonly Dictionary<string, IPromptSegment> _providers;
        private readonly Dictionary<string, State> _states = new Dictionary<string, State>(StringComparer.OrdinalIgnoreCase);
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly Func<DateTimeOffset> _clock;
        private readonly Action<Action> _queue;
        private readonly Func<TimeSpan, Action, IDisposable> _deadline;
        private bool _disposed;

        /// <summary>Uses the built-in segment catalogue, or a caller-owned provider catalogue.</summary>
        public PromptEngine(IEnumerable<IPromptSegment>? segments = null)
            : this(segments ?? PromptSegments.All, () => DateTimeOffset.UtcNow, body => Task.Run(body)) { }

        internal PromptEngine(IEnumerable<IPromptSegment> segments, Func<DateTimeOffset> clock, Action<Action> queue,
            Func<TimeSpan, Action, IDisposable>? deadline = null) {
            _providers = segments.ToDictionary(segment => segment.Name, StringComparer.OrdinalIgnoreCase);
            _clock = clock;
            _queue = queue;
            _deadline = deadline ?? ((due, body) => new Timer(_ => body(), null, due, Timeout.InfiniteTimeSpan));
        }

        /// <summary>The names that the built-in catalogue recognizes.</summary>
        public static IReadOnlyList<string> SegmentNames { get; } = Array.AsReadOnly(PromptSegments.All.Select(segment => segment.Name).Where(name => !name.StartsWith("_", StringComparison.Ordinal)).ToArray());

        /// <summary>Notifies the host when a background result changes. A subscriber must marshal editor access.</summary>
        public event Action<string>? Changed;

        /// <summary>The last reading for each built-in or custom provider that was used.</summary>
        public IReadOnlyList<PromptSegmentReading> Readings {
            get {
                DateTimeOffset now = _clock();
                lock (_gate) { return _states.Select(pair => Read(pair.Key == "_unique-path" ? "path" : pair.Key, pair.Value, now)).ToArray(); }
            }
        }

        internal bool? IsGitWorkTree(string providerPath) {
            lock (_gate) {
                return _states.TryGetValue("git", out State? state) && state.Path == providerPath && state.Observed.HasValue
                    ? state.Value != null : (bool?)null;
            }
        }

        /// <summary>Evaluates the configured segments and queues any asynchronous refreshes that are due.</summary>
        /// <param name="context">The current shell and terminal snapshot.</param>
        /// <param name="configuration">The segment lists and options for this prompt.</param>
        public void Refresh(PromptContext context, PromptConfiguration configuration) {
            IEnumerable<string> names = configuration.Left;
            if (!context.Terminal.IsAccessible && context.Terminal.Mode != Capabilities.OutputMode.Plain) {
                names = names.Concat(configuration.Right);
            }
            if (configuration.Transient != null) { names = names.Concat(configuration.Transient); }
            foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase)) {
                RefreshSegment(name, context, configuration.Options(name));
            }
        }

        internal void RefreshSegment(string name, PromptContext context, PromptSegmentOptions options) {
            if (name == "path" && options.Get("Style").Equals("Unique", StringComparison.OrdinalIgnoreCase)) {
                Get("_unique-path", context, options);
            }
            Get(name, context, options);
        }

        internal PromptSegmentReading Observe(string name, PromptContext context, PromptSegmentOptions options) {
            DateTimeOffset now = _clock();
            if (_providers.TryGetValue(name, out IPromptSegment? provider)) {
                lock (_gate) {
                    if (_states.TryGetValue(name, out State? state)) {
                        if (provider.Kind == PromptSegmentKind.Immediate && ReferenceEquals(state.ImmediateContext, context)
                            && state.Matches(context, options, trackEnvironment: false)) { return Read(name, state, now); }
                        if (provider.Kind == PromptSegmentKind.Async && state.Matches(context, options, TracksEnvironment(name))) {
                            return Read(name, state, now);
                        }
                    }
                }
                if (provider.Kind == PromptSegmentKind.Immediate) {
                    return new PromptSegmentReading(name, provider.Evaluate(context, options), TimeSpan.Zero, null, false);
                }
            }
            return new PromptSegmentReading(name, null, TimeSpan.Zero, null, false);
        }

        internal PromptSegmentReading Get(string name, PromptContext context, PromptSegmentOptions options) {
            if (!_providers.TryGetValue(name, out IPromptSegment? provider)) {
                return new PromptSegmentReading(name, null, TimeSpan.Zero, null, false);
            }
            DateTimeOffset now = _clock();
            if (provider.Kind == PromptSegmentKind.Immediate) {
                var watch = Stopwatch.StartNew();
                PromptSegmentValue? value = provider.Evaluate(context, options);
                lock (_gate) {
                    var instant = new State(context, options) { ImmediateContext = context, Value = value, Observed = now, Duration = watch.Elapsed };
                    if (!_disposed) { _states[name] = instant; }
                    return Read(name, instant, now);
                }
            }

            State state;
            CancellationTokenSource? probe = null;
            PromptSegmentReading reading;
            lock (_gate) {
                if (!_states.TryGetValue(name, out State? existing) || !existing.Matches(context, options, TracksEnvironment(name))) {
                    CancelLater(existing?.Probe);
                    state = _states[name] = new State(context, options);
                } else if (existing.HistoryId != context.HistoryId) {
                    // A command may have changed the answer: keep drawing the last value normally and confirm it now.
                    CancelLater(existing.Probe);
                    state = _states[name] = new State(context, options) {
                        Value = existing.Value, Observed = existing.Observed, Duration = existing.Duration, Failed = existing.Failed
                    };
                } else { state = existing; }
                if (!_disposed && state.Probe == null && state.Next <= now) {
                    probe = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                    state.Probe = probe;
                    state.Next = now + state.Lifetime;
                }
                reading = Read(name, state, now);
            }
            if (probe != null) {
                CancellationTokenSource scheduled = probe;
                _queue(() => Probe(name, provider, state, context, options, scheduled));
            }
            return reading;
        }

        private void Probe(string name, IPromptSegment segment, State state, PromptContext context,
            PromptSegmentOptions options, CancellationTokenSource probe) {
            var watch = Stopwatch.StartNew();
            PromptSegmentValue? value = null;
            bool failed = false;
            try {
                TimeSpan budget = TimeSpan.FromMilliseconds(options.Int("BudgetMilliseconds", DefaultBudget(name), 1, 2000));
                using IDisposable deadline = _deadline(budget, () => MissBudget(name, state, probe));
                probe.Token.ThrowIfCancellationRequested();
                value = segment.Evaluate(context, options.WithCancellation(probe.Token));
                probe.Token.ThrowIfCancellationRequested();
            } catch (Exception error) when (!(error is OutOfMemoryException || error is AccessViolationException)) {
                failed = true;
            }
            bool changed = false;
            lock (_gate) {
                if (!_disposed && _states.TryGetValue(name, out State? current) && ReferenceEquals(state, current)) {
                    DateTimeOffset now = _clock();
                    bool wasStale = IsStale(state, now);
                    changed = failed ? state.Value != null && !wasStale : !Same(state.Value, value) || value != null && wasStale;
                    state.Failed = failed;
                    state.Duration = watch.Elapsed;
                    if (!failed) {
                        state.Value = value;
                        state.Observed = now;
                        state.Next = state.Observed.Value + state.Lifetime;
                    }
                    state.Probe = null;
                }
                probe.Dispose();
            }
            if (changed) { Changed?.Invoke(name); }
        }

        // A refresh that misses its budget leaves no fresh answer, so the kept value turns muted now, not when the probe ends.
        private void MissBudget(string name, State state, CancellationTokenSource probe) {
            TryCancel(probe);
            bool changed = false;
            lock (_gate) {
                if (!_disposed && _states.TryGetValue(name, out State? current) && ReferenceEquals(state, current)
                    && ReferenceEquals(state.Probe, probe) && !state.Failed) {
                    state.Failed = true;
                    changed = state.Value != null;
                }
            }
            if (changed) { Changed?.Invoke(name); }
        }

        private static bool TracksEnvironment(string segment) {
            switch (segment) {
                case "python": case "rust": case "java": case "ruby": case "terraform": case "kubectl": case "azure": case "aws": case "gcloud": case "docker": return true;
                default: return false;
            }
        }

        private static int DefaultBudget(string segment) {
            switch (segment) {
                case "git": case "dotnet": case "node": case "python": case "go": case "rust": case "java": case "ruby": return 100;
                case "battery": return System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX) ? 100 : 20;
                default: return 20;
            }
        }

        private static bool Same(PromptSegmentValue? first, PromptSegmentValue? second) => ReferenceEquals(first, second)
            || first != null && second != null && first.Text == second.Text && first.Role == second.Role
            && first.Icon == second.Icon && first.Link == second.Link && first.Priority == second.Priority;

        private static PromptSegmentReading Read(string name, State state, DateTimeOffset now) {
            TimeSpan? age = state.Observed.HasValue ? now - state.Observed.Value : (TimeSpan?)null;
            return new PromptSegmentReading(name, state.Value, state.Duration, age, IsStale(state, now));
        }

        // A refresh still inside its budget counts as current; only a missing fresh answer is drawn muted.
        private static bool IsStale(State state, DateTimeOffset now) =>
            state.Failed || state.Probe == null && state.Observed.HasValue && now - state.Observed.Value >= state.Lifetime;

        /// <summary>Cancels pending probes and releases this session's cache.</summary>
        public void Dispose() {
            lock (_gate) {
                if (_disposed) { return; }
                _disposed = true;
                _states.Clear();
            }
            CancelLater(_stop, dispose: true);
        }

        private static void CancelLater(CancellationTokenSource? source, bool dispose = false) {
            if (source == null) { return; }
            _ = Task.Run(() => {
                TryCancel(source);
                if (dispose) { source.Dispose(); }
            });
        }

        private static void TryCancel(CancellationTokenSource source) {
            try { source.Cancel(); }
            catch (ObjectDisposedException) { }
            catch (AggregateException) { }
        }

        private sealed class State {
            internal string Path { get; }
            private readonly string _provider;
            private readonly PromptSegmentOptions _options;
            private readonly IReadOnlyDictionary<string, string> _environment;
            private readonly string? _home;

            internal State(PromptContext context, PromptSegmentOptions options) {
                Path = context.ProviderPath;
                HistoryId = context.HistoryId;
                _provider = context.Provider;
                _options = options;
                _environment = context.Environment;
                _home = context.Home;
                Lifetime = TimeSpan.FromMilliseconds(options.Int("CacheMilliseconds", 5000, 100, 3600000));
            }

            internal bool Matches(PromptContext context, PromptSegmentOptions options, bool trackEnvironment) {
                if (Path != context.ProviderPath || !string.Equals(_provider, context.Provider, StringComparison.OrdinalIgnoreCase)
                    || !ReferenceEquals(_options, options)) { return false; }
                if (!trackEnvironment) { return true; }
                if (_home != context.Home || _environment.Count != context.Environment.Count) { return false; }
                foreach (KeyValuePair<string, string> item in _environment) {
                    if (!context.Environment.TryGetValue(item.Key, out string? value) || value != item.Value) { return false; }
                }
                return true;
            }
            internal long HistoryId { get; }
            internal PromptContext? ImmediateContext { get; set; }
            internal TimeSpan Lifetime { get; }
            internal PromptSegmentValue? Value { get; set; }
            internal CancellationTokenSource? Probe { get; set; }
            internal DateTimeOffset Next { get; set; }
            internal DateTimeOffset? Observed { get; set; }
            internal TimeSpan Duration { get; set; }
            internal bool Failed { get; set; }
        }
    }
}
