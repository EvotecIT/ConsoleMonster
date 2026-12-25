using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading;
using ConsoleMonster.Text;

namespace ConsoleMonster.Hosting {
    /// <summary>
    /// Listens to the process's meters and activity sources. The listener callbacks run on the application's threads,
    /// inside its own calls, so they take no lock, format nothing and let no exception out. Everything else (rates,
    /// percentiles, observable instruments, masking) happens in <see cref="Sample"/>.
    /// </summary>
    internal sealed class TelemetryRecorder : IDisposable {
        // Shown traces change at most this often, so there is time to read them.
        private static readonly TimeSpan TracesStay = TimeSpan.FromSeconds(2);

        // Source names are few; a process that makes them up endlessly is matched without the cache.
        private const int MaxCachedSources = 1000;

        private readonly ConsoleTelemetryOptions _options;
        private readonly Func<long> _timestamp;
        private readonly GlobPattern _meterFilter;
        private readonly GlobPattern _instrumentFilter;
        private readonly GlobPattern _sourceFilter;
        private readonly ConcurrentDictionary<string, bool> _sources = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        private readonly object _instrumentGate = new object();
        private readonly object _sampleGate = new object();
        private readonly List<MetricInstrument> _instruments = new List<MetricInstrument>();
        private readonly SeriesBudget _series;
        private readonly int _maxSeries;
        private readonly int _maxTagCombinations;
        private readonly ActivityLog _activities;
        private readonly MetricInstrument? _activityDurations;
        private MeterListener? _meterListener;
        private ActivityListener? _activityListener;
        private TelemetrySnapshot _latest = TelemetrySnapshot.Empty;
        private IReadOnlyList<ActivityTrace> _traces = Array.Empty<ActivityTrace>();
        private long _tracesChosen;
        private long _lastSample;
        private long _lastRotation;
        private int _disposed;

        internal TelemetryRecorder(ConsoleTelemetryOptions options, bool summarizeActivities = false, Func<long>? timestamp = null) {
            _options = options;
            _timestamp = timestamp ?? Stopwatch.GetTimestamp;
            _meterFilter = Pattern(options.Meters);
            _instrumentFilter = Pattern(options.Instruments);
            _sourceFilter = Pattern(options.ActivitySources);
            _maxSeries = Math.Max(1, options.MaxSeries);
            _maxTagCombinations = Math.Max(1, options.MaxTagCombinations);
            _series = new SeriesBudget(_maxSeries);
            _activities = new ActivityLog(Math.Max(1, options.MaxActivities));
            if (summarizeActivities) {
                // The same bounded aggregation, by activity name.
                _activityDurations = new MetricInstrument(string.Empty, "duration", "s", MetricKind.Histogram, false, true, SummaryNames, new SeriesBudget(SummaryNames));
            }
            _lastSample = _lastRotation = _timestamp();
        }

        private const int SummaryNames = 100;

        /// <summary>The latest sample; safe to read from any thread.</summary>
        internal TelemetrySnapshot Latest => Volatile.Read(ref _latest);

        internal void Start() {
            if (_options.ShowMetrics) {
                MeterListener listener = new MeterListener { InstrumentPublished = Publish };
                listener.SetMeasurementEventCallback<byte>(static (_, value, tags, state) => Record(state, value, tags));
                listener.SetMeasurementEventCallback<short>(static (_, value, tags, state) => Record(state, value, tags));
                listener.SetMeasurementEventCallback<int>(static (_, value, tags, state) => Record(state, value, tags));
                listener.SetMeasurementEventCallback<long>(static (_, value, tags, state) => Record(state, value, tags));
                listener.SetMeasurementEventCallback<float>(static (_, value, tags, state) => Record(state, value, tags));
                listener.SetMeasurementEventCallback<double>(static (_, value, tags, state) => Record(state, value, tags));
                listener.SetMeasurementEventCallback<decimal>(static (_, value, tags, state) => Record(state, (double)value, tags));
                _meterListener = listener;
                listener.Start();
            }
            if (_options.ShowActivities) {
                // AllData fills in tags and status without setting the sampled flag, so nothing downstream starts exporting.
                _activityListener = new ActivityListener {
                    ShouldListenTo = source => IsRecorded(source.Name),
                    Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
                    SampleUsingParentId = static (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllData,
                    ActivityStopped = Stopped
                };
                ActivitySource.AddActivityListener(_activityListener);
            }
        }

        private static GlobPattern Pattern(string? text) => new GlobPattern(string.IsNullOrWhiteSpace(text) ? "*" : text!);

        // On the thread that creates the instrument (or on Start, for the ones that exist). The gate is held for a list lookup only.
        private void Publish(Instrument instrument, MeterListener listener) {
            try {
                if (!_meterFilter.IsMatch(instrument.Meter.Name) || !_instrumentFilter.IsMatch(instrument.Name) || !TryDescribe(instrument, out MetricKind kind, out bool addsUp)) {
                    return;
                }
                MetricInstrument? target;
                lock (_instrumentGate) {
                    // A meter created again (one per scope, say) continues the same rows.
                    target = _instruments.Find(existing => existing.Kind == kind && existing.AddsUp == addsUp && existing.IsObservable == instrument.IsObservable
                        && existing.Name == instrument.Name && existing.Meter == instrument.Meter.Name && existing.Unit == instrument.Unit);
                    if (target == null) {
                        if (_instruments.Count >= _maxSeries) {
                            return;
                        }
                        target = new MetricInstrument(instrument.Meter.Name, instrument.Name, instrument.Unit, kind, instrument.IsObservable, addsUp, _maxTagCombinations, _series);
                        _instruments.Add(target);
                    }
                }
                listener.EnableMeasurementEvents(instrument, instrument.IsObservable ? new ObservedInstrument(target) : (object)target);
            } catch (Exception) {
                // The application's instrument works without being shown.
            }
        }

        // Up-down counters are shown as gauges, but their values make a sum.
        private static bool TryDescribe(Instrument instrument, out MetricKind kind, out bool addsUp) {
            kind = MetricKind.Gauge;
            addsUp = true;
            Type type = instrument.GetType();
            if (!type.IsGenericType) {
                return false;
            }
            Type definition = type.GetGenericTypeDefinition();
            if (definition == typeof(Counter<>) || definition == typeof(ObservableCounter<>)) {
                kind = MetricKind.Counter;
            } else if (definition == typeof(Histogram<>)) {
                kind = MetricKind.Histogram;
            } else if (definition == typeof(Gauge<>) || definition == typeof(ObservableGauge<>)) {
                addsUp = false;
            } else if (definition != typeof(UpDownCounter<>) && definition != typeof(ObservableUpDownCounter<>)) {
                return false;
            }
            return true;
        }

        // On the application's thread, inside its Add or Record call.
        private static void Record(object? state, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags) {
            try {
                if (state is MetricInstrument instrument) {
                    instrument.Record(value, tags);
                } else {
                    (state as ObservedInstrument)?.Record(value, tags);
                }
            } catch (Exception) {
                // A tag value whose own GetHashCode or Equals fails must not fail the application's call.
            }
        }

        // On the application's thread, when it stops an activity.
        private void Stopped(Activity activity) {
            try {
                ActivityRecord record = ActivityRecord.From(activity, IsRecorded);
                _activities.Add(record);
                if (_activityDurations != null) {
                    KeyValuePair<string, object?>[] name = { new KeyValuePair<string, object?>("name", record.RawName) };
                    MetricSeries? series = _activityDurations.Record(record.Duration.TotalSeconds, name);
                    if (record.Failed) {
                        // Counted where the run is, also when that is the row for all further names.
                        series?.AddFailure();
                    }
                }
            } catch (Exception) {
                // The activity is not shown.
            }
        }

        private bool IsRecorded(string source) {
            if (_sources.TryGetValue(source, out bool recorded)) {
                return recorded;
            }
            // Activities started without a source have an empty name; no listener hears of those.
            recorded = source.Length > 0 && _sourceFilter.IsMatch(source);
            if (_sources.Count < MaxCachedSources) {
                _sources.TryAdd(source, recorded);
            }
            return recorded;
        }

        /// <summary>
        /// Reads the observable instruments, computes rates and percentiles, and publishes a new <see cref="Latest"/>.
        /// Returns at once when another thread is sampling.
        /// </summary>
        internal void Sample() => TakeSample(final: false, TimeSpan.Zero);

        /// <summary>
        /// The sample nothing follows: one in progress is waited for, since it may have missed the last measurements, and the
        /// traces are chosen anew however short the last ones were shown.
        /// </summary>
        /// <param name="wait">How long to wait for the one in progress, which an observable instrument's callback can hold up.</param>
        internal void SampleLast(TimeSpan wait) => TakeSample(final: true, wait);

        private void TakeSample(bool final, TimeSpan wait) {
            if (!Monitor.TryEnter(_sampleGate, wait)) {
                return;
            }
            try {
                if (Volatile.Read(ref _disposed) != 0) {
                    return;
                }
                MetricInstrument[] instruments;
                lock (_instrumentGate) {
                    instruments = _instruments.ToArray();
                }
                long readAt = _timestamp();
                foreach (MetricInstrument instrument in instruments) {
                    instrument.BeginRound(readAt);
                }
                try {
                    _meterListener?.RecordObservableInstruments();
                } catch (Exception) {
                    // A failing callback of the application; the other instruments were still read.
                }
                long now = _timestamp();
                double seconds = (double)(now - _lastSample) / Stopwatch.Frequency;
                _lastSample = now;
                bool rotate = now - _lastRotation >= HistogramCounts.SlotLength.TotalSeconds * Stopwatch.Frequency;
                if (rotate) {
                    _lastRotation = now;
                }
                List<MetricRow> rows = new List<MetricRow>();
                Distribution? busiest = null;
                foreach (MetricInstrument instrument in instruments) {
                    string name = NameOf(instrument, instruments);
                    long[]? merged = null;
                    foreach (MetricSeries series in instrument.Series(wholeRun: false)) {
                        series.Sample(instrument.Kind, seconds);
                        MetricRow row = Row(instrument, name, series);
                        if (series.Histogram != null) {
                            // Before reading: a value recorded in between is in the new slot and counts next time too.
                            if (rotate) {
                                series.Histogram.Rotate(now);
                            }
                            long[] recent = series.Histogram.Recent(now);
                            Percentiles(row, recent, series);
                            merged = Merge(merged, recent);
                        }
                        rows.Add(row);
                    }
                    if (instrument.LeavesOut(wholeRun: false)) {
                        rows.Add(new MetricRow(name, "other tags", instrument.Kind, null) { IsLeftOut = true });
                    }
                    long total = 0;
                    foreach (long count in merged ?? Array.Empty<long>()) {
                        total += count;
                    }
                    if (total > (busiest?.Total ?? 0)) {
                        busiest = new Distribution(name, instrument.Unit, merged!, total);
                    }
                }
                if (final || _traces.Count == 0 || now - _tracesChosen >= TracesStay.TotalSeconds * Stopwatch.Frequency) {
                    _traces = _activities.Traces(Math.Max(1, _options.ActivityRows), DateTime.UtcNow);
                    _tracesChosen = now;
                    foreach (ActivityTrace trace in _traces) {
                        // No more rows of a trace than this are drawn.
                        for (int i = 0; i < Math.Min(trace.Rows.Count, Math.Max(1, _options.ActivityRows)); i++) {
                            trace.Rows[i].Activity.Format();
                        }
                    }
                }
                Volatile.Write(ref _latest, new TelemetrySnapshot(rows, _options.ShowDistribution ? busiest : null, _traces));
            } catch (Exception) {
                // This runs on a timer, where an exception would end the application. The previous sample stays.
            } finally {
                Monitor.Exit(_sampleGate);
            }
        }

        /// <summary>The metrics of the whole run, with percentiles over all of it rather than the last minute, and the last readings of observable instruments that are gone.</summary>
        internal IReadOnlyList<MetricRow> WholeRun() {
            MetricInstrument[] instruments;
            lock (_instrumentGate) {
                instruments = _instruments.ToArray();
            }
            List<MetricRow> rows = new List<MetricRow>();
            foreach (MetricInstrument instrument in instruments) {
                rows.AddRange(WholeRun(instrument, NameOf(instrument, instruments)));
            }
            return rows;
        }

        /// <summary>How often each activity ran, how often it failed and how long it took, over the whole run.</summary>
        internal IReadOnlyList<KeyValuePair<MetricRow, long>> ActivityTotals() {
            List<KeyValuePair<MetricRow, long>> totals = new List<KeyValuePair<MetricRow, long>>();
            if (_activityDurations == null) {
                return totals;
            }
            foreach (MetricSeries series in _activityDurations.Series(wholeRun: true)) {
                MetricRow row = Row(_activityDurations, series.IsOther ? "other activities" : TelemetryText.Text(series.Tags[0].Value as string), series);
                Percentiles(row, series.Histogram!.All(), series);
                totals.Add(new KeyValuePair<MetricRow, long>(row, series.Failures));
            }
            return totals;
        }

        private static IEnumerable<MetricRow> WholeRun(MetricInstrument instrument, string name) {
            foreach (MetricSeries series in instrument.Series(wholeRun: true)) {
                MetricRow row = Row(instrument, name, series);
                if (series.Histogram != null) {
                    Percentiles(row, series.Histogram.All(), series);
                }
                yield return row;
            }
            if (instrument.LeavesOut(wholeRun: true)) {
                yield return new MetricRow(name, "other tags", instrument.Kind, null) { IsLeftOut = true };
            }
        }

        private static MetricRow Row(MetricInstrument instrument, string name, MetricSeries series) => new MetricRow(name, series.TagText, instrument.Kind, instrument.Unit) {
            Value = instrument.Kind == MetricKind.Histogram ? series.Count : series.Sum,
            Rate = series.Rate,
            History = series.History
        };

        private static void Percentiles(MetricRow row, long[] counts, MetricSeries series) {
            row.P50 = HistogramBuckets.Percentile(counts, 0.50, series.Minimum, series.Maximum);
            row.P95 = HistogramBuckets.Percentile(counts, 0.95, series.Minimum, series.Maximum);
            row.P99 = HistogramBuckets.Percentile(counts, 0.99, series.Minimum, series.Maximum);
        }

        private static long[] Merge(long[]? into, long[] counts) {
            if (into == null) {
                return (long[])counts.Clone();
            }
            for (int i = 0; i < into.Length; i++) {
                into[i] += counts[i];
            }
            return into;
        }

        // The instrument's name, behind its meter's where two meters use the same one.
        private static string NameOf(MetricInstrument instrument, MetricInstrument[] all) {
            foreach (MetricInstrument other in all) {
                if (other.Name == instrument.Name && other.Meter != instrument.Meter) {
                    return instrument.ShownName(true);
                }
            }
            return instrument.ShownName(false);
        }

        public void Dispose() {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) {
                return;
            }
            _activityListener?.Dispose();
            _meterListener?.Dispose();
        }
    }
}
