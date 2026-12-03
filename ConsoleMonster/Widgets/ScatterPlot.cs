using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using PowerForge.Fluent;

namespace ConsoleMonster.Widgets {
    /// <summary>One point of a <see cref="ScatterPlot"/>.</summary>
    public readonly struct ScatterPoint {
        /// <summary>Creates a point.</summary>
        /// <param name="x">The horizontal value.</param>
        /// <param name="y">The vertical value.</param>
        /// <param name="role">The colour role, or null for the plot's <see cref="ScatterPlot.Role"/>.</param>
        public ScatterPoint(double x, double y, ThemeToken? role = null) { X = x; Y = y; Role = role; }

        /// <summary>The horizontal value.</summary>
        public double X { get; }

        /// <summary>The vertical value.</summary>
        public double Y { get; }

        /// <summary>The colour role, or null for the plot's role.</summary>
        public ThemeToken? Role { get; }
    }

    /// <summary>
    /// Points placed by two values, such as the time each item of a run took against the order it finished in. With
    /// colour, points are braille dots (2x4 per cell) on Full, half blocks on Basic and characters on Ascii, each in its
    /// own role, so a status role shows which points failed. Without colour, a point with a status role shows that status
    /// symbol and other points <c>*</c>. An accessible profile lists the values as text instead: problem points one by one,
    /// the others as a count and range. The y axis carries its top and bottom values; <see cref="StartLabel"/> and
    /// <see cref="EndLabel"/> name the ends of the x axis. Live operation: <c>add</c> (Value = y, Key = x or empty for
    /// the next position, State = an optional status word for the role).
    /// </summary>
    public sealed class ScatterPlot : LiveWidget {
        private readonly List<ScatterPoint> _points = new List<ScatterPoint>();

        /// <summary>Creates a scatter plot.</summary>
        /// <param name="widgetId">The live name (default <c>scatter</c>).</param>
        public ScatterPlot(string widgetId = "scatter") : base(widgetId) {
        }

        /// <summary>The points, oldest first.</summary>
        public IReadOnlyList<ScatterPoint> Points => _points;

        /// <summary>Rows for the plot, its x axis and the axis labels (default 8).</summary>
        public int Height { get; set; } = 8;

        /// <summary>How many points the plot keeps; the oldest are dropped past it (default 4096).</summary>
        public int Capacity { get; set; } = 4096;

        /// <summary>The colour role of points without their own (default <see cref="ThemeToken.Series1"/>).</summary>
        public ThemeToken Role { get; set; } = ThemeToken.Series1;

        /// <summary>A fixed minimum for the y axis, or null (0 when all values are positive).</summary>
        public double? Minimum { get; set; }

        /// <summary>A fixed maximum for the y axis, or null for the largest value.</summary>
        public double? Maximum { get; set; }

        /// <summary>A unit appended to the y axis values (for example <c>s</c>).</summary>
        public string? Unit { get; set; }

        /// <summary>Formats the y axis values (for example seconds as 1m 05s), or null for the compact number and <see cref="Unit"/>.</summary>
        [Fluent("ValueFormatBy")]
        public Func<double, string>? ValueFormat { get; set; }

        /// <summary>The literal label under the left end of the x axis (for example "first"), or null for none.</summary>
        public string? StartLabel { get; set; }

        /// <summary>The literal label under the right end of the x axis (for example "now"), or null for none.</summary>
        public string? EndLabel { get; set; }

        /// <summary>Adds a point.</summary>
        /// <param name="x">The horizontal value.</param>
        /// <param name="y">The vertical value.</param>
        /// <param name="role">The colour role, or null for <see cref="Role"/>.</param>
        /// <returns>This instance.</returns>
        public ScatterPlot Add(double x, double y, ThemeToken? role = null) {
            if (!NumberFormat.IsFinite(x) || !NumberFormat.IsFinite(y)) {
                return this;
            }
            _points.Add(new ScatterPoint(x, y, role));
            int capacity = Math.Max(1, Capacity);
            if (_points.Count > capacity) {
                _points.RemoveRange(0, _points.Count - capacity);
            }
            return this;
        }

        /// <summary>Removes every point.</summary>
        /// <returns>This instance.</returns>
        public ScatterPlot Clear() {
            _points.Clear();
            return this;
        }

        /// <summary>Returns a handle that adds values through a dispatcher.</summary>
        /// <param name="dispatcher">The dispatcher.</param>
        /// <returns>The handle.</returns>
        public SparklineHandle Handle(ILiveDispatcher dispatcher) => new SparklineHandle(dispatcher, WidgetId);

        /// <inheritdoc />
        public override void Apply(LiveEvent liveEvent) {
            if (liveEvent == null || liveEvent.Operation != "add") {
                return;
            }
            double x = double.TryParse(liveEvent.Key, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ? parsed : _points.Count == 0 ? 0 : _points[_points.Count - 1].X + 1;
            ThemeToken? role = StatusKinds.TryParse(liveEvent.Status, out StatusKind status) && !string.IsNullOrEmpty(liveEvent.Status) ? status.ToToken() : (ThemeToken?)null;
            Add(x, liveEvent.Value, role);
        }

        private bool HasLabels => !string.IsNullOrEmpty(StartLabel) || !string.IsNullOrEmpty(EndLabel);

        /// <inheritdoc />
        public override Size Measure(Constraints constraints, RenderContext context) {
            if (context.Profile.IsAccessible) { return PointsText(context).Measure(constraints, context); }
            int height = Math.Max(3, Height);
            return new Size(constraints.MaxWidth, constraints.IsHeightUnbounded ? height : Math.Min(height, constraints.MaxHeight));
        }

        /// <inheritdoc />
        public override void Render(Region region, RenderContext context) {
            if (context.Profile.IsAccessible) { PointsText(context).Render(region, context); return; }
            bool labels = HasLabels && region.Height >= 4;
            int plotRows = region.Height - 1 - (labels ? 1 : 0);
            if (plotRows < 1 || region.Width < 8) {
                return;
            }
            double minX = double.MaxValue, maxX = double.MinValue, minY = Minimum ?? double.MaxValue, maxY = Maximum ?? double.MinValue;
            foreach (ScatterPoint point in _points) {
                minX = Math.Min(minX, point.X);
                maxX = Math.Max(maxX, point.X);
                if (!Minimum.HasValue) { minY = Math.Min(minY, point.Y); }
                if (!Maximum.HasValue) { maxY = Math.Max(maxY, point.Y); }
            }
            if (_points.Count == 0) {
                minX = 0; maxX = 1;
                if (!Minimum.HasValue) { minY = 0; }
                if (!Maximum.HasValue) { maxY = 1; }
            }
            if (!Minimum.HasValue && minY > 0) { minY = 0; }
            if (!NumberFormat.IsFinite(minY)) { minY = 0; }
            if (!NumberFormat.IsFinite(maxY) || maxY <= minY) { maxY = minY + 1; }
            string top = AxisValue(maxY);
            string bottom = AxisValue(minY);
            int axisWidth = Math.Max(DisplayWidth.Measure(top), DisplayWidth.Measure(bottom)) + 1;
            Style muted = context.Style(ThemeToken.Muted);
            Style axis = context.Style(ThemeToken.Border);
            region.Write(axisWidth - 1 - DisplayWidth.Measure(top), 0, top, muted);
            region.Write(axisWidth - 1 - DisplayWidth.Measure(bottom), plotRows - 1, bottom, muted);
            BoxGlyphs box = context.Glyphs.GetBox(BoxStyle.Single);
            region.VerticalLine(axisWidth - 1, 0, plotRows, box.Vertical, axis);
            region.Put(axisWidth - 1, plotRows, box.BottomLeft, axis);
            region.HorizontalLine(axisWidth, plotRows, region.Width - axisWidth, box.Horizontal, axis);
            int columns = region.Width - axisWidth;
            if (labels) {
                if (!string.IsNullOrEmpty(StartLabel)) { region.Write(axisWidth, plotRows + 1, TextWrapper.Truncate(StartLabel!, columns / 2, context.Ellipsis), muted); }
                if (!string.IsNullOrEmpty(EndLabel)) {
                    string end = TextWrapper.Truncate(EndLabel!, columns / 2, context.Ellipsis);
                    region.Write(region.Width - DisplayWidth.Measure(end), plotRows + 1, end, muted);
                }
            }
            double spanX = maxX - minX;
            double spanY = maxY - minY;
            if (!context.HasColor || context.Profile.IsAccessible) {
                // One character per cell: a status point shows its symbol, so failures read without colour. Problem points
                // are drawn last here too, so a later pass never hides a failure in the same cell.
                foreach (ScatterPoint point in _points.Where(p => !IsProblem(p.Role ?? Role)).Concat(_points.Where(p => IsProblem(p.Role ?? Role)))) {
                    int cx = spanX <= 0 ? columns - 1 : (int)Math.Round((point.X - minX) / spanX * (columns - 1));
                    int cy = (plotRows - 1) - (int)Math.Round(Clamp((point.Y - minY) / spanY) * (plotRows - 1));
                    ThemeToken role = point.Role ?? Role;
                    string mark = StatusKinds.TryFromToken(role, out StatusKind status) ? context.Glyphs.StatusSymbol(status)
                        : role == ThemeToken.Gap ? context.Glyphs.StatusSymbol(StatusKind.Error) : "*";
                    region.Put(axisWidth + cx, cy, mark, context.Style(role));
                }
                return;
            }
            PixelCanvas canvas = PixelCanvas.Create(context.Profile.Glyphs, columns, plotRows);
            int pw = canvas.PixelWidth;
            int ph = canvas.PixelHeight;
            // Problem points are drawn last, so a failure is never hidden under a pass that shares its cell.
            for (int pass = 0; pass < 2; pass++) {
                foreach (ScatterPoint point in _points) {
                    ThemeToken role = point.Role ?? Role;
                    if ((pass == 1) != IsProblem(role)) { continue; }
                    int px = spanX <= 0 ? pw - 1 : (int)Math.Round((point.X - minX) / spanX * (pw - 1));
                    int py = (ph - 1) - (int)Math.Round(Clamp((point.Y - minY) / spanY) * (ph - 1));
                    canvas.Set(px, py, context.Style(role).Color);
                }
            }
            canvas.Render(region, axisWidth, 0, context);
        }

        // The accessible form reads as text: one line per role, problems first. A status role is named by its symbol and
        // word; problem lines list every value, the others give their count and range.
        private IWidget PointsText(RenderContext context) {
            Rows rows = new Rows();
            foreach (IGrouping<ThemeToken, ScatterPoint> group in _points.GroupBy(p => p.Role ?? Role).OrderBy(g => IsProblem(g.Key) ? 0 : 1)) {
                string name = StatusKinds.TryFromToken(group.Key, out StatusKind status) ? context.Glyphs.StatusSymbol(status) + " " + status.ToWord(context)
                    : group.Key == ThemeToken.Gap ? context.Glyphs.StatusSymbol(StatusKind.Error) + " " + StatusKind.Error.ToWord(context) : "*";
                double[] values = group.Select(p => p.Y).ToArray();
                string text = IsProblem(group.Key) ? string.Join(", ", values.Select(AxisValue).ToArray())
                    : AxisValue(values.Min()) + (values.Length > 1 ? " to " + AxisValue(values.Max()) : string.Empty);
                rows.Add(new TextBlock(name + " (" + values.Length.ToString(context.Culture) + "): " + text));
            }
            if (_points.Count == 0) { rows.Add(new TextBlock(NumberFormat.Missing(context.Glyphs.Tier))); }
            return rows;
        }

        private static bool IsProblem(ThemeToken role) => role == ThemeToken.Fail || role == ThemeToken.Critical || role == ThemeToken.Gap || role == ThemeToken.Warn;

        private static double Clamp(double value) => double.IsNaN(value) ? 0 : Math.Max(0, Math.Min(1, value));

        private string AxisValue(double value) => ValueFormat != null ? ValueFormat(value) : NumberFormat.Compact(value) + (Unit ?? string.Empty);
    }
}
