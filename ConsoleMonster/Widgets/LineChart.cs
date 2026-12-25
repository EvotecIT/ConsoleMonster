using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    /// <summary>
    /// A line or scatter chart. With colour, the canvas uses braille (2x4 dots per cell) on Full, half blocks on Basic
    /// and characters on Ascii. Without colour, ASCII marks identify each series in the plot and legend.
    /// A y axis with min/max labels sits on the left, a legend below when there are several series or a semantic status to identify.
    /// Live operation: <c>add</c> (Key = series, Value).
    /// </summary>
    public sealed class LineChart : LiveWidget {
        private readonly List<ChartSeries> _series = new List<ChartSeries>();
        private const string SeriesMarks = "*+ox#%@&ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnpqrstuvwyz0123456789";

        private static string SeriesMark(int index) => SeriesMarks[index % SeriesMarks.Length].ToString();

        /// <summary>Creates a chart.</summary>
        /// <param name="widgetId">The live name (default <c>chart</c>).</param>
        public LineChart(string widgetId = "chart") : base(widgetId) {
        }

        /// <summary>The series.</summary>
        public IReadOnlyList<ChartSeries> Series => _series;

        /// <summary>Rows for the plot including the x axis (default 8).</summary>
        public int Height { get; set; } = 8;

        /// <summary>Whether points are joined by lines (default) or drawn as a scatter.</summary>
        public bool Scatter { get; set; }

        /// <summary>How many values each series keeps (default 512).</summary>
        public int Capacity { get; set; } = 512;

        /// <summary>A fixed minimum for the y axis, or <c>null</c> (0 when all values are positive).</summary>
        public double? Minimum { get; set; }

        /// <summary>A fixed maximum for the y axis, or <c>null</c>.</summary>
        public double? Maximum { get; set; }

        /// <summary>A unit appended to axis labels.</summary>
        public string? Unit { get; set; }

        /// <summary>Adds a series with a multicolour legend name (its plain text is the key), or returns the existing one.</summary>
        /// <param name="key">The rich name.</param>
        /// <param name="role">The colour role, or <c>null</c> for the next series colour.</param>
        /// <returns>The series.</returns>
        internal ChartSeries GetOrAddSeries(Text.RichText key, ThemeToken? role = null) {
            if (key == null) {
                throw new ArgumentNullException(nameof(key));
            }
            ChartSeries series = GetOrAddSeries(key.PlainText, role);
            series.LabelText = key;
            return series;
        }

        /// <summary>Adds a series, or returns the existing one with that name.</summary>
        /// <param name="key">The name.</param>
        /// <param name="role">The colour role, or <c>null</c> for the next series colour.</param>
        /// <returns>The series.</returns>
        internal ChartSeries GetOrAddSeries(string key, ThemeToken? role = null) {
            foreach (ChartSeries existing in _series) {
                if (string.Equals(existing.Key, key, StringComparison.Ordinal)) {
                    return existing;
                }
            }
            // A series named with a status word (failed, passed, warnings...) takes that status tone unless a role is given.
            ThemeToken automatic = StatusKinds.TryParse(key, out StatusKind status) ? status.ToToken() : (ThemeToken)((int)ThemeToken.Series1 + (_series.Count % 6));
            ChartSeries series = new ChartSeries(key, role ?? automatic);
            _series.Add(series);
            return series;
        }

        /// <summary>Appends a value to a series (created when missing).</summary>
        /// <param name="series">The series name.</param>
        /// <param name="value">The value.</param>
        /// <returns>This instance.</returns>
        public LineChart Add(string series, double value) {
            GetOrAddSeries(series).Add(value, Capacity);
            return this;
        }

        /// <summary>Returns a handle that appends values through a dispatcher.</summary>
        /// <param name="dispatcher">The dispatcher.</param>
        /// <returns>The handle.</returns>
        public SparklineHandle Handle(ILiveDispatcher dispatcher) => new SparklineHandle(dispatcher, WidgetId);

        /// <inheritdoc />
        public override void Apply(LiveEvent liveEvent) {
            if (liveEvent.Operation == "add") {
                Add(liveEvent.Key ?? "series", liveEvent.Value);
            }
        }

        private IWidget SeriesText(RenderContext context) {
            var rows = new Rows();
            foreach (ChartSeries series in _series) {
                var values = new List<string>();
                foreach (double value in series.Values) values.Add(value.ToString("G", context.Culture) + (Unit ?? string.Empty));
                rows.Add(TextBlock.FromMarkup(Markup.Escape((StatusKinds.TryFromToken(series.Role, out StatusKind state) ? context.Glyphs.StatusSymbol(state) + " " : string.Empty) + series.Label + ": " + (values.Count == 0 ? NumberFormat.Missing(context.Glyphs.Tier) : string.Join(", ", values.ToArray())))));
            }
            return rows;
        }

        private bool NeedsLegend => _series.Count > 1 || (_series.Count == 1 && StatusKinds.TryFromToken(_series[0].Role, out _));

        /// <inheritdoc />
        public override Size Measure(Constraints constraints, RenderContext context) {
            if (context.Profile.IsAccessible) return SeriesText(context).Measure(constraints, context);
            int height = Math.Max(3, Height) + (NeedsLegend ? 1 : 0);
            return new Size(constraints.MaxWidth, constraints.IsHeightUnbounded ? height : Math.Min(height, constraints.MaxHeight));
        }

        /// <inheritdoc />
        public override void Render(Region region, RenderContext context) => Render(region, context, null);

        // The longest series: the x positions an explorable view moves over.
        internal int Longest {
            get {
                int longest = 0;
                foreach (ChartSeries series in _series) { longest = Math.Max(longest, series.Values.Count); }
                return longest;
            }
        }

        // A view draws a window of x positions, aligned across series from the first value, without the hidden series; it
        // reports where the plot and the legend entries landed. Without a view the chart draws as it always has.
        internal void Render(Region region, RenderContext context, LineChartView? view) {
            if (context.Profile.IsAccessible) { SeriesText(context).Render(region, context); return; }
            bool legend = (view != null ? _series.Count > 1 : NeedsLegend) && region.Height >= 3;
            int plotRows = region.Height - 1 - (legend ? 1 : 0);
            if (plotRows < 1 || region.Width < 8) {
                return;
            }
            double min = Minimum ?? double.MaxValue;
            double max = Maximum ?? double.MinValue;
            int longest = 0;
            int seriesNumber = -1;
            bool scanned = false;
            foreach (ChartSeries series in _series) {
                seriesNumber++;
                if (view != null && view.Hidden.Contains(seriesNumber)) { continue; }
                longest = Math.Max(longest, series.Values.Count);
                int first = view == null ? 0 : Math.Min(series.Values.Count, view.Start);
                int end = view == null ? series.Values.Count : Math.Min(series.Values.Count, view.Start + view.Length);
                for (int i = first; i < end; i++) {
                    double v = series.Values[i];
                    scanned = true;
                    if (!Minimum.HasValue) {
                        min = Math.Min(min, v);
                    }
                    if (!Maximum.HasValue) {
                        max = Math.Max(max, v);
                    }
                }
            }
            // A window with no shown values draws empty axes; fixed bounds stay as set when there are values.
            if (view != null && !scanned) { longest = 0; }
            if (longest == 0) {
                min = 0;
                max = 1;
            }
            if (!Minimum.HasValue && min > 0) {
                min = 0;
            }
            // A non-finite fixed bound would turn every point into NaN; fall back to the data range.
            if (!NumberFormat.IsFinite(min)) {
                min = 0;
            }
            if (!NumberFormat.IsFinite(max) || max <= min) {
                max = min + 1;
            }
            string top = NumberFormat.Compact(max) + (Unit ?? string.Empty);
            string bottom = NumberFormat.Compact(min) + (Unit ?? string.Empty);
            int axisWidth = Math.Max(DisplayWidth.Measure(top), DisplayWidth.Measure(bottom)) + 1;
            Style muted = context.Style(ThemeToken.Muted);
            Style axis = context.Style(ThemeToken.Border);
            region.Write(axisWidth - 1 - DisplayWidth.Measure(top), 0, top, muted);
            region.Write(axisWidth - 1 - DisplayWidth.Measure(bottom), plotRows - 1, bottom, muted);
            BoxGlyphs box = context.Glyphs.GetBox(BoxStyle.Single);
            region.VerticalLine(axisWidth - 1, 0, plotRows, box.Vertical, axis);
            region.Put(axisWidth - 1, plotRows, box.BottomLeft, axis);
            region.HorizontalLine(axisWidth, plotRows, region.Width - axisWidth, box.Horizontal, axis);

            int plotColumns = region.Width - axisWidth;
            bool monochrome = !context.HasColor;
            PixelCanvas canvas = monochrome ? new CharacterCanvas(plotColumns, plotRows) : PixelCanvas.Create(context.Profile.Glyphs, plotColumns, plotRows);
            int pw = canvas.PixelWidth;
            int ph = canvas.PixelHeight;
            var traceLabels = new Dictionary<int, List<TextSpan>>();
            if (view != null) {
                view.AxisWidth = axisWidth;
                view.PlotColumns = plotColumns;
                view.PlotRows = plotRows;
                view.PixelWidth = pw;
                view.Legend.Clear();
                view.LegendRow = legend ? region.Height - 1 : -1;
            }
            int seriesIndex = 0;
            foreach (ChartSeries series in _series) {
                if (view != null && view.Hidden.Contains(seriesIndex)) { seriesIndex++; continue; }
                if (monochrome) {
                    canvas.Clear();
                    ((CharacterCanvas)canvas).Mark = SeriesMark(seriesIndex);
                }
                seriesIndex++;
                Color color = context.Style(series.Role).Color;
                IReadOnlyList<double> values = series.Values;
                // Without a view each series is stretched over the width. All its values are drawn, also when several share a
                // pixel column: the line then covers the column from its lowest to its highest value, so a short spike stays
                // visible. A view places value i at its position in the window, so every series shares one x axis.
                int count = view == null ? values.Count : Math.Max(0, Math.Min(values.Count, view.Start + view.Length) - view.Start);
                int start = view == null ? values.Count - count : view.Start;
                int span = view == null ? count : view.Length;
                int prevX = -1;
                int prevY = -1;
                for (int i = 0; i < count; i++) {
                    int px = span == 1 ? pw - 1 : (int)Math.Round((double)i / (span - 1) * (pw - 1));
                    double norm = (values[start + i] - min) / (max - min);
                    if (double.IsNaN(norm)) {
                        // A range wider than double can represent (max - min overflowed).
                        norm = 0;
                    }
                    int py = (ph - 1) - (int)Math.Round(Math.Max(0, Math.Min(1, norm)) * (ph - 1));
                    if (Scatter || prevX < 0) {
                        canvas.Set(px, py, color);
                    } else {
                        canvas.Line(prevX, prevY, px, py, color);
                    }
                    prevX = px;
                    prevY = py;
                }
                if (monochrome) canvas.Render(region, axisWidth, 0, context);
                if (_series.Count > 1 && prevX >= 0) {
                    int row = prevY / canvas.PixelsPerRow;
                    if (!traceLabels.TryGetValue(row, out List<TextSpan>? labels)) traceLabels[row] = labels = new List<TextSpan>();
                    if (labels.Count > 0) labels.Add(new TextSpan("/", muted));
                    labels.Add(new TextSpan(seriesIndex.ToString(CultureInfo.InvariantCulture), context.Style(series.Role)));
                }
            }
            if (!monochrome) canvas.Render(region, axisWidth, 0, context);

            foreach (var label in traceLabels) {
                // Traces that converge in one terminal cell share its label; none overwrites another's identity.
                var text = new StyledLine(label.Value);
                region.Write(Math.Max(axisWidth, region.Width - text.Width), label.Key, text);
            }
            if (legend) {
                List<TextSpan> spans = new List<TextSpan>();
                int index = 0;
                int used = 0;
                foreach (ChartSeries series in _series) {
                    bool hidden = view != null && view.Hidden.Contains(index);
                    string marker = _series.Count > 1 ? (index + 1).ToString(CultureInfo.InvariantCulture) : string.Empty;
                    if (monochrome) marker += (marker.Length > 0 ? " " : string.Empty) + SeriesMark(index);
                    index++;
                    if (StatusKinds.TryFromToken(series.Role, out StatusKind status)) marker += (marker.Length > 0 ? " " : string.Empty) + context.Glyphs.StatusSymbol(status);
                    if (spans.Count > 0) {
                        spans.Add(new TextSpan("   "));
                        used += 3;
                    }
                    int entry = used;
                    if (hidden) {
                        // A hidden series stays in the legend so it can be shown again: dimmed and struck through, and in
                        // brackets where the profile cannot show either.
                        Style off = muted.With(TextDecoration.Strikethrough);
                        string label = monochrome ? "(" + series.Label + ")" : series.Label;
                        spans.Add(new TextSpan(marker + " " + label, off));
                        used += DisplayWidth.Measure(marker + " " + label);
                    } else {
                        spans.Add(new TextSpan(marker, context.Style(series.Role)));
                        spans.Add(new TextSpan(" ", muted));
                        StyledLine name = RichLines.Line(series.LabelText, series.Label, muted, context);
                        spans.AddRange(name);
                        used += DisplayWidth.Measure(marker) + 1 + name.Width;
                    }
                    view?.Legend.Add(new LineChartView.Entry(index - 1, axisWidth + entry, used - entry));
                }
                region.Write(axisWidth, region.Height - 1, new StyledLine(spans));
            }
        }
    }

    /// <summary>The fluent methods of <see cref="LineChart"/>: the generated property methods and the series lookup.</summary>
    public static partial class LineChartFluent {
        /// <summary>Adds a series with a multicolour legend name (its plain text is the key), or returns the existing one.</summary>
        /// <param name="chart">The chart.</param>
        /// <param name="key">The rich name.</param>
        /// <param name="role">The colour role, or <c>null</c> for the next series colour.</param>
        /// <returns>The series.</returns>
        public static ChartSeries Series(this LineChart chart, Text.RichText key, ThemeToken? role = null) =>
            (chart ?? throw new ArgumentNullException(nameof(chart))).GetOrAddSeries(key, role);

        /// <summary>Adds a series, or returns the existing one with that name.</summary>
        /// <param name="chart">The chart.</param>
        /// <param name="key">The name.</param>
        /// <param name="role">The colour role, or <c>null</c> for the next series colour.</param>
        /// <returns>The series.</returns>
        public static ChartSeries Series(this LineChart chart, string key, ThemeToken? role = null) =>
            (chart ?? throw new ArgumentNullException(nameof(chart))).GetOrAddSeries(key, role);
    }
}
