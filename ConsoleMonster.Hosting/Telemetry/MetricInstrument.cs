using System;
using System.Collections.Generic;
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
        private readonly bool _startsAtZero;
        private MetricSeries? _other;
        private int _round;
        private int _leftOutIn = -1;

        internal MetricInstrument(string meter, string name, string? unit, MetricKind kind, bool observable, bool sets, int maxTagCombinations, SeriesBudget sharedBudget) {
            Meter = meter;
            Name = name;
            Unit = unit;
            Kind = kind;
            IsObservable = observable;
            _additive = !sets;
            _startsAtZero = !observable;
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

        /// <summary>Whether the values come from callbacks, read once per sample.</summary>
        internal bool IsObservable { get; }

        /// <summary>Whether tag combinations of a value that cannot be added up were left out (in the last sample, for an observable instrument).</summary>
        internal bool LeavesOut => IsObservable ? Volatile.Read(ref _leftOutIn) == _round : Volatile.Read(ref _leftOutIn) >= 0;

        private string? _shownName;
        private string? _shownFullName;

        /// <summary>The name to show, with the meter's in front when asked for.</summary>
        internal string ShownName(bool withMeter) => withMeter
            ? _shownFullName ?? (_shownFullName = TelemetryText.Text(Meter + "/" + Name))
            : _shownName ?? (_shownName = TelemetryText.Text(Name));

        /// <summary>Starts a round of readings; series an observable instrument no longer reports are not shown.</summary>
        internal void BeginRound() => Interlocked.Increment(ref _round);

        internal void Record(double value, ReadOnlySpan<KeyValuePair<string, object?>> tags) {
            if (double.IsNaN(value) || double.IsInfinity(value)) {
                return;
            }
            MetricSeries? series = Find(tags);
            if (series == null) {
                Volatile.Write(ref _leftOutIn, Volatile.Read(ref _round));
            } else if (_additive) {
                series.Add(value);
            } else {
                series.Set(value, Volatile.Read(ref _round));
            }
        }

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
            MetricSeries added = new MetricSeries(Kind, TagSet.Copy(tags), hash, false, _startsAtZero);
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
            MetricSeries created = new MetricSeries(Kind, Array.Empty<KeyValuePair<string, object?>>(), 0, true, _startsAtZero);
            return Interlocked.CompareExchange(ref _other, created, null) ?? created;
        }

        /// <summary>The series to show, "other tags" last.</summary>
        internal List<MetricSeries> Series() {
            List<MetricSeries> result = new List<MetricSeries>();
            for (int i = 0; i < _table.Length; i++) {
                for (MetricSeries? series = Volatile.Read(ref _table[i]); series != null; series = series.Next) {
                    if (!IsObservable || series.ObservedIn(_round)) {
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
}
