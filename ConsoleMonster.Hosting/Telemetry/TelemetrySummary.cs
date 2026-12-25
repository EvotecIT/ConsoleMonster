using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Hosting {
    /// <summary>The whole run as plain lines, for output that is not an interactive terminal.</summary>
    internal static class TelemetrySummary {
        internal static string Text(IReadOnlyList<MetricRow> metrics, IReadOnlyList<KeyValuePair<MetricRow, long>> activities) {
            StringBuilder text = new StringBuilder();
            List<string[]> lines = new List<string[]>();
            foreach (MetricRow row in metrics) {
                lines.Add(new[] {
                    row.Tags.Length > 0 ? row.Name + " " + row.Tags : row.Name,
                    row.IsLeftOut ? "not shown" : row.Kind == MetricKind.Histogram ? Distribution(row, "values") : TelemetryText.Number(row.Value, row.Unit)
                });
            }
            Section(text, "Metrics", lines);
            lines.Clear();
            foreach (KeyValuePair<MetricRow, long> total in activities) {
                lines.Add(new[] {
                    total.Key.Name,
                    Distribution(total.Key, "runs") + (total.Value > 0 ? ", " + NumberFormat.Grouped(total.Value) + " failed" : string.Empty)
                });
            }
            Section(text, "Activities", lines);
            return text.ToString().TrimEnd('\n');
        }

        private static string Distribution(MetricRow row, string noun) {
            string count = NumberFormat.Grouped(row.Value) + " " + (row.Value == 1 ? noun.TrimEnd('s') : noun);
            return row.Value <= 0 ? count : count + ", p50 " + TelemetryText.Number(row.P50, row.Unit) + ", p95 " + TelemetryText.Number(row.P95, row.Unit) + ", p99 " + TelemetryText.Number(row.P99, row.Unit);
        }

        private static void Section(StringBuilder text, string title, List<string[]> lines) {
            if (lines.Count == 0) {
                return;
            }
            int width = 0;
            foreach (string[] line in lines) {
                width = Math.Max(width, DisplayWidth.Measure(line[0]));
            }
            text.Append(title).Append('\n');
            foreach (string[] line in lines) {
                text.Append("  ").Append(line[0]).Append(' ', width - DisplayWidth.Measure(line[0]) + 2).Append(line[1]).Append('\n');
            }
        }
    }
}
