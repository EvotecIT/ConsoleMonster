using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    /// <summary>
    /// One bar split into proportional segments with a legend (label, value, share). Problem segments take their status colour; healthy and unclassified segments stay neutral.
    /// Adjacent indistinguishable fills have a one-cell gap when space allows. An explicit role selects another colour.
    /// Without colour, segments use distinct fill glyphs so the split stays readable.
    /// Live operations (Key = segment): <c>set</c> (Value), <c>add</c> (Value).
    /// </summary>
    public sealed class StackedBar : LiveWidget {
        private static readonly string[] AsciiFills = { "#", "=", "+", "-", ".", ":" };
        private const string AdditionalFills = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!?%&*/\\|~_<>";
        private readonly List<ChartItem> _segments = new List<ChartItem>();
        private readonly Dictionary<string, ChartItem> _byKey = new Dictionary<string, ChartItem>(StringComparer.Ordinal);

        /// <summary>Creates a stacked bar.</summary>
        /// <param name="widgetId">The live name (default <c>stacked</c>).</param>
        public StackedBar(string widgetId = "stacked") : base(widgetId) {
        }

        /// <summary>The segments.</summary>
        public IReadOnlyList<ChartItem> Segments => _segments;

        /// <summary>Whether the legend line is shown (default true).</summary>
        public bool ShowLegend { get; set; } = true;

        /// <summary>
        /// The most legend columns per row, or 0 (default) to fit as many as the width allows. Entries fill rows left to
        /// right and every row shares one grid fitted to each column, so labels, counts and percentages line up.
        /// </summary>
        public int MaxLegendColumns { get; set; }

        /// <summary>Whether the total is written after the bar (default true). Turn it off where a title or caption already gives it.</summary>
        public bool ShowTotal { get; set; } = true;

        /// <summary>
        /// Whether each legend entry starts with a swatch of its bar fill (default true). Without swatches, an entry with a
        /// status shows only its coloured status symbol, so every row has one marker; entries without a status, and every
        /// entry when there is no colour, keep their swatch.
        /// </summary>
        public bool ShowSwatches { get; set; } = true;

        /// <summary>
        /// Whether a passing share keeps the pass colour (default false: it is drawn neutral so the problem shares stand
        /// out). Turn it on where passing items are coloured elsewhere on the same screen, such as in a cell map.
        /// </summary>
        public bool ColorPassing { get; set; }

        /// <summary>Layout of the legend label column (default left-aligned).</summary>
        public ColumnFormat LabelColumn {
            get => _labelFormat;
            set => _labelFormat = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Layout of the legend count column (default right-aligned; reserves the digits of the overall total).</summary>
        public ColumnFormat CountColumn {
            get => _countColumn.Format;
            set => _countColumn.Format = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Layout of the legend percentage column (default right-aligned, four cells).</summary>
        public ColumnFormat PercentColumn {
            get => _percentColumn.Format;
            set => _percentColumn.Format = value ?? throw new ArgumentNullException(nameof(value));
        }

        private ColumnFormat _labelFormat = new ColumnFormat(HorizontalAlignment.Left);
        private readonly List<StatColumn> _labelColumns = new List<StatColumn>();
        private readonly StatColumn _countColumn = new StatColumn(new ColumnFormat());
        private readonly StatColumn _percentColumn = new StatColumn(new ColumnFormat(HorizontalAlignment.Right, 4));

        /// <summary>Adds or updates a segment with a multicolour legend label (its plain text is the key).</summary>
        /// <param name="label">The rich label.</param>
        /// <param name="value">The value.</param>
        /// <param name="role">The colour role, or <c>null</c> for the next series colour.</param>
        /// <param name="key">Stable item identity, or null to use the label.</param>
        /// <returns>This instance.</returns>
        public StackedBar Add(Text.RichText label, double value, ThemeToken? role = null, string? key = null) {
            if (label == null) {
                throw new ArgumentNullException(nameof(label));
            }
            Add(label.PlainText, value, role, key);
            _byKey[key ?? label.PlainText].LabelText = label;
            return this;
        }

        /// <summary>Adds or updates a segment.</summary>
        /// <param name="label">The label.</param>
        /// <param name="value">The value.</param>
        /// <param name="role">The colour role, or <c>null</c> for the next series colour.</param>
        /// <param name="key">Stable item identity, or null to use the label.</param>
        /// <returns>This instance.</returns>
        public StackedBar Add(string label, double value, ThemeToken? role = null, string? key = null) {
            if (_byKey.TryGetValue(key ?? label, out ChartItem? segment)) {
                segment.Value = value;
                if (role.HasValue) {
                    segment.Role = role;
                }
                return this;
            }
            ThemeToken automatic = StatusKinds.TryParse(label, out StatusKind status) ? status.ToToken() : ThemeToken.Muted;
            segment = new ChartItem(label, value, role ?? automatic, key);
            _segments.Add(segment);
            _byKey.Add(segment.Key, segment);
            return this;
        }

        // Adds an item made elsewhere with everything it carries.
        internal void AddItem(ChartItem item) {
            Add(item.Label, item.Value, item.Role, item.Key);
            ChartItem added = _byKey[item.Key];
            if (item.LabelText != null) { added.LabelText = item.LabelText; }
            if (item.Status.HasValue) { added.Status = item.Status; }
        }

        /// <inheritdoc />
        public override void Apply(LiveEvent liveEvent) {
            if (liveEvent.Key == null) {
                return;
            }
            if (liveEvent.Operation == "set") {
                Add(liveEvent.Key, liveEvent.Value);
            } else if (liveEvent.Operation == "add") {
                double current = _byKey.TryGetValue(liveEvent.Key, out ChartItem? segment) ? segment.Value : 0;
                Add(liveEvent.Key, current + (liveEvent.Value == 0 ? 1 : liveEvent.Value));
            }
        }

        /// <inheritdoc />
        public override Size Measure(Constraints constraints, RenderContext context) {
            int lines = 1 + (ShowLegend || context.Profile.IsAccessible ? LegendLines(constraints.MaxWidth, context).Count : 0);
            return new Size(constraints.MaxWidth, constraints.IsHeightUnbounded ? lines : Math.Min(lines, constraints.MaxHeight));
        }

        /// <inheritdoc />
        public override void Render(Region region, RenderContext context) {
            if (region.Height <= 0 || region.Width <= 0) {
                return;
            }
            double total = 0;
            foreach (ChartItem segment in _segments) total += NumberFormat.PositiveOrZero(segment.Value);
            string totalText = NumberFormat.Compact(total);
            bool showTotal = ShowTotal && DisplayWidth.Measure(totalText) <= region.Width;
            int barWidth = showTotal ? Math.Max(0, region.Width - DisplayWidth.Measure(totalText) - 2) : region.Width;
            string[] fills = new string[_segments.Count];
            Style[] styles = new Style[_segments.Count];
            bool[] gaps = new bool[_segments.Count];
            int previous = -1, positive = 0, gapCount = 0;
            for (int i = 0; i < _segments.Count; i++) {
                fills[i] = GetFillMarker(i, context);
                styles[i] = BarDrawer.ColorStyle(context.Style(SegmentRole(_segments[i])));
                if (NumberFormat.PositiveOrZero(_segments[i].Value) <= 0) continue;
                positive++;
                if (previous >= 0 && fills[previous] == fills[i] && styles[previous] == styles[i]) {
                    gaps[i] = true;
                    gapCount++;
                }
                previous = i;
            }
            // Keep every positive segment visible before reserving cells for boundaries.
            bool separate = barWidth >= positive + gapCount;
            int[] widths = SegmentWidths(barWidth - (separate ? gapCount : 0));
            int x = 0;
            for (int i = 0; i < _segments.Count; i++) {
                if (widths[i] == 0) continue;
                if (separate && gaps[i]) region.Put(x++, 0, " ", BarDrawer.ColorStyle(context.Style(ThemeToken.Text)));
                region.HorizontalLine(x, 0, widths[i], fills[i], styles[i]);
                x += widths[i];
            }
            if (x < barWidth) {
                region.HorizontalLine(x, 0, barWidth - x, context.Glyphs.Get(Glyph.BarTrack), BarDrawer.ColorStyle(context.Style(ThemeToken.Subtle)));
            }
            if (showTotal) { region.Write(region.Width - DisplayWidth.Measure(totalText), 0, totalText, context.Style(ThemeToken.Text)); }
            if (!ShowLegend && !context.Profile.IsAccessible) {
                return;
            }
            List<StyledLine> legend = LegendLines(region.Width, context);
            for (int i = 0; i < legend.Count && i + 1 < region.Height; i++) {
                region.Write(0, i + 1, legend[i]);
            }
        }

        /// <summary>Gets the exact unpadded fill glyph used for a segment in the supplied rendering context.
        /// Custom legends can use this marker at every colour depth to identify
        /// the corresponding bar fill. The built-in bar and legend use this same mapping.</summary>
        /// <param name="segmentIndex">Zero-based index in <see cref="Segments"/>, including zero-valued segments.</param>
        /// <param name="context">The rendering context, including its glyph set and color capability.</param>
        /// <returns>The segment's fill glyph, with no surrounding spaces.</returns>
        /// <exception cref="ArgumentOutOfRangeException">The index does not identify a segment.</exception>
        /// <exception cref="ArgumentNullException">The context is null.</exception>
        public string GetFillMarker(int segmentIndex, RenderContext context) {
            if (segmentIndex < 0 || segmentIndex >= _segments.Count) throw new ArgumentOutOfRangeException(nameof(segmentIndex));
            if (context == null) throw new ArgumentNullException(nameof(context));
            IGlyphSet glyphs = context.Glyphs;
            if (!ShowLegend && (StatusKinds.TryFromToken(_segments[segmentIndex].Status?.ToToken() ?? _segments[segmentIndex].Role ?? ThemeToken.Muted, out StatusKind hiddenStatus)
                || StatusKinds.TryFromToken(SegmentRole(_segments[segmentIndex]), out hiddenStatus)))
                return glyphs.StatusSymbol(hiddenStatus);
            // Status colours must keep their full contrast; shaded glyphs would turn a later Fail segment into a faint tint.
            if (context.HasColor && glyphs.Tier != GlyphTier.Ascii && StatusKinds.TryFromToken(SegmentRole(_segments[segmentIndex]), out _))
                return glyphs.Get(Glyph.BlockFull);
            if (glyphs.Tier == GlyphTier.Ascii) {
                return segmentIndex < AsciiFills.Length ? AsciiFills[segmentIndex] : AdditionalFills[(segmentIndex - AsciiFills.Length) % AdditionalFills.Length].ToString();
            }
            Glyph[] shades = { Glyph.BlockFull, Glyph.ShadeDark, Glyph.ShadeMedium, Glyph.ShadeLight };
            return segmentIndex < shades.Length ? glyphs.Get(shades[segmentIndex]) : AdditionalFills[(segmentIndex - shades.Length) % AdditionalFills.Length].ToString();
        }

        // Values near the largest double add up to infinity; divided by their count, they still show their shares.
        private double Scale() {
            double total = 0;
            foreach (ChartItem segment in _segments) {
                total += NumberFormat.PositiveOrZero(segment.Value);
            }
            return double.IsInfinity(total) ? _segments.Count : 1;
        }

        private int[] SegmentWidths(int width) {
            double scale = Scale();
            double total = 0;
            foreach (ChartItem segment in _segments) {
                total += NumberFormat.PositiveOrZero(segment.Value) / scale;
            }
            int[] widths = new int[_segments.Count];
            if (total <= 0) {
                return widths;
            }
            int positive = _segments.Count(segment => NumberFormat.PositiveOrZero(segment.Value) > 0);
            double[] remainders = new double[_segments.Count];
            int used = 0;
            for (int i = 0; i < _segments.Count; i++) {
                double exact = NumberFormat.PositiveOrZero(_segments[i].Value) / scale / total * width;
                widths[i] = (int)Math.Floor(exact);
                remainders[i] = exact - widths[i];
                // Every segment stays visible while there is a cell for each; in a narrower bar the largest shares take the cells.
                if (widths[i] == 0 && positive <= width && NumberFormat.PositiveOrZero(_segments[i].Value) > 0) {
                    widths[i] = 1;
                }
                used += widths[i];
            }
            if (used < width) {
                // OrderBy is stable, so the earlier of two equal segments gets the cell.
                foreach (int i in Enumerable.Range(0, widths.Length).Where(i => _segments[i].Value > 0 && remainders[i] > 0).OrderByDescending(i => remainders[i]).Take(width - used)) {
                    widths[i]++;
                }
                return widths;
            }
            while (used > width) {
                int widest = 0;
                for (int i = 1; i < widths.Length; i++) {
                    if (widths[i] > widths[widest]) {
                        widest = i;
                    }
                }
                widths[widest]--;
                used--;
            }
            return widths;
        }

        private ThemeToken SegmentRole(ChartItem segment) {
            ThemeToken role = segment.Role ?? ThemeToken.Muted;
            if (role == ThemeToken.Muted || role == ThemeToken.Text || role == ThemeToken.Subtle) {
                if (segment.Status.HasValue) role = segment.Status.Value.ToToken();
                else if (StatusKinds.TryParse(segment.Label, out StatusKind inferred)) role = inferred.ToToken();
            }
            return role == ThemeToken.Pass && !ColorPassing ? ThemeToken.Muted : role;
        }

        // Whether the legend entry shows a status symbol before its label.
        private bool HasStatus(ChartItem segment) => segment.Status.HasValue || StatusKinds.TryFromToken(segment.Role ?? SegmentRole(segment), out _);

        // Whether the legend entry starts with a swatch of its fill.
        private bool HasSwatch(ChartItem segment, RenderContext context) => ShowSwatches || !context.HasColor || !HasStatus(segment);

        private StyledLine SegmentLabel(ChartItem segment, RenderContext context) {
            var spans = new List<TextSpan>();
            StatusKind status = default;
            if (segment.Status.HasValue || StatusKinds.TryFromToken(segment.Role ?? SegmentRole(segment), out status))
                spans.Add(new TextSpan(context.Glyphs.StatusSymbol(segment.Status ?? status) + " ", context.Style(SegmentRole(segment))));
            spans.AddRange(RichLines.Line(segment.LabelText, segment.Label, context.Style(ThemeToken.Text), context));
            return new StyledLine(spans);
        }

        private List<StyledLine> LegendLines(int width, RenderContext context) {
            double total = 0;
            foreach (ChartItem segment in _segments) {
                total += NumberFormat.PositiveOrZero(segment.Value);
            }
            List<StyledLine> lines = new List<StyledLine>();
            if (_segments.Count == 0) {
                return lines;
            }
            // One grid for every entry: marker | label (left) | count (right) | percent (right). Counts reserve the digits
            // of the overall total, which no segment can exceed, so the grid holds still as the numbers grow.
            int markerWidth = 0;
            int[] labelWidths = new int[_segments.Count];
            int countWidth = 0;
            for (int i = 0; i < _segments.Count; i++) {
                ChartItem segment = _segments[i];
                if (_labelColumns.Count == i) _labelColumns.Add(new StatColumn(LabelColumn));
                _labelColumns[i].Format = LabelColumn;
                labelWidths[i] = _labelColumns[i].Resolve(SegmentLabel(segment, context).Width);
                countWidth = Math.Max(countWidth, DisplayWidth.Measure(Count(segment.Value, context)));
            }
            for (int i = 0; i < _segments.Count; i++) {
                if (HasSwatch(_segments[i], context)) { markerWidth = Math.Max(markerWidth, DisplayWidth.Measure(GetFillMarker(i, context))); }
            }
            countWidth = _countColumn.Resolve(countWidth, 0, DisplayWidth.Measure(NumberFormat.Compact(total)));
            int percentWidth = total > 0 ? _percentColumn.Resolve(DisplayWidth.Measure(NumberFormat.Percent(1))) : 0;
            int markerCells = markerWidth > 0 ? markerWidth + 1 : 0;
            // A cut number reads as another number, so a narrow legend leaves out the percentages, then the counts.
            if (markerCells + 1 + 1 + countWidth + 1 + percentWidth > width) { percentWidth = 0; }
            bool showCount = markerCells + 1 + 1 + countWidth <= width;
            int fixedWidth = markerCells + (showCount ? 1 + countWidth : 0) + (percentWidth > 0 ? 1 + percentWidth : 0);
            int[] entryWidths = new int[_segments.Count];
            for (int i = 0; i < entryWidths.Length; i++) entryWidths[i] = labelWidths[i] + fixedWidth;
            int[] columnWidths = Legend.FitColumns(entryWidths, width, MaxLegendColumns);
            int columns = columnWidths.Length;
            int[] percents = WholePercents(total);
            List<TextSpan> current = new List<TextSpan>();
            for (int i = 0; i < _segments.Count; i++) {
                if (i > 0 && i % columns == 0) {
                    lines.Add(new StyledLine(current));
                    current = new List<TextSpan>();
                }
                if (i % columns != 0) {
                    current.Add(new TextSpan(new string(' ', Legend.ColumnGap)));
                }
                ChartItem segment = _segments[i];
                Style textStyle = context.Style(ThemeToken.Text);
                int labelWidth = Math.Max(1, Math.Min(columnWidths[i % columns], width) - fixedWidth);
                StyledLine label = TextWrapper.Truncate(SegmentLabel(segment, context), labelWidth, context.Ellipsis);
                if (markerWidth > 0) {
                    string marker = HasSwatch(segment, context) ? GetFillMarker(i, context) : string.Empty;
                    current.Add(new TextSpan(StatColumn.Pad(marker, markerWidth, HorizontalAlignment.Left), BarDrawer.ColorStyle(context.Style(SegmentRole(segment)))));
                }
                // The label keeps its own colours; padding fills the column per its alignment.
                int padding = Math.Max(0, labelWidth - label.Width);
                int before = LabelColumn.Alignment == HorizontalAlignment.Right ? padding : LabelColumn.Alignment == HorizontalAlignment.Center ? padding / 2 : 0;
                current.Add(new TextSpan((markerWidth > 0 ? " " : string.Empty) + new string(' ', before), textStyle));
                current.AddRange(label);
                current.Add(new TextSpan(new string(' ', padding - before), textStyle));
                if (showCount) current.Add(new TextSpan(" " + StatColumn.Pad(Count(segment.Value, context), countWidth, CountColumn.Alignment), context.Style(ThemeToken.Text)));
                if (percentWidth > 0) {
                    string percent = NumberFormat.IsFinite(segment.Value) ? NumberFormat.Share(percents[i], segment.Value > 0, segment.Value < total) : NumberFormat.Missing(context.Glyphs.Tier);
                    current.Add(new TextSpan(" " + StatColumn.Pad(percent, percentWidth, PercentColumn.Alignment), context.Style(ThemeToken.Muted)));
                }
            }
            if (current.Count > 0) {
                lines.Add(new StyledLine(current));
            }
            return lines;
        }

        // Whole legend percents that add up to 100 (largest remainder): 7, 3 and 2 of 12 are 58%, 25% and 17%, not 58/25/16.
        internal int[] WholePercents(double total) {
            int[] result = new int[_segments.Count];
            if (!(total > 0)) { return result; }
            double scale = double.IsInfinity(total) ? Scale() : 1;
            if (scale != 1) {
                total = 0;
                foreach (ChartItem segment in _segments) { total += NumberFormat.PositiveOrZero(segment.Value) / scale; }
            }
            double[] remainders = new double[_segments.Count];
            int assigned = 0;
            for (int i = 0; i < _segments.Count; i++) {
                if (!NumberFormat.IsFinite(_segments[i].Value)) { continue; }
                double exact = NumberFormat.PositiveOrZero(_segments[i].Value) / scale / total * 100;
                result[i] = (int)Math.Floor(exact + 1e-9);
                remainders[i] = exact - result[i];
                assigned += result[i];
            }
            for (int left = 100 - assigned; left > 0; left--) {
                int best = -1;
                for (int i = 0; i < _segments.Count; i++) {
                    if (remainders[i] > 1e-9 && (best < 0 || remainders[i] > remainders[best])) { best = i; }
                }
                if (best < 0) { break; }
                result[best]++;
                remainders[best] = 0;
            }
            return result;
        }

        // NaN or infinite segments (a rate over zero elapsed time) take no width and show a dash.
        private static string Count(double value, RenderContext context) {
            return NumberFormat.IsFinite(value) ? NumberFormat.Compact(value) : NumberFormat.Missing(context.Glyphs.Tier);
        }
    }
}
