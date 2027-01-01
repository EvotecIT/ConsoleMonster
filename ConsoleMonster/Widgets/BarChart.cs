using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    /// <summary>
    /// Horizontal bars with labels and values, sub-cell precise per glyph tier. All bars share one colour unless an item
    /// sets its own role or a value crosses <see cref="Warning"/> or <see cref="Critical"/>, so the chart does not shout. Live operations (Key = label): <c>set</c> (Value), <c>add</c> (Value).
    /// </summary>
    public sealed class BarChart : LiveWidget {
        private readonly List<ChartItem> _items = new List<ChartItem>();
        private readonly Dictionary<string, ChartItem> _byKey = new Dictionary<string, ChartItem>(StringComparer.Ordinal);

        /// <summary>Creates a bar chart.</summary>
        /// <param name="widgetId">The live name (default <c>bars</c>).</param>
        public BarChart(string widgetId = "bars") : base(widgetId) {
        }

        /// <summary>The items.</summary>
        public IReadOnlyList<ChartItem> Items => _items;

        /// <summary>
        /// The value of a full bar, or <c>null</c> for the largest item. Non-finite maxima use the largest finite item;
        /// a negative maximum is treated as zero, so signed bars always include their zero baseline.
        /// </summary>
        public double? Maximum { get; set; }

        /// <summary>The default bar colour (default <see cref="ThemeToken.Series1"/>).</summary>
        public ThemeToken Role { get; set; } = ThemeToken.Series1;

        /// <summary>Whether values are shown after the bars (default true).</summary>
        public bool ShowValues { get; set; } = true;

        /// <summary>Draws negative values to the left of a shared zero baseline; default false preserves zero-based bars.</summary>
        public bool Signed { get; set; }

        /// <summary>The bar shape: <see cref="BarShape.Block"/> (default, solid three-quarter-height bars that keep a gap between rows) or <see cref="BarShape.Line"/>.</summary>
        public BarShape Shape { get => HasWhole ? BarShape.Line : _shape ?? BarShape.Block; set => _shape = value; }
        private BarShape? _shape;
        private bool HasWhole => Maximum.HasValue && NumberFormat.IsFinite(Maximum.Value) && Maximum.Value > 0 && !Signed;

        /// <summary>
        /// Layout of the value column on the right (default right-aligned). Its numeric width never shrinks during a
        /// session, so the bars keep their scale when a value grows from 9 to 10. Missing explanations use only the
        /// current frame's available space and do not reserve width after a measurement arrives.
        /// </summary>
        public ColumnFormat ValueColumn {
            get => _valueColumn.Format;
            set => _valueColumn.Format = value ?? throw new ArgumentNullException(nameof(value));
        }

        private readonly StatColumn _valueColumn = new StatColumn(new ColumnFormat());

        /// <summary>A unit appended to values (for example <c>ms</c>).</summary>
        public string? Unit { get; set; }

        /// <summary>A shared plain text label below the bars, for example elapsed time since an observation.</summary>
        public string? AxisLabel { get; set; }

        /// <summary>The plain text shown for non-finite values; null retains the tier-appropriate dash.</summary>
        public string? MissingText { get; set; }

        /// <summary>Let a missing measurement's explanation span the bar and value columns.</summary>
        public bool SpanMissingValues { get; set; }

        /// <summary>Draw the unused portion of each bar as a muted track.</summary>
        public bool ShowTrack { get; set; }

        /// <summary>Optional maximum bar width in cells; null uses all available room.</summary>
        public int? BarWidth { get; set; }

        /// <summary>Optional presenter for measured values, such as compact durations.</summary>
        public Presenters.ICellPresenter? ValuePresenter {
            get => _valuePresenter;
            set { _valuePresenter = value; PresentsUnit = false; }
        }
        private Presenters.ICellPresenter? _valuePresenter;

        // Whether the presenter only formats the unit of the values, so a whole keeps its usual percentage or value/whole
        // text. A presenter the caller chose writes the complete text.
        internal bool PresentsUnit { get; set; }

        /// <summary>Optional label-column heading; any heading enables a segmented table header.</summary>
        public string? LabelHeader { get; set; }
        /// <summary>Optional bar-column heading.</summary>
        public string? BarHeader { get; set; }
        /// <summary>Optional value-column heading.</summary>
        public string? ValueHeader { get; set; }
        private bool HasHeaders => LabelHeader != null || BarHeader != null || ValueHeader != null;

        /// <summary>Adds an item without a measurement, preserving its status and explanatory text.</summary>
        /// <param name="label">The plain text label.</param>
        /// <param name="text">The missing-measurement explanation, or null for the chart default.</param>
        /// <param name="status">An optional status.</param>
        /// <param name="key">Stable identity, or null to use the label.</param>
        /// <returns>This chart.</returns>
        public BarChart Missing(string label, string? text = null, StatusKind? status = null, string? key = null) {
            Add(label, double.NaN, null, key);
            ChartItem item = Find(key ?? label)!;
            item.MissingText = text;
            item.Status = status;
            return this;
        }

        /// <summary>
        /// The value from which a bar is a warning (warning colour), or null. With <see cref="Critical"/> below it, lower
        /// values are worse (free space); otherwise higher values are (disk use). An item's own colour wins.
        /// </summary>
        public double? Warning { get; set; }

        /// <summary>The value from which a bar is critical (fail colour), or null. See <see cref="Warning"/>.</summary>
        public double? Critical { get; set; }

        /// <summary>The status a value reaches against <see cref="Warning"/> and <see cref="Critical"/>, or null below both.</summary>
        /// <param name="value">The value.</param>
        /// <returns>Fail, Warn or null.</returns>
        public StatusKind? Threshold(double value) {
            if (!NumberFormat.IsFinite(value)) {
                return null;
            }
            bool lowerIsWorse = Warning.HasValue && Critical.HasValue && Critical.Value < Warning.Value;
            if (Critical.HasValue && (lowerIsWorse ? value <= Critical.Value : value >= Critical.Value)) {
                return StatusKind.Fail;
            }
            if (Warning.HasValue && (lowerIsWorse ? value <= Warning.Value : value >= Warning.Value)) {
                return StatusKind.Warn;
            }
            return null;
        }

        /// <summary>Adds or updates an item with a multicolour label (its plain text is the key).</summary>
        /// <param name="label">The rich label.</param>
        /// <param name="value">The value.</param>
        /// <param name="role">An optional colour role.</param>
        /// <param name="key">Stable item identity, or null to use the label.</param>
        /// <returns>This instance.</returns>
        public BarChart Add(Text.RichText label, double value, ThemeToken? role = null, string? key = null) {
            if (label == null) {
                throw new ArgumentNullException(nameof(label));
            }
            Add(label.PlainText, value, role, key);
            Find(key ?? label.PlainText)!.LabelText = label;
            return this;
        }

        /// <summary>Adds or updates an item.</summary>
        /// <param name="label">The label.</param>
        /// <param name="value">The value.</param>
        /// <param name="role">An optional colour role.</param>
        /// <param name="key">Stable item identity, or null to use the label.</param>
        /// <returns>This instance.</returns>
        public BarChart Add(string label, double value, ThemeToken? role = null, string? key = null) {
            ChartItem? existing = Find(key ?? label);
            if (existing != null) {
                existing.Value = value;
                if (role.HasValue) {
                    existing.Role = role;
                }
            } else {
                ChartItem item = new ChartItem(label, value, role, key);
                _items.Add(item);
                _byKey.Add(item.Key, item);
            }
            return this;
        }

        // Adds an item made elsewhere with everything it carries.
        internal void AddItem(ChartItem item) {
            Add(item.Label, item.Value, item.Role, item.Key);
            ChartItem added = Find(item.Key)!;
            if (item.LabelText != null) { added.LabelText = item.LabelText; }
            if (item.Status.HasValue) { added.Status = item.Status; }
            if (item.MissingText != null) { added.MissingText = item.MissingText; }
        }

        /// <inheritdoc />
        public override void Apply(LiveEvent liveEvent) {
            if (liveEvent.Key == null) {
                return;
            }
            ChartItem? item = Find(liveEvent.Key);
            if (liveEvent.Operation == "set") {
                Add(liveEvent.Key, liveEvent.Value);
            } else if (liveEvent.Operation == "add") {
                Add(liveEvent.Key, (item?.Value ?? 0) + (liveEvent.Value == 0 ? 1 : liveEvent.Value));
            }
        }

        /// <inheritdoc />
        public override Size Measure(Constraints constraints, RenderContext context) {
            if (_items.Count == 0) return new Size(0, 0);
            int rows = _items.Count + (!string.IsNullOrEmpty(AxisLabel) ? 1 : 0) + (HasHeaders ? 2 : 0);
            return new Size(ChartWidth(constraints.MaxWidth, context), constraints.IsHeightUnbounded ? rows : Math.Min(rows, constraints.MaxHeight));
        }

        private int ChartWidth(int available, RenderContext context) {
            if (!BarWidth.HasValue) return available;
            int labels = 0, values = 0;
            foreach (ChartItem item in _items) {
                labels = Math.Max(labels, LabelLine(item, context).Width);
                if (NumberFormat.IsFinite(item.Value)) values = Math.Max(values, DisplayWidth.Measure(ValueText(item, context)));
            }
            int gap = HasHeaders ? 2 : 1;
            return Math.Min(available, labels + gap + Math.Max(1, BarWidth.Value) + (ShowValues ? gap + values : 0));
        }

        /// <inheritdoc />
        public override void Render(Region region, RenderContext context) {
            if (_items.Count == 0) {
                return;
            }
            region = region.Sub(0, 0, ChartWidth(region.Width, context), region.Height);
            int labelWidth = 0;
            int valueWidth = 0;
            int numericWidth = 0;
            bool fixedMax = Maximum.HasValue && NumberFormat.IsFinite(Maximum.Value);
            double max = fixedMax ? Math.Max(0, Maximum!.Value) : 0;
            double min = 0;
            foreach (ChartItem item in _items) {
                labelWidth = Math.Max(labelWidth, LabelLine(item, context).Width);
                if (!SpanMissingValues || NumberFormat.IsFinite(item.Value)) valueWidth = Math.Max(valueWidth, DisplayWidth.Measure(ValueText(item, context)));
                if (NumberFormat.IsFinite(item.Value)) numericWidth = Math.Max(numericWidth, DisplayWidth.Measure(ValueText(item, context)));
                if (!fixedMax && NumberFormat.IsFinite(item.Value)) {
                    max = Math.Max(max, item.Value);
                }
                if (Signed && NumberFormat.IsFinite(item.Value)) { min = Math.Min(min, item.Value); }
            }
            int barReserve = 4;
            if (ShowValues) {
                // Missing explanations are transient text, not part of the remembered numeric column width.
                valueWidth = Math.Max(valueWidth, _valueColumn.Resolve(numericWidth, DisplayWidth.Measure(Unit ?? string.Empty), fixedMax ? DisplayWidth.Measure(WholeValue(Maximum!.Value, context)) : 0));
                int labelReserve = Math.Min(labelWidth, Math.Max(1, region.Width / 3));
                int valueReserve = Math.Min(valueWidth, DisplayWidth.Measure(context.Ellipsis) + 2);
                barReserve = Math.Min(barReserve, Math.Max(0, region.Width - labelReserve - valueReserve - 2));
                valueWidth = Math.Min(valueWidth, Math.Max(0, region.Width - labelReserve - barReserve - 2));
            }
            // Leave a small useful bar, rather than reserving two thirds of every row for empty space.
            int suffix = ShowValues ? valueWidth + 2 : 1;
            labelWidth = Math.Min(labelWidth, Math.Max(0, region.Width - suffix - barReserve));
            int gap = HasHeaders ? 2 : 1;
            int barX = labelWidth + gap;
            int barWidth = Math.Max(0, region.Width - barX - (ShowValues ? valueWidth + gap : 0));
            Style muted = context.Style(ThemeToken.Muted);
            int rowOffset = HasHeaders ? 2 : 0;
            if (HasHeaders) {
                region.Write(0, 0, TextWrapper.Truncate(LabelHeader ?? string.Empty, labelWidth, context.Ellipsis), muted);
                region.Write(barX, 0, TextWrapper.Truncate(BarHeader ?? string.Empty, barWidth, context.Ellipsis), muted);
                region.Write(region.Width - valueWidth, 0, TextWrapper.Truncate(ValueHeader ?? string.Empty, valueWidth, context.Ellipsis), muted);
                foreach (var segment in new[] { (0, labelWidth), (barX, barWidth), (region.Width - valueWidth, valueWidth) }) region.HorizontalLine(segment.Item1, 1, segment.Item2, context.Glyphs.Get(Glyph.RuleLine), context.Style(ThemeToken.Subtle));
            }
            for (int i = 0; i < _items.Count && i + rowOffset < region.Height; i++) {
                int y = i + rowOffset;
                ChartItem item = _items[i];
                region.Write(0, y, TextWrapper.Truncate(LabelLine(item, context), labelWidth, context.Ellipsis));
                if (SpanMissingValues && !NumberFormat.IsFinite(item.Value)) {
                    region.Write(barX, y, TextWrapper.Truncate(ValueText(item, context), Math.Max(0, region.Width - barX), context.Ellipsis), item.Status.HasValue ? context.Style(item.Status.Value) : muted);
                    continue;
                }
                double fraction = max <= 0 || !NumberFormat.IsFinite(item.Value) ? 0 : item.Value / max;
                StatusKind? reached = StatusFor(item);
                ThemeToken role = item.Role ?? (reached.HasValue ? reached.Value.ToToken() : Role);
                if (min < 0 && barWidth > 1) {
                    double scale = Math.Max(Math.Abs(min), Math.Abs(max));
                    double span = max / scale - min / scale;
                    int zero = (int)Math.Round((-min / scale) / span * (barWidth - 1));
                    int length = NumberFormat.IsFinite(item.Value) ? Math.Max(0, (int)Math.Round(Math.Min(1, Math.Abs(item.Value / scale) / span) * (barWidth - 1))) : 0;
                    length = Math.Min(length, item.Value < 0 ? zero : barWidth - zero - 1);
                    int start = item.Value < 0 ? barX + zero - length : barX + zero + 1;
                    BarDrawer.Draw(region, start, y, length, 1, context.Style(role), context, false, Shape);
                    region.Write(barX + zero, y, "|", context.Style(ThemeToken.Border));
                } else {
                    if (HasWhole) BarDrawer.Draw(region, barX, y, barWidth, fraction, context.Style(role), context, true, BarShape.Line);
                    else if (ShowTrack) BarDrawer.Draw(region, barX, y, barWidth, fraction, context.Style(role), context, true, Shape);
                    else BarDrawer.Draw(region, barX, y, barWidth, fraction, context.Style(role), context, false, Shape);
                }
                if (ShowValues) {
                    Style valueStyle = reached.HasValue ? CountStyle(item, reached.Value, context) : context.Style(ThemeToken.Text);
                    StatColumn.Write(region, region.Width - valueWidth, y, valueWidth, ValueText(item, context), valueStyle, ValueColumn.Alignment, context.Ellipsis);
                }
            }
            if (!string.IsNullOrEmpty(AxisLabel)) region.Write(0, _items.Count + rowOffset, TextWrapper.Truncate(AxisLabel!, region.Width, context.Ellipsis), muted);
        }

        private StatusKind? StatusFor(ChartItem item) {
            if (item.Status.HasValue) return item.Status;
            if (item.Role.HasValue) return StatusKinds.TryFromToken(item.Role.Value, out StatusKind own) ? own : (StatusKind?)null;
            return Threshold(item.Value) ?? (StatusKinds.TryFromToken(Role, out StatusKind shared) ? shared : (StatusKind?)null);
        }

        private StyledLine LabelLine(ChartItem item, RenderContext context) {
            StyledLine label = RichLines.Line(item.LabelText, item.Label, context.Style(ThemeToken.Muted), context);
            StatusKind? status = StatusFor(item);
            if (ShowValues || !status.HasValue) return label;
            var spans = new List<TextSpan> { new TextSpan(context.Glyphs.StatusSymbol(status.Value) + " ", CountStyle(item, status.Value, context)) };
            spans.AddRange(label);
            return new StyledLine(spans);
        }

        private static Style CountStyle(ChartItem item, StatusKind status, RenderContext context) =>
            item.Value == 0 ? context.Style(ThemeToken.Muted) : context.Style(status);

        private string FormatValue(double value) => NumberFormat.Compact(value) + (Unit ?? string.Empty);

        // Threshold and explicit status always carry a symbol, independently of colour.
        private string ValueText(ChartItem item, RenderContext context) {
            string text = NumberFormat.IsFinite(item.Value) ? WholeValue(item.Value, context) : item.MissingText ?? MissingText ?? NumberFormat.Missing(context.Glyphs.Tier);
            StatusKind? reached = StatusFor(item);
            return reached.HasValue ? context.Glyphs.StatusSymbol(reached.Value) + " " + text : text;
        }

        private string WholeValue(double value, RenderContext context) {
            if (!HasWhole || (ValuePresenter != null && !PresentsUnit)) return FormatValue(value, context);
            if (Maximum == 100) return NumberFormat.Compact(value) + "%";
            return ValuePresenter != null ? FormatValue(value, context) + "/" + FormatValue(Maximum!.Value, context) : NumberFormat.Compact(value) + "/" + NumberFormat.Compact(Maximum!.Value) + (Unit ?? string.Empty);
        }

        // NaN and infinite values draw no bar and show a dash instead of "InfinityM".
        private string FormatValue(double value, RenderContext context) => NumberFormat.IsFinite(value)
            ? ValuePresenter?.Present(value, new Presenters.PresentationOptions().CreateContext(context)).Text ?? FormatValue(value) : NumberFormat.Missing(context.Glyphs.Tier);

        private ChartItem? Find(string key) => _byKey.TryGetValue(key, out ChartItem? item) ? item : null;
    }
}
