using System;
using System.Collections.Generic;

namespace ConsoleMonster.Hosting {
    /// <summary>One metric series as the views draw it.</summary>
    internal sealed class MetricRow {
        internal MetricRow(string name, string tags, MetricKind kind, string? unit) {
            Name = name;
            Tags = tags;
            Kind = kind;
            Unit = unit;
        }

        internal string Name { get; }

        internal string Tags { get; }

        internal MetricKind Kind { get; }

        internal string? Unit { get; }

        /// <summary>Whether the row only says that tag combinations were left out.</summary>
        internal bool IsLeftOut { get; set; }

        /// <summary>The total, the current value, or how many values a histogram counted.</summary>
        internal double Value { get; set; }

        /// <summary>Per second, for counters and histograms.</summary>
        internal double Rate { get; set; }

        internal double P50 { get; set; } = double.NaN;

        internal double P95 { get; set; } = double.NaN;

        internal double P99 { get; set; } = double.NaN;

        internal double[] History { get; set; } = Array.Empty<double>();
    }

    /// <summary>The distribution of one histogram instrument over the last minute.</summary>
    internal sealed class Distribution {
        internal Distribution(string name, string? unit, long[] counts, long total) {
            Name = name;
            Unit = unit;
            Counts = counts;
            Total = total;
        }

        internal string Name { get; }

        internal string? Unit { get; }

        /// <summary>Counts by <see cref="HistogramBuckets"/> bucket.</summary>
        internal long[] Counts { get; }

        internal long Total { get; }
    }

    /// <summary>What the views draw: made once per sample and never changed, so rendering does not touch what is being recorded.</summary>
    internal sealed class TelemetrySnapshot {
        internal static readonly TelemetrySnapshot Empty = new TelemetrySnapshot(Array.Empty<MetricRow>(), null, Array.Empty<ActivityTrace>());

        internal TelemetrySnapshot(IReadOnlyList<MetricRow> metrics, Distribution? distribution, IReadOnlyList<ActivityTrace> traces) {
            Metrics = metrics;
            Distribution = distribution;
            Traces = traces;
        }

        internal IReadOnlyList<MetricRow> Metrics { get; }

        internal Distribution? Distribution { get; }

        internal IReadOnlyList<ActivityTrace> Traces { get; }
    }
}
