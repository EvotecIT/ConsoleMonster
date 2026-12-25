using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Hosting {
    /// <summary>
    /// The metrics as aligned columns: name and tags, value, rate, p50/p95/p99 of the last minute for histograms and a
    /// trend. Narrow terminals drop the trend first, then the rate, then p50 and p99.
    /// </summary>
    internal sealed class MetricsView : IWidget {
        private const int Gap = 2;
        private const int MinimumTrend = 8;
        private const int MaximumTrend = 30;

        private readonly Func<TelemetrySnapshot> _latest;
        private readonly int _maximumRows;
        private int _rows = 1;

        internal MetricsView(Func<TelemetrySnapshot> latest, int maximumRows) {
            _latest = latest;
            _maximumRows = Math.Max(1, maximumRows);
        }

        public Size Measure(Constraints constraints, RenderContext context) {
            int count = _latest().Metrics.Count;
            // It never shrinks, so rows that come and go do not move everything below.
            _rows = Math.Max(_rows, count == 0 ? 1 : Math.Min(count, _maximumRows) + 1);
            return new Size(constraints.MaxWidth, constraints.IsHeightUnbounded ? _rows : Math.Min(_rows, constraints.MaxHeight));
        }

        public void Render(Region region, RenderContext context) {
            IReadOnlyList<MetricRow> rows = _latest().Metrics;
            Style muted = context.Style(ThemeToken.Muted);
            if (rows.Count == 0) {
                region.Write(0, 0, "No measurements yet.", muted);
                return;
            }
            List<Column> columns = Columns(rows);
            int nameWidth = 0;
            foreach (MetricRow row in rows) {
                nameWidth = Math.Max(nameWidth, DisplayWidth.Measure(row.Name) + (row.Tags.Length > 0 ? 1 + DisplayWidth.Measure(row.Tags) : 0));
            }
            // Rows are told apart by their tags, so columns leave before the names are cut this short.
            int smallestName = Math.Min(nameWidth, 28);
            foreach (string expendable in new[] { "rate", "p50", "p99" }) {
                if (smallestName + Used(columns) > region.Width) {
                    columns.RemoveAll(column => column.Header == expendable);
                }
            }
            int room = region.Width - Used(columns);
            nameWidth = Math.Max(1, Math.Min(nameWidth, room));
            if (nameWidth > 24 && room - nameWidth < Gap + MinimumTrend) {
                // Long tags give way to the trend.
                nameWidth = Math.Max(24, room - Gap - MinimumTrend);
            }
            int trend = Math.Min(MaximumTrend, room - nameWidth - Gap);
            int x = nameWidth;
            foreach (Column column in columns) {
                x += Gap;
                region.Write(x + column.Width - column.Header.Length, 0, column.Header, muted);
                x += column.Width;
            }
            bool showTrend = trend >= MinimumTrend;
            if (showTrend) {
                region.Write(x + Gap, 0, "trend", muted);
            }
            int available = region.Height - 1;
            int shown = rows.Count > available ? Math.Max(0, available - 1) : rows.Count;
            for (int i = 0; i < shown; i++) {
                MetricRow row = rows[i];
                int y = i + 1;
                StyledLine name = new StyledLine(new[] {
                    new TextSpan(row.Name, context.Style(ThemeToken.Text)),
                    new TextSpan(row.Tags.Length > 0 ? " " + row.Tags : string.Empty, muted)
                });
                region.Write(0, y, TextWrapper.Truncate(name, nameWidth, context.Ellipsis));
                x = nameWidth + Gap;
                if (row.IsLeftOut) {
                    region.Write(x, y, "not shown", muted);
                    continue;
                }
                foreach (Column column in columns) {
                    string text = column.Text(row);
                    region.Write(x + column.Width - DisplayWidth.Measure(text), y, text, context.Style(column.Role));
                    x += column.Width + Gap;
                }
                if (showTrend) {
                    Sparkline sparkline = new Sparkline { ShowLatest = false, Role = row.Kind == MetricKind.Histogram ? ThemeToken.Info : ThemeToken.Accent };
                    foreach (double value in row.History) {
                        sparkline.Add(value);
                    }
                    sparkline.Render(region.Sub(x, y, trend, 1), context);
                }
            }
            if (shown < rows.Count && available > 0) {
                region.Write(0, shown + 1, Localization.WidgetLabels.Format(context.Labels.MoreCount, (rows.Count - shown).ToString("N0", context.Culture)), muted);
            }
        }

        private static int Used(List<Column> columns) {
            int width = 0;
            foreach (Column column in columns) {
                width += Gap + column.Width;
            }
            return width;
        }

        private static List<Column> Columns(IReadOnlyList<MetricRow> rows) {
            List<Column> columns = new List<Column> {
                new Column("value", ThemeToken.Strong, row => row.Kind == MetricKind.Histogram ? "n " + NumberFormat.Grouped(row.Value) : TelemetryText.Number(row.Value, row.Unit)),
                new Column("rate", ThemeToken.Muted, row => row.Kind == MetricKind.Gauge ? string.Empty : TelemetryText.Rate(row.Rate)),
                new Column("p50", ThemeToken.Text, row => Percentile(row, row.P50)),
                new Column("p95", ThemeToken.Text, row => Percentile(row, row.P95)),
                new Column("p99", ThemeToken.Text, row => Percentile(row, row.P99))
            };
            foreach (Column column in columns) {
                foreach (MetricRow row in rows) {
                    if (!row.IsLeftOut) {
                        column.Width = Math.Max(column.Width, DisplayWidth.Measure(column.Text(row)));
                    }
                }
                column.Width = column.Width == 0 ? 0 : Math.Max(column.Width, column.Header.Length);
            }
            columns.RemoveAll(column => column.Width == 0);
            return columns;
        }

        private static string Percentile(MetricRow row, double value) =>
            row.Kind != MetricKind.Histogram ? string.Empty : TelemetryText.Number(value, row.Unit);

        private sealed class Column {
            internal Column(string header, ThemeToken role, Func<MetricRow, string> text) {
                Header = header;
                Role = role;
                Text = text;
            }

            internal string Header { get; }

            internal ThemeToken Role { get; }

            internal Func<MetricRow, string> Text { get; }

            internal int Width { get; set; }
        }
    }
}
