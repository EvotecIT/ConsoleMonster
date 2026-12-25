using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace ConsoleMonster.Hosting {
    /// <summary>How many series may still be added, shared by all instruments.</summary>
    internal sealed class SeriesBudget {
        private int _left;

        internal SeriesBudget(int limit) {
            _left = limit;
        }

        internal bool TryTake() {
            if (Interlocked.Decrement(ref _left) >= 0) {
                return true;
            }
            Interlocked.Increment(ref _left);
            return false;
        }

        internal void Return() => Interlocked.Increment(ref _left);
    }

    /// <summary>
    /// An instrument's series by tag combination: a fixed hash table whose chains only grow at the front, so recording
    /// never takes a lock. Past the limit, additive measurements go to one series for all other tags.
    /// </summary>
    internal sealed class MetricInstrument {
        private readonly MetricSeries?[] _table;
        private readonly SeriesBudget _instrumentBudget;
        private readonly SeriesBudget _sharedBudget;
        private readonly bool _additive;
        private MetricSeries? _other;
        private int _round;
        private int _leftOutIn = -1;

        internal MetricInstrument(string meter, string name, string? unit, MetricKind kind, bool observable, bool addsUp, int maxTagCombinations, SeriesBudget sharedBudget) {
            Meter = meter;
            Name = name;
            Unit = unit;
            Kind = kind;
            IsObservable = observable;
            AddsUp = addsUp;
            // Observable instruments report their value; the others report what to add to it.
            _additive = addsUp && !observable;
            _instrumentBudget = new SeriesBudget(maxTagCombinations);
            _sharedBudget = sharedBudget;
            int size = 8;
            while (size < maxTagCombinations * 2 && size < 1 << 16) {
                size *= 2;
            }
            _table = new MetricSeries?[size];
        }

        internal string Meter { get; }

        internal string Name { get; }

        internal string? Unit { get; }

        internal MetricKind Kind { get; }

        /// <summary>Whether values make a sum, which those of a gauge do not.</summary>
        internal bool AddsUp { get; }

        /// <summary>Whether the values come from callbacks, read once per sample.</summary>
        internal bool IsObservable { get; }

        /// <summary>Whether tag combinations of a value that cannot be added up were left out: ever, or in the last round of an observable instrument.</summary>
        internal bool LeavesOut(bool wholeRun) => IsObservable && !wholeRun ? Volatile.Read(ref _leftOutIn) == _round : Volatile.Read(ref _leftOutIn) >= 0;

        private string? _shownName;
        private string? _shownFullName;

        /// <summary>The name to show, with the meter's in front when asked for.</summary>
        internal string ShownName(bool withMeter) => withMeter
            ? _shownFullName ?? (_shownFullName = TelemetryText.Text(Meter + "/" + Name))
            : _shownName ?? (_shownName = TelemetryText.Text(Name));

        /// <summary>Starts a round of readings; series an observable instrument no longer reports are not shown.</summary>
        internal void BeginRound(long now) {
            RoundStarted = now;
            Interlocked.Increment(ref _round);
        }

        /// <summary>The timestamp of the round; for the sampling thread.</summary>
        internal long RoundStarted { get; private set; }

        /// <summary>Records a measurement and returns the series it went to, if any.</summary>
        internal MetricSeries? Record(double value, ReadOnlySpan<KeyValuePair<string, object?>> tags) {
            MetricSeries? series = SeriesFor(value, tags);
            if (_additive) {
                series?.Add(value);
            } else {
                series?.Set(value);
            }
            return series;
        }

        /// <summary>The series a measurement belongs to, or null when it cannot be recorded.</summary>
        internal MetricSeries? SeriesFor(double value, ReadOnlySpan<KeyValuePair<string, object?>> tags) {
            if (double.IsNaN(value) || double.IsInfinity(value)) {
                return null;
            }
            MetricSeries? series = Find(tags);
            if (series == null) {
                Volatile.Write(ref _leftOutIn, Volatile.Read(ref _round));
            }
            return series;
        }

        internal int Round => Volatile.Read(ref _round);

        // The series of these tags, the one for other tags, or null when the value cannot be added to others.
        private MetricSeries? Find(ReadOnlySpan<KeyValuePair<string, object?>> tags) {
            if (!TagSet.Fits(tags)) {
                return Other();
            }
            int hash = TagSet.Hash(tags);
            ref MetricSeries? head = ref _table[hash & (_table.Length - 1)];
            MetricSeries? first = Volatile.Read(ref head);
            MetricSeries? match = Search(first, null, hash, tags);
            if (match != null) {
                return match;
            }
            if (!_instrumentBudget.TryTake()) {
                // Two threads bringing the same last combination can land here once each; the measurement still counts.
                return Other();
            }
            if (!_sharedBudget.TryTake()) {
                _instrumentBudget.Return();
                return Other();
            }
            MetricSeries added = new MetricSeries(Kind, TagSet.Copy(tags), hash, false);
            while (true) {
                added.Next = first;
                MetricSeries? found = Interlocked.CompareExchange(ref head, added, first);
                if (ReferenceEquals(found, first)) {
                    return added;
                }
                // Another thread was first: look only at what it added.
                match = Search(found, first, hash, tags);
                if (match != null) {
                    _instrumentBudget.Return();
                    _sharedBudget.Return();
                    return match;
                }
                first = found;
            }
        }

        private static MetricSeries? Search(MetricSeries? from, MetricSeries? until, int hash, ReadOnlySpan<KeyValuePair<string, object?>> tags) {
            for (MetricSeries? series = from; series != null && !ReferenceEquals(series, until); series = series.Next) {
                if (series.Hash == hash && TagSet.Same(series.Tags, tags)) {
                    return series;
                }
            }
            return null;
        }

        private MetricSeries? Other() {
            if (!_additive) {
                return null;
            }
            MetricSeries? other = Volatile.Read(ref _other);
            if (other != null) {
                return other;
            }
            MetricSeries created = new MetricSeries(Kind, Array.Empty<KeyValuePair<string, object?>>(), 0, true);
            return Interlocked.CompareExchange(ref _other, created, null) ?? created;
        }

        /// <summary>The series to show, "other tags" last: all of the run, or without those an observable instrument no longer reports.</summary>
        internal List<MetricSeries> Series(bool wholeRun) {
            List<MetricSeries> result = new List<MetricSeries>();
            for (int i = 0; i < _table.Length; i++) {
                for (MetricSeries? series = Volatile.Read(ref _table[i]); series != null; series = series.Next) {
                    if (wholeRun || !IsObservable || series.ObservedIn(_round)) {
                        result.Add(series);
                    }
                }
            }
            result.Sort((a, b) => string.CompareOrdinal(a.TagText, b.TagText));
            MetricSeries? other = Volatile.Read(ref _other);
            if (other != null) {
                result.Add(other);
            }
            return result;
        }
    }

    /// <summary>
    /// One observable instrument of the application. Several can share a <see cref="MetricInstrument"/>, for example when each
    /// scope creates its own meter. Read on the sampling thread only; it goes when the application disposes the instrument.
    /// </summary>
    internal sealed class ObservedInstrument {
        private readonly MetricInstrument _target;
        private readonly Dictionary<MetricSeries, KeyValuePair<long, double>>? _totals;

        internal ObservedInstrument(MetricInstrument target) {
            _target = target;
            _totals = target.Kind == MetricKind.Counter ? new Dictionary<MetricSeries, KeyValuePair<long, double>>() : null;
        }

        internal void Record(double value, ReadOnlySpan<KeyValuePair<string, object?>> tags) {
            MetricSeries? series = _target.SeriesFor(value, tags);
            if (series == null) {
                return;
            }
            if (_totals == null) {
                series.Observe(value, _target.AddsUp, _target.Round);
                return;
            }
            bool known = _totals.TryGetValue(series, out KeyValuePair<long, double> last);
            double seconds = (double)(_target.RoundStarted - last.Key) / Stopwatch.Frequency;
            series.ObserveTotal(value, known ? last.Value : (double?)null, seconds, _target.Round);
            _totals[series] = new KeyValuePair<long, double>(_target.RoundStarted, value);
        }
    }
}
