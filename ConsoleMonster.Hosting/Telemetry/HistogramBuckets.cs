using System;
using System.Diagnostics;
using System.Threading;

namespace ConsoleMonster.Hosting {
    /// <summary>
    /// Counts positive values in buckets that each span an eighth of a power of two, so a percentile is within one bucket
    /// (at most 12.5%) of the true value, in fixed memory. Values from 2^-30 (a nanosecond, in seconds) to 2^43 have their own buckets;
    /// zero and negative values share the first one. Recording is one interlocked increment.
    /// </summary>
    internal static class HistogramBuckets {
        private const int SubBuckets = 8;
        private const int LowestExponent = -30;
        private const int Octaves = 73;

        internal const int Count = Octaves * SubBuckets + 1;

        /// <summary>The bucket of a finite value.</summary>
        internal static int IndexOf(double value) {
            if (value <= 0) {
                return 0;
            }
            long bits = BitConverter.DoubleToInt64Bits(value);
            int exponent = (int)((bits >> 52) & 0x7FF) - 1023;
            if (exponent < LowestExponent) {
                return 1;
            }
            if (exponent >= LowestExponent + Octaves) {
                return Count - 1;
            }
            // The top three bits of the mantissa split the power of two into eight equal parts.
            return 1 + (exponent - LowestExponent) * SubBuckets + (int)((bits >> 49) & 0x7);
        }

        /// <summary>The lowest value of a bucket; <c>LowerEdge(i + 1)</c> is where it ends.</summary>
        internal static double LowerEdge(int index) {
            if (index <= 0) {
                return 0;
            }
            int position = index - 1;
            return Math.Pow(2, LowestExponent + position / SubBuckets) * (1 + (double)(position % SubBuckets) / SubBuckets);
        }

        /// <summary>The value a share (0 to 1) of the counted values does not exceed, interpolated within its bucket.</summary>
        /// <param name="counts">The bucket counts.</param>
        /// <param name="share">The share, for example 0.95.</param>
        /// <param name="minimum">The smallest value recorded; the result is never below it.</param>
        /// <param name="maximum">The largest value recorded; the result is never above it.</param>
        /// <returns>The percentile, or NaN when nothing was counted.</returns>
        internal static double Percentile(long[] counts, double share, double minimum, double maximum) {
            long total = 0;
            foreach (long count in counts) {
                total += count;
            }
            if (total == 0) {
                return double.NaN;
            }
            double rank = Math.Max(1, share * total);
            long before = 0;
            for (int i = 0; i < counts.Length; i++) {
                if (counts[i] == 0) {
                    continue;
                }
                if (before + counts[i] >= rank) {
                    double low = LowerEdge(i);
                    double value = i == 0 ? minimum : low + (LowerEdge(i + 1) - low) * ((rank - before) / counts[i]);
                    return Math.Max(minimum, Math.Min(maximum, value));
                }
                before += counts[i];
            }
            return maximum;
        }
    }

    /// <summary>
    /// A histogram series: the whole run plus the last minute in slots, so percentiles follow what
    /// happens now. The sampler moves on to the next slot, at most once per sample and every ten seconds, so what was recorded
    /// since the sample before is always counted, however long ago that was.
    /// </summary>
    internal sealed class HistogramCounts {
        // Six full ones and the current one.
        private const int Slots = 7;
        internal static readonly TimeSpan SlotLength = TimeSpan.FromSeconds(10);
        private static readonly long Minute = 60 * Stopwatch.Frequency;

        private readonly long[] _all = new long[HistogramBuckets.Count];
        private readonly int[][] _slots = new int[Slots][];
        private readonly long[] _ended = new long[Slots];
        private int _slot;

        internal HistogramCounts() {
            for (int i = 0; i < Slots; i++) {
                _slots[i] = new int[HistogramBuckets.Count];
            }
        }

        internal void Record(double value) {
            int bucket = HistogramBuckets.IndexOf(value);
            Interlocked.Increment(ref _all[bucket]);
            Interlocked.Increment(ref _slots[Volatile.Read(ref _slot)][bucket]);
        }

        /// <summary>Starts the next slot, dropping the oldest. A recorder that read the old slot just before still counts there, which is a minute of history either way.</summary>
        internal void Rotate(long now) {
            _ended[_slot] = now;
            int next = (_slot + 1) % Slots;
            Array.Clear(_slots[next], 0, _slots[next].Length);
            Volatile.Write(ref _slot, next);
        }

        internal long[] All() {
            long[] counts = new long[_all.Length];
            for (int i = 0; i < counts.Length; i++) {
                counts[i] = Interlocked.Read(ref _all[i]);
            }
            return counts;
        }

        /// <summary>The counts of the current slot and of those that ended within the last minute.</summary>
        internal long[] Recent(long now) {
            long[] counts = new long[HistogramBuckets.Count];
            for (int slot = 0; slot < Slots; slot++) {
                if (slot != _slot && now - _ended[slot] >= Minute) {
                    continue;
                }
                for (int i = 0; i < counts.Length; i++) {
                    counts[i] += Volatile.Read(ref _slots[slot][i]);
                }
            }
            return counts;
        }
    }
}
