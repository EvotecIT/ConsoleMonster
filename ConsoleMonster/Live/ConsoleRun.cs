using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using PowerForge.Fluent;

namespace ConsoleMonster.Live {
    /// <summary>Options for <c>ConsoleRun.ForEachAsync</c> and <see cref="RunMonitor"/>.</summary>
    [Fluent]
    public sealed class RunOptions {
        // Sequential PowerShell runs already enclose the body and completion in one scope.
        internal bool GroupCompletions { get; set; } = true;
        private int _throttleLimit = Math.Max(1, Environment.ProcessorCount);

        /// <summary>How many items run at the same time (default the processor count).</summary>
        public int ThrottleLimit {
            get => _throttleLimit;
            set => _throttleLimit = Math.Max(1, value);
        }

        /// <summary>The time one item may take, or null for no limit; an item past it is cancelled and counts as failed.</summary>
        public TimeSpan? Timeout { get; set; }

        private int _retryCount;

        /// <summary>How many more times a failed or timed-out item runs before it counts as failed (default 0). Cancelling the run does not retry.</summary>
        public int RetryCount {
            get => _retryCount;
            set => _retryCount = value < 0 ? throw new ArgumentOutOfRangeException(nameof(value)) : value;
        }

        private TimeSpan _retryDelay;

        /// <summary>The pause before each retry (default none).</summary>
        public TimeSpan RetryDelay {
            get => _retryDelay;
            set => _retryDelay = value < TimeSpan.Zero ? throw new ArgumentOutOfRangeException(nameof(value)) : value;
        }

        /// <summary>A title above the live view (markup), or null.</summary>
        public string? Title { get; set; }

        /// <summary>The label of an item in the view, or null for its title (a name-like property, or its text).</summary>
        [Fluent("LabelBy")]
        public Func<object?, string>? Label { get; set; }

        /// <summary>Whether to show the live view (true), print a line per item (false) or decide from the terminal (null, default).</summary>
        public bool? Live { get; set; }

        /// <summary>The live session's options (inline with the final frame kept, by default).</summary>
        public LiveSessionOptions? Session { get; set; }

        /// <summary>Where a printed line goes when the view is not live, or null for the current terminal.</summary>
        [Fluent("WriteTo")]
        public Action<string>? Print { get; set; }
    }

    /// <summary>The outcome of one item of <c>ConsoleRun.ForEachAsync</c>.</summary>
    /// <typeparam name="TItem">The item type.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    public sealed class RunResult<TItem, TResult> {
        internal RunResult(int index, TItem item, TResult value, Exception? error, TimeSpan duration, bool timedOut, int attempts = 1) {
            Attempts = attempts;
            Index = index;
            Item = item;
            Value = value;
            Error = error;
            Duration = duration;
            TimedOut = timedOut;
        }

        /// <summary>The item's position in the input (0-based).</summary>
        public int Index { get; }

        /// <summary>The item.</summary>
        public TItem Item { get; }

        /// <summary>The result, or the default value when the item failed.</summary>
        public TResult Value { get; }

        /// <summary>The error, or null when the item succeeded.</summary>
        public Exception? Error { get; }

        /// <summary>How long the item took.</summary>
        public TimeSpan Duration { get; }

        /// <summary>Whether the item ran out of time.</summary>
        public bool TimedOut { get; }

        /// <summary>Whether the item succeeded.</summary>
        public bool Succeeded => Error == null;

        /// <summary>How many times the item ran: 1, or more when <see cref="RunOptions.RetryCount"/> retried it.</summary>
        public int Attempts { get; }
    }

    /// <summary>
    /// Shows a run of many items while it happens: the live <see cref="RunView"/> on an interactive terminal, or one line per
    /// finished item (and a summary at the end) in redirected output and CI. Safe to call from any thread.
    /// <c>ConsoleRun.ForEachAsync</c> and Invoke-ConsoleRun use it; other runners can too.
    /// </summary>
    public sealed class RunMonitor : IDisposable {
        private readonly RunOptions _options;
        private readonly LiveSession? _session;
        private readonly object _printGate = new object();
        private readonly IGlyphSet? _glyphs;
        private bool _completed;

        /// <summary>Starts showing a run.</summary>
        /// <param name="total">The number of items.</param>
        /// <param name="options">Options, or null for the defaults.</param>
        public RunMonitor(int total, RunOptions? options = null) {
            _options = options ?? new RunOptions();
            Tracker = new RunTracker(total);
            IsLive = ContinuousIntegration.Provider == ContinuousIntegrationProvider.None && (_options.Live ?? Terminal.GetCurrentProfile().Mode == OutputMode.Interactive);
            if (IsLive) {
                Rows view = new Rows().Add(new RunView(Tracker) { Title = _options.Title, RetryCount = _options.RetryCount }, LayoutSize.Fraction(1, 1))
                    .Add(new ActivityList()).Add(new LogRegion { PreferredHeight = 5 });
                _session = new LiveSession(view, _options.Session ?? new LiveSessionOptions { Mode = LiveMode.Inline, PrintFinalState = true });
                _session.Start();
            } else {
                _glyphs = Terminal.CreateContext(Terminal.GetCurrentProfile()).Glyphs;
                if (!string.IsNullOrEmpty(_options.Title)) {
                    Print(Text.Markup.Strip(_options.Title!));
                }
            }
        }

        /// <summary>The run's state.</summary>
        public RunTracker Tracker { get; }

        /// <summary>Whether the live view is showing.</summary>
        public bool IsLive { get; }

        /// <summary>The live session, or null when the run is printed.</summary>
        public LiveSession? Session => _session;

        /// <summary>The label of an item: <see cref="RunOptions.Label"/>, otherwise its title.</summary>
        /// <param name="item">The item.</param>
        /// <returns>The label.</returns>
        public string LabelOf(object? item) {
            if (_options.Label != null) {
                try {
                    return _options.Label(item) ?? string.Empty;
                } catch (Exception) {
                    // A label that fails must not stop the run: the item's own title stands in.
                }
            }
            return item is string text ? text : item == null ? string.Empty : Values.ValueShaper.Title(item);
        }

        /// <summary>An item started.</summary>
        /// <param name="index">Its position (0-based).</param>
        /// <param name="label">Its label.</param>
        public void Started(int index, string label) => Tracker.Started(index, label);

        /// <summary>An item failed and runs again: it stays running, its cell shows the retry and the summary counts it.</summary>
        /// <param name="index">Its position (0-based).</param>
        /// <param name="label">Its label.</param>
        /// <param name="attempt">The attempt about to start (2 for the first retry).</param>
        /// <param name="message">Why the previous attempt failed.</param>
        public void Retrying(int index, string label, int attempt, string? message = null) {
            Tracker.Retrying(index, label, attempt);
            if (!IsLive) {
                Localization.WidgetLabels labels = Localization.WidgetLabels.Current;
                string retry = Localization.WidgetLabels.Format(labels.RetryAttempt, (attempt - 1).ToString(CultureInfo.InvariantCulture), _options.RetryCount.ToString(CultureInfo.InvariantCulture));
                Print(ItemLine(StatusKind.Warn, label, retry, message));
            }
        }

        /// <summary>An item finished.</summary>
        /// <param name="index">Its position (0-based).</param>
        /// <param name="outcome">Pass, Fail, Warn, Skip, Error, Investigate or NotRun.</param>
        /// <param name="label">Its label.</param>
        /// <param name="duration">How long it took.</param>
        /// <param name="message">The error message of a failed item, or null.</param>
        /// <param name="timedOut">Whether it ran out of time.</param>
        public void Finished(int index, StatusKind outcome, string label, TimeSpan duration, string? message = null, bool timedOut = false) {
            Tracker.Finished(index, outcome, label, message, timedOut);
            if (!IsLive) {
                string line = ItemLine(outcome, label, NumberFormat.Duration(duration), message);
                lock (_printGate) {
                    using (ContinuousIntegration.Provider != ContinuousIntegrationProvider.None && _options.GroupCompletions
                        ? ContinuousIntegration.Group(label, _options.Print) : null) { Print(line); }
                }
            }
        }

        /// <summary>The run ended: items never started count as skipped; the live view keeps its final frame, printed runs end with a summary.</summary>
        public void Complete() {
            if (_completed) {
                return;
            }
            _completed = true;
            Tracker.Complete();
            if (_session != null) {
                _session.Stop();
                _session.Dispose();
                return;
            }
            RunSnapshot snapshot = Tracker.Snapshot();
            Localization.WidgetLabels labels = Localization.WidgetLabels.Current;
            List<string> parts = new List<string> {
                Localization.WidgetLabels.Format(labels.TestsPassedCount, snapshot.Passed.ToString(CultureInfo.InvariantCulture)),
                Localization.WidgetLabels.Format(labels.FailedCount, snapshot.Failed.ToString(CultureInfo.InvariantCulture))
            };
            if (snapshot.Warned > 0) {
                parts.Add(Localization.WidgetLabels.Format(labels.Warnings(snapshot.Warned), snapshot.Warned.ToString(CultureInfo.InvariantCulture)));
            }
            if (snapshot.Skipped > 0) {
                parts.Add(Localization.WidgetLabels.Format(labels.SkippedCount, snapshot.Skipped.ToString(CultureInfo.InvariantCulture)));
            }
            if (snapshot.Retried > 0) {
                parts.Add(Localization.WidgetLabels.Format(labels.RetriedCount, snapshot.Retried.ToString(CultureInfo.InvariantCulture)));
            }
            Print(Localization.WidgetLabels.Format(snapshot.Total == 1 ? labels.OneItem : labels.ManyItems, snapshot.Total.ToString(CultureInfo.InvariantCulture)) + ": " + string.Join(", ", parts.ToArray()) + " (" + NumberFormat.Duration(snapshot.Elapsed) + ")");
        }

        /// <inheritdoc />
        public void Dispose() => Complete();

        private string ItemLine(StatusKind status, string label, string detail, string? message) =>
            Rendering.TextSanitizer.JoinOutput(_glyphs!.StatusSymbol(status), " ", label, " (", detail, ")",
                string.IsNullOrEmpty(message) ? null : ": ", message?.Replace("\r\n", " ").Replace('\n', ' '));

        private void Print(string line) {
            line = Rendering.TextSanitizer.CleanOutput(line);
            lock (_printGate) {
                if (_options.Print != null) {
                    ContinuousIntegration.WriteLog(line, _options.Print);
                } else if (ContinuousIntegration.Provider != ContinuousIntegrationProvider.None) {
                    // Markers and content must reach the same synchronous stdout sink, even inside another live session.
                    ContinuousIntegration.WriteLog(line);
                } else {
                    Terminal.Write(TextBlock.FromMarkup(Text.Markup.Escape(line)));
                }
            }
        }
    }

    /// <summary>Runs work over many items with a live view of the run (the C# side of Invoke-ConsoleRun).</summary>
    public static partial class ConsoleRun {
        /// <summary>
        /// Runs <paramref name="body"/> for every item, at most <see cref="RunOptions.ThrottleLimit"/> at a time, showing the run
        /// (summary line, item cells, running items, failures; one line per item when the output is not interactive). An
        /// item that throws, or runs past <see cref="RunOptions.Timeout"/>, counts as failed and the run goes on; cancelling
        /// stops starting new items, cancels the running ones and counts the rest as skipped.
        /// </summary>
        /// <typeparam name="TItem">The item type.</typeparam>
        /// <typeparam name="TResult">The result type.</typeparam>
        /// <param name="items">The items.</param>
        /// <param name="body">The work for one item; observe the token for timeouts and cancellation.</param>
        /// <param name="options">Options, or null for the defaults.</param>
        /// <param name="cancellationToken">Stops the run.</param>
        /// <returns>One result per item, in input order (items never started are left out).</returns>
        public static async Task<IReadOnlyList<RunResult<TItem, TResult>>> ForEachAsync<TItem, TResult>(IEnumerable<TItem> items, Func<TItem, CancellationToken, Task<TResult>> body, RunOptions? options = null, CancellationToken cancellationToken = default) {
            if (items == null) {
                throw new ArgumentNullException(nameof(items));
            }
            if (body == null) {
                throw new ArgumentNullException(nameof(body));
            }
            RunOptions o = options ?? new RunOptions();
            List<TItem> list = items.ToList();
            if (list.Count == 0) {
                return new List<RunResult<TItem, TResult>>();
            }
            RunResult<TItem, TResult>?[] results = new RunResult<TItem, TResult>?[list.Count];
            using (RunMonitor monitor = new RunMonitor(list.Count, o))
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, monitor.Session?.Cancellation ?? CancellationToken.None))
            using (SemaphoreSlim gate = new SemaphoreSlim(o.ThrottleLimit)) {
                List<Task> running = new List<Task>(list.Count);
                for (int i = 0; i < list.Count; i++) {
                    try {
                        await gate.WaitAsync(linked.Token).ConfigureAwait(false);
                    } catch (OperationCanceledException) {
                        break;
                    }
                    // Cancellation and a released slot can race: acquiring the slot does not establish admission.
                    if (linked.IsCancellationRequested) {
                        gate.Release();
                        break;
                    }
                    int index = i;
                    running.Add(Task.Run(async () => {
                        try {
                            // Work queued before cancellation may not have started on a worker yet.
                            if (linked.IsCancellationRequested) {
                                return;
                            }
                            results[index] = await RunOne(list[index], index, body, o, monitor, linked.Token).ConfigureAwait(false);
                        } finally {
                            gate.Release();
                        }
                    }));
                }
                await Task.WhenAll(running).ConfigureAwait(false);
            }
            return results.Where(result => result != null).Select(result => result!).ToList();
        }

        // Each attempt gets its own timeout; a failed attempt with retries left reports Retrying, waits RetryDelay and runs again.
        private static async Task<RunResult<TItem, TResult>> RunOne<TItem, TResult>(TItem item, int index, Func<TItem, CancellationToken, Task<TResult>> body, RunOptions options, RunMonitor monitor, CancellationToken cancellationToken) {
            string label = monitor.LabelOf(item);
            monitor.Started(index, label);
            DateTime started = DateTime.UtcNow;
            for (int attempt = 1; ; attempt++) {
                using (CancellationTokenSource itemToken = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)) {
                    if (options.Timeout.HasValue) {
                        itemToken.CancelAfter(options.Timeout.Value);
                    }
                    try {
                        TResult value = await body(item, itemToken.Token).ConfigureAwait(false);
                        TimeSpan duration = DateTime.UtcNow - started;
                        monitor.Finished(index, StatusKind.Pass, label, duration);
                        return new RunResult<TItem, TResult>(index, item, value, null, duration, false, attempt);
                    } catch (Exception ex) {
                        TimeSpan duration = DateTime.UtcNow - started;
                        bool timedOut = ex is OperationCanceledException && !cancellationToken.IsCancellationRequested && itemToken.IsCancellationRequested;
                        if (cancellationToken.IsCancellationRequested) {
                            monitor.Finished(index, StatusKind.Skip, label, duration);
                            return new RunResult<TItem, TResult>(index, item, default!, ex as OperationCanceledException ?? new OperationCanceledException("The run was canceled.", ex, cancellationToken), duration, false, attempt);
                        }
                        string message = timedOut ? "timed out after " + NumberFormat.Duration(options.Timeout!.Value) : ex.Message;
                        if (attempt <= options.RetryCount) {
                            monitor.Retrying(index, label, attempt + 1, message);
                            try {
                                cancellationToken.ThrowIfCancellationRequested();
                                if (options.RetryDelay > TimeSpan.Zero) { await Task.Delay(options.RetryDelay, cancellationToken).ConfigureAwait(false); }
                                cancellationToken.ThrowIfCancellationRequested();
                                continue;
                            } catch (OperationCanceledException canceled) {
                                monitor.Finished(index, StatusKind.Skip, label, DateTime.UtcNow - started);
                                return new RunResult<TItem, TResult>(index, item, default!, canceled, DateTime.UtcNow - started, false, attempt);
                            }
                        }
                        monitor.Finished(index, StatusKind.Fail, label, duration, message, timedOut);
                        return new RunResult<TItem, TResult>(index, item, default!, timedOut ? new TimeoutException(message, ex) : ex, duration, timedOut, attempt);
                    }
                }
            }
        }
    }
}
