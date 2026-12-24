using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace ConsoleMonster.Hosting {
    /// <summary>How an instrument's measurements add up.</summary>
    internal enum MetricKind {
        /// <summary>A total that grows; shown with its rate.</summary>
        Counter,

        /// <summary>A current value.</summary>
        Gauge,

        /// <summary>A distribution, shown as percentiles.</summary>
        Histogram
    }

    /// <summary>One instrument with one tag combination. Recording is lock-free; sampling runs on one thread at a time.</summary>
    internal sealed class MetricSeries {
        /// <summary>How many samples the trend keeps.</summary>
        internal const int HistoryLength = 60;

        private readonly Queue<double> _history = new Queue<double>(HistoryLength);
        private readonly HistogramCounts? _histogram;
        private long _sum;
        private long _count;
        private long _failures;
        private long _minimum = BitConverter.DoubleToInt64Bits(double.PositiveInfinity);
        private long _maximum = BitConverter.DoubleToInt64Bits(double.NegativeInfinity);
        private int _observedIn = -1;
        private double _sampledSum = double.NaN;
        private long _sampledCount;
        private long? _sampledAt;
        private string? _tagText;

        internal MetricSeries(MetricKind kind, KeyValuePair<string, object?>[] tags, int hash, bool isOther, bool startsAtZero) {
            Tags = tags;
            Hash = hash;
            IsOther = isOther;
            _histogram = kind == MetricKind.Histogram ? new HistogramCounts() : null;
            // The first reading of an observable counter is where the application already was, not a jump from zero.
            _sampledSum = startsAtZero ? 0 : double.NaN;
        }

        internal KeyValuePair<string, object?>[] Tags { get; }

        internal int Hash { get; }

        /// <summary>Whether it stands for every tag combination past the limit.</summary>
        internal bool IsOther { get; }

        /// <summary>The next series in the same hash bucket; set before the series is published.</summary>
        internal MetricSeries? Next { get; set; }

        internal double Sum => BitConverter.Int64BitsToDouble(Interlocked.Read(ref _sum));

        internal long Count => Interlocked.Read(ref _count);

        /// <summary>How many of the measurements belong to something that failed.</summary>
        internal long Failures => Interlocked.Read(ref _failures);

        internal double Minimum => BitConverter.Int64BitsToDouble(Interlocked.Read(ref _minimum));

        internal double Maximum => BitConverter.Int64BitsToDouble(Interlocked.Read(ref _maximum));

        internal double Rate { get; private set; }

        internal HistogramCounts? Histogram => _histogram;

        /// <summary>The tags as text with secrets masked; made once, on the sampling thread.</summary>
        internal string TagText => _tagText ?? (_tagText = IsOther ? "other tags" : TelemetryText.Tags(Tags));

        internal double[] History => _history.ToArray();

        internal void Add(double value) {
            Accumulate(ref _sum, value);
            Interlocked.Increment(ref _count);
            if (_histogram != null) {
                Lower(ref _minimum, value);
                Raise(ref _maximum, value);
                _histogram.Record(value);
            }
        }

        internal void AddFailure() => Interlocked.Increment(ref _failures);

        internal void Set(double value) {
            Interlocked.Exchange(ref _sum, BitConverter.DoubleToInt64Bits(value));
            Interlocked.Increment(ref _count);
        }

        /// <summary>A level read from a callback. Where levels add up, those of several instruments in one round do.</summary>
        internal void Observe(double value, bool addsUp, int round) {
            Set(addsUp && ObservedIn(round) ? Sum + value : value);
            Volatile.Write(ref _observedIn, round);
        }

        /// <summary>A total read from a callback. Every instrument adds what its own total grew by, so several do not overwrite each other and a disposed one's share stays.</summary>
        /// <param name="value">The total the instrument reports.</param>
        /// <param name="previous">What it reported before, or null the first time.</param>
        /// <param name="round">The round of readings.</param>
        internal void ObserveTotal(double value, double? previous, int round) {
            if (previous == null) {
                // Where the instrument already was, not a jump; a new series has no sample to compare with anyway.
                _sampledSum += value;
            }
            Set(Sum + value - (previous ?? 0));
            Volatile.Write(ref _observedIn, round);
        }

        /// <summary>Whether an observable instrument reported this series in the given round of readings.</summary>
        internal bool ObservedIn(int round) => Volatile.Read(ref _observedIn) == round;

        /// <summary>Computes the rate and the trend since this series was last sampled, which is longer ago when an observable instrument left it out for a while.</summary>
        internal void Sample(MetricKind kind, long now, long lastSample) {
            double seconds = (double)(now - (_sampledAt ?? lastSample)) / Stopwatch.Frequency;
            _sampledAt = now;
            double sum = Sum;
            long count = Count;
            switch (kind) {
                case MetricKind.Counter:
                    Rate = double.IsNaN(_sampledSum) || seconds <= 0 ? 0 : Math.Max(0, (sum - _sampledSum) / seconds);
                    Keep(Rate);
                    break;
                case MetricKind.Gauge:
                    Keep(sum);
                    break;
                default:
                    long added = count - _sampledCount;
                    Rate = seconds <= 0 ? 0 : added / seconds;
                    // The trend of a distribution is the average of each interval.
                    Keep(added > 0 ? (sum - (double.IsNaN(_sampledSum) ? 0 : _sampledSum)) / added : 0);
                    break;
            }
            _sampledSum = sum;
            _sampledCount = count;
        }

        private void Keep(double value) {
            if (_history.Count == HistoryLength) {
                _history.Dequeue();
            }
            _history.Enqueue(value);
        }

        private static void Accumulate(ref long target, double value) {
            long seen = Interlocked.Read(ref target);
            while (true) {
                long next = BitConverter.DoubleToInt64Bits(BitConverter.Int64BitsToDouble(seen) + value);
                long found = Interlocked.CompareExchange(ref target, next, seen);
                if (found == seen) {
                    return;
                }
                seen = found;
            }
        }

        private static void Lower(ref long target, double value) {
            long seen = Interlocked.Read(ref target);
            while (value < BitConverter.Int64BitsToDouble(seen)) {
                long found = Interlocked.CompareExchange(ref target, BitConverter.DoubleToInt64Bits(value), seen);
                if (found == seen) {
                    return;
                }
                seen = found;
            }
        }

        private static void Raise(ref long target, double value) {
            long seen = Interlocked.Read(ref target);
            while (value > BitConverter.Int64BitsToDouble(seen)) {
                long found = Interlocked.CompareExchange(ref target, BitConverter.DoubleToInt64Bits(value), seen);
                if (found == seen) {
                    return;
                }
                seen = found;
            }
        }
    }
}
