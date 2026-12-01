using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using PowerForge.Fluent;

namespace ConsoleMonster.Widgets {
    /// <summary>A labelled status grid with contiguous axis bands, a counted legend and explicit narrow fallbacks.</summary>
    public sealed partial class Matrix : IWidget {
        private readonly List<MatrixLabel> _rows;
        private readonly List<MatrixLabel> _columns;
        private readonly Dictionary<(int Row, int Column), MatrixCell> _cells = new Dictionary<(int, int), MatrixCell>();

        /// <summary>Creates a matrix with fixed axes; labels and cells contain plain text.</summary>
        /// <param name="rows">The row labels.</param>
        /// <param name="columns">The column labels.</param>
        public Matrix(IEnumerable<MatrixLabel> rows, IEnumerable<MatrixLabel> columns) {
            _rows = Labels(rows, nameof(rows));
            _columns = Labels(columns, nameof(columns));
        }

        /// <summary>The row labels in input order.</summary>
        public IReadOnlyList<MatrixLabel> Rows => _rows;

        /// <summary>The column labels in input order.</summary>
        public IReadOnlyList<MatrixLabel> Columns => _columns;

        /// <summary>An optional markup title.</summary>
        public string? Title { get; set; }

        /// <summary>An optional plain text caption for the row axis, shown in grids and attention lists.</summary>
        public string? RowAxisCaption { get; set; }

        /// <summary>An optional plain text caption for the column axis, shown in grids and attention lists.</summary>
        public string? ColumnAxisCaption { get; set; }

        /// <summary>An optional literal connector between row and column identities in lists; null retains a slash.</summary>
        public string? ListDirection { get; set; }

        /// <summary>The ASCII connector for <see cref="ListDirection"/>; null uses that connector unchanged.</summary>
        public string? AsciiListDirection { get; set; }

        /// <summary>Optional plain text legend words keyed by supplied status; absent entries retain the built-in words.</summary>
        public IDictionary<StatusKind, string> LegendLabels { get; } = new Dictionary<StatusKind, string>();

        /// <summary>Optional literal legend glyphs keyed by status; absent entries retain the built-in glyphs.
        /// These do not change cell glyphs or counts. Use ASCII-safe glyphs for all-tier output.</summary>
        public IDictionary<StatusKind, string> LegendMarkers { get; } = new Dictionary<StatusKind, string>();

        /// <summary>Optional semantic roles for caller-labelled matrix states.</summary>
        public IDictionary<StatusKind, ThemeToken> LegendRoles { get; } = new Dictionary<StatusKind, ThemeToken>();

        /// <summary>Additional markup legend entries for evidence not assignable to a cell.</summary>
        public IList<string> AdditionalLegendEntries { get; } = new List<string>();

        /// <summary>The plain text self-cell legend word, or null for the built-in word.</summary>
        public string? SelfLegendLabel { get; set; }

        /// <summary>The plain text absent-observation legend word, or null for the built-in word.</summary>
        public string? MissingLegendLabel { get; set; }

        /// <summary>Show counts of supplied statuses, self cells and absent observations (default true).</summary>
        public bool ShowLegend { get; set; } = true;

        /// <summary>Include observed cell counts after state labels in an inline legend (default true).</summary>
        public bool ShowLegendCounts { get; set; } = true;

        /// <summary>Use inline axis captions, a left band column and the full/short/numbered fit chain.</summary>
        public bool InlineAxes { get; set; }

        /// <summary>Minimum cell width for an inline grid (default one).</summary>
        public int MinCellWidth { get; set; } = 1;

        /// <summary>Abbreviated row caption for numbered grids.</summary>
        public string? ShortRowAxisCaption { get; set; }

        /// <summary>Abbreviated column caption for numbered grids.</summary>
        public string? ShortColumnAxisCaption { get; set; }

        /// <summary>An optional literal explanation of what each cell contains.</summary>
        public string? CellNote { get; set; }

        /// <summary>Always render the non-healthy list instead of the grid.</summary>
        public bool NonHealthyOnly { get; set; }

        /// <summary>The largest axis allowed in grid mode (default 16). Larger axes use the attention list.</summary>
        public int MaxGridSize { get; set; } = 16;

        /// <summary>The most attention entries shown (default 10; zero shows all), followed by an omission count.</summary>
        public int MaxListRows { get; set; } = 10;

        /// <summary>Classifies supplied statuses for the attention list; null uses Pass, Skip and absent as healthy.</summary>
        [Fluent("HealthyWhen")]
        public Func<StatusKind?, bool>? IsHealthy { get; set; }

        /// <summary>Sets an observation without deriving health or assuming the axes describe the same entities.</summary>
        /// <param name="row">Zero-based row index.</param>
        /// <param name="column">Zero-based column index.</param>
        /// <param name="status">The supplied status, or null.</param>
        /// <param name="text">Optional short plain text.</param>
        /// <param name="diagonal">True for an explicit self marker.</param>
        /// <returns>This matrix.</returns>
        public Matrix Cell(int row, int column, StatusKind? status, string? text = null, bool diagonal = false) {
            CheckIndex(row, column);
            _cells[(row, column)] = new MatrixCell(status, text, diagonal);
            return this;
        }

        /// <summary>Sets an observation with a literal marker independent of its supplied status and tone.</summary>
        /// <param name="row">Zero-based row index.</param>
        /// <param name="column">Zero-based column index.</param>
        /// <param name="status">The supplied status, or null.</param>
        /// <param name="text">Optional short plain text.</param>
        /// <param name="marker">A literal marker; null retains the built-in glyph. Explicit self cells retain their self marker.</param>
        /// <param name="diagonal">True for an explicit self marker.</param>
        /// <returns>This matrix.</returns>
        public Matrix Cell(int row, int column, StatusKind? status, string? text, string? marker, bool diagonal = false) {
            CheckIndex(row, column);
            _cells[(row, column)] = new MatrixCell(status, text, diagonal, marker);
            return this;
        }

        /// <summary>Gets an observation, or null when none has been supplied.</summary>
        /// <param name="row">Zero-based row index.</param>
        /// <param name="column">Zero-based column index.</param>
        /// <returns>The observation.</returns>
        public MatrixCell? GetCell(int row, int column) {
            CheckIndex(row, column);
            return _cells.TryGetValue((row, column), out MatrixCell? cell) ? cell : null;
        }

        /// <inheritdoc />
        /// <remarks>
        /// The reported width is the narrowest width at which <see cref="Render"/> chooses the same kind of layout (grid,
        /// dense cells per column or per band, or the attention list) as at the offered width, so a parent that allocates
        /// exactly the measured width never sees a grid turn into a list. Label wording may still shorten at that width.
        /// </remarks>
        public Size Measure(Constraints constraints, RenderContext context) {
            int offered = constraints.MaxWidth;
            LayoutKind kind = Decide(offered, context);
            Size size = WidgetLines.Measure(Lines(offered, kind, context), constraints);
            if (offered == Constraints.Unbounded || size.Width >= offered || Decide(size.Width, context) == kind) return size;
            int low = size.Width + 1, high = offered;
            while (low < high) {
                int middle = low + (high - low) / 2;
                if (Decide(middle, context) == kind) high = middle; else low = middle + 1;
            }
            Size stable = WidgetLines.Measure(Lines(low, kind, context), new Constraints(low, constraints.MaxHeight));
            return new Size(Math.Max(stable.Width, low), stable.Height);
        }

        /// <inheritdoc />
        public void Render(Region region, RenderContext context) => WidgetLines.Render(Lines(region.Width, Decide(region.Width, context), context), region);

        /// <summary>The kind of layout chosen at a width.</summary>
        private enum LayoutKind { Grid, List, DensePerColumn, DensePerBand }

        private LayoutKind Decide(int width, RenderContext context) {
            if (NonHealthyOnly) return LayoutKind.List;
            bool gridPossible = _rows.Count <= MaxGridSize && _columns.Count <= MaxGridSize;
            if (gridPossible) {
                bool list = InlineAxes ? InlineList(PlanInline(width, context), width) : PlanClassic(width, context).List;
                if (!list) return LayoutKind.Grid;
            }
            return DenseFit(width, context);
        }

        private readonly struct ClassicPlan {
            internal ClassicPlan(bool numbered, int labelWidth, int[] widths, bool list) { Numbered = numbered; LabelWidth = labelWidth; Widths = widths; List = list; }
            internal bool Numbered { get; }
            internal int LabelWidth { get; }
            internal int[] Widths { get; }
            internal bool List { get; }
        }

        private ClassicPlan PlanClassic(int width, RenderContext context) {
            int cellWidth = 1;
            foreach (MatrixCell cell in _cells.Values) cellWidth = Math.Max(cellWidth, CellLine(cell, context).Width);
            bool numbered = width < 80;
            int labelWidth = RowWidth(numbered, width);
            int[] widths = ColumnWidths(cellWidth, width, numbered);
            if (!numbered && RequiredWidth(labelWidth, widths) > width) {
                numbered = true;
                labelWidth = RowWidth(true, width);
                widths = ColumnWidths(cellWidth, width, true);
            }
            bool list = NonHealthyOnly || width < 60 || _rows.Count > MaxGridSize || _columns.Count > MaxGridSize || RequiredWidth(labelWidth, widths) > width;
            return new ClassicPlan(numbered, labelWidth, widths, list);
        }

        private List<StyledLine> Lines(int width, LayoutKind kind, RenderContext context) {
            if (kind == LayoutKind.DensePerColumn || kind == LayoutKind.DensePerBand) return DenseLines(width, kind == LayoutKind.DensePerBand, context);
            if (InlineAxes) { return InlineLines(width, context); }
            List<StyledLine> lines = new List<StyledLine>();
            if (!string.IsNullOrEmpty(Title)) WidgetLines.Wrap(lines, context.Markup(Title!).Lines[0].WithBaseStyle(context.Style(ThemeToken.Accent).With(TextDecoration.Bold)), width);
            if (!string.IsNullOrEmpty(RowAxisCaption) || !string.IsNullOrEmpty(ColumnAxisCaption)) {
                string row = string.IsNullOrEmpty(RowAxisCaption) ? string.Empty : RowAxisCaption + " " + context.Glyphs.Get(Glyph.ArrowDown);
                string column = string.IsNullOrEmpty(ColumnAxisCaption) ? string.Empty : ColumnAxisCaption + " " + context.Glyphs.Get(Glyph.ArrowRight);
                WidgetLines.Wrap(lines, StyledLine.From(row + (row.Length > 0 && column.Length > 0 ? "  " : string.Empty) + column, context.Style(ThemeToken.Muted)), width);
            }
            ClassicPlan plan = PlanClassic(width, context);
            if (plan.List) Attention(lines, width, context);
            else Grid(lines, width, plan.LabelWidth, plan.Widths, plan.Numbered, context);
            if (ShowLegend) Legend(lines, width, context);
            return lines;
        }

        private void Grid(List<StyledLine> lines, int width, int labelWidth, int[] widths, bool numbered, RenderContext context) {
            bool bands = _columns.Exists(label => !string.IsNullOrEmpty(label.Band));
            if (bands) {
                List<TextSpan> spans = new List<TextSpan> { new TextSpan(new string(' ', labelWidth + 2)) };
                for (int c = 0; c < _columns.Count;) {
                    int end = c + 1;
                    while (end < _columns.Count && _columns[end].Band == _columns[c].Band) end++;
                    int spanWidth = 0;
                    for (int i = c; i < end; i++) spanWidth += widths[i] + 2;
                    AppendPadded(spans, StyledLine.From(_columns[c].Band ?? string.Empty, context.Style(ThemeToken.Muted)), spanWidth, context);
                    c = end;
                }
                lines.Add(new StyledLine(spans));
            }
            List<TextSpan> header = new List<TextSpan>();
            AppendPadded(header, StyledLine.Empty, labelWidth + 2, context);
            for (int c = 0; c < _columns.Count; c++) AppendPadded(header, StyledLine.From(AxisText(_columns[c], c, numbered, width, false), context.Style(ThemeToken.Header)), widths[c] + 2, context);
            lines.Add(new StyledLine(header));
            string? previousBand = null;
            for (int r = 0; r < _rows.Count; r++) {
                string? band = _rows[r].Band;
                if (!string.IsNullOrEmpty(band) && band != previousBand) WidgetLines.Wrap(lines, StyledLine.From(band!, context.Style(ThemeToken.Muted)), width);
                previousBand = band;
                List<TextSpan> row = new List<TextSpan>();
                AppendPadded(row, StyledLine.From(AxisText(_rows[r], r, numbered, width, true), context.Style(ThemeToken.Text)), labelWidth + 2, context);
                for (int c = 0; c < _columns.Count; c++) AppendPadded(row, CellLine(GetCell(r, c), context), widths[c] + 2, context);
                lines.Add(new StyledLine(row));
            }
            if (numbered) {
                List<string> labels = new List<string>();
                for (int c = 0; c < _columns.Count; c++) labels.Add((c + 1).ToString(CultureInfo.InvariantCulture) + " " + _columns[c].Text);
                WidgetLines.Wrap(lines, StyledLine.From(string.Join(context.Glyphs.Tier == GlyphTier.Ascii ? " | " : " · ", labels), context.Style(ThemeToken.Muted)), width);
            }
        }

        private void Attention(List<StyledLine> lines, int width, RenderContext context) {
            List<KeyValuePair<(int Row, int Column), MatrixCell>> attention = new List<KeyValuePair<(int, int), MatrixCell>>();
            foreach (KeyValuePair<(int Row, int Column), MatrixCell> entry in _cells) {
                MatrixCell cell = entry.Value;
                bool healthy = IsHealthy?.Invoke(cell.Status) ?? (!cell.Status.HasValue || cell.Status == StatusKind.Pass || cell.Status == StatusKind.Skip);
                if (!cell.Diagonal && !healthy) attention.Add(entry);
            }
            attention.Sort((a, b) => {
                int rank = Rank(a.Value.Status).CompareTo(Rank(b.Value.Status));
                if (rank != 0) return rank;
                int row = a.Key.Row.CompareTo(b.Key.Row);
                return row != 0 ? row : a.Key.Column.CompareTo(b.Key.Column);
            });
            int shown = MaxListRows <= 0 ? attention.Count : Math.Min(MaxListRows, attention.Count);
            for (int i = 0; i < shown; i++) {
                var entry = attention[i];
                bool directed = !string.IsNullOrEmpty(ListDirection);
                string connector = (context.Glyphs.Tier == GlyphTier.Ascii ? AsciiListDirection ?? ListDirection : ListDirection) ?? "/";
                string row = (string.IsNullOrEmpty(RowAxisCaption) ? string.Empty : RowAxisCaption + " ") + _rows[entry.Key.Row].Text;
                string column = (string.IsNullOrEmpty(ColumnAxisCaption) ? string.Empty : ColumnAxisCaption + " ") + _columns[entry.Key.Column].Text;
                Style tone = entry.Value.Status.HasValue ? context.Style(entry.Value.Status.Value) : context.Style(ThemeToken.Muted);
                List<TextSpan> spans = new List<TextSpan>();
                if (directed) spans.Add(new TextSpan(CellMarker(entry.Value, context) + " ", tone));
                spans.Add(new TextSpan(row + " " + connector + " " + column + "  ", context.Style(ThemeToken.Text)));
                spans.AddRange(directed ? StyledLine.From(entry.Value.Text ?? string.Empty, tone) : CellLine(entry.Value, context));
                WidgetLines.Wrap(lines, new StyledLine(spans), width);
            }
            if (shown == 0) WidgetLines.Wrap(lines, StyledLine.From("0 non-healthy cells", context.Style(ThemeToken.Muted)), width);
            if (shown < attention.Count) WidgetLines.Wrap(lines, StyledLine.From("+" + (attention.Count - shown).ToString(CultureInfo.InvariantCulture) + " more", context.Style(ThemeToken.Muted)), width);
        }

        private void Legend(List<StyledLine> lines, int width, RenderContext context) {
            Dictionary<StatusKind, int> counts = new Dictionary<StatusKind, int>();
            int self = 0, observed = 0;
            foreach (MatrixCell cell in _cells.Values) {
                if (cell.Diagonal) self++;
                else if (cell.Status.HasValue) {
                    observed++;
                    counts[cell.Status.Value] = counts.TryGetValue(cell.Status.Value, out int n) ? n + 1 : 1;
                }
            }
            List<TextSpan> spans = new List<TextSpan>();
            foreach (StatusKind status in new[] { StatusKind.Pending, StatusKind.Running, StatusKind.Pass, StatusKind.Fail, StatusKind.Error, StatusKind.Warn, StatusKind.Investigate, StatusKind.Skip, StatusKind.NotRun, StatusKind.Info }) {
                if (!counts.TryGetValue(status, out int count)) continue;
                spans.Add(new TextSpan((LegendMarkers.TryGetValue(status, out string? marker) ? marker : context.Glyphs.StatusSymbol(status)) + " " + (LegendLabels.TryGetValue(status, out string? label) ? label : status.ToWord()) + " " + count.ToString(CultureInfo.InvariantCulture) + "  ", context.Style(status)));
            }
            long absent = (long)_rows.Count * _columns.Count - observed - self;
            spans.Add(new TextSpan(Self(context) + " " + (SelfLegendLabel ?? "self") + " " + self.ToString(CultureInfo.InvariantCulture) + "  " + None(context) + " " + (MissingLegendLabel ?? "none") + " " + absent.ToString(CultureInfo.InvariantCulture), context.Style(ThemeToken.Muted)));
            WidgetLines.Wrap(lines, new StyledLine(spans), width);
        }

        private int RowWidth(bool numbered, int width) {
            int result = 0;
            for (int r = 0; r < _rows.Count; r++) result = Math.Max(result, DisplayWidth.Measure(AxisText(_rows[r], r, numbered, width, true)));
            return Math.Min(result, Math.Max(8, width / 3));
        }

        private int[] ColumnWidths(int cellWidth, int width, bool numbered) {
            int[] result = new int[_columns.Count];
            for (int c = 0; c < result.Length; c++) result[c] = Math.Max(cellWidth, DisplayWidth.Measure(AxisText(_columns[c], c, numbered, width, false)));
            return result;
        }

        private static string AxisText(MatrixLabel label, int index, bool numbered, int width, bool row) => numbered
            ? (index + 1).ToString(CultureInfo.InvariantCulture) + (row ? " " + (label.ShortText ?? label.Text) : string.Empty)
            : width < 120 ? label.ShortText ?? label.Text : label.Text;

        private static int RequiredWidth(int label, int[] widths) {
            int result = label + 2;
            foreach (int width in widths) result += width + 2;
            return result;
        }

        private static StyledLine CellLine(MatrixCell? cell, RenderContext context) {
            if (cell?.Diagonal == true) return StyledLine.From(Self(context), context.Style(ThemeToken.Muted));
            string marker = CellMarker(cell, context);
            return CellRendering.WithMarker(marker, StyledLine.From(cell?.Text ?? string.Empty), cell?.Status is StatusKind state ? context.Style(state) : context.Style(ThemeToken.Muted));
        }

        private static string CellMarker(MatrixCell? cell, RenderContext context) => cell?.Marker
            ?? (cell?.Status is StatusKind status ? context.Glyphs.StatusSymbol(status) : None(context));

        private static string Self(RenderContext context) => context.Glyphs.Tier == GlyphTier.Ascii ? "-" : "—";
        private static string None(RenderContext context) => context.Glyphs.Tier == GlyphTier.Ascii ? "." : "·";
        private static int Rank(StatusKind? status) => status == StatusKind.Fail ? 0 : status == StatusKind.Warn ? 1 : 2;

        private static void AppendPadded(List<TextSpan> spans, StyledLine line, int width, RenderContext context) {
            StyledLine fitted = TextWrapper.Truncate(line, Math.Max(0, width - 2), context.Ellipsis);
            spans.AddRange(fitted);
            spans.Add(new TextSpan(new string(' ', Math.Max(0, width - fitted.Width))));
        }

        private void CheckIndex(int row, int column) {
            if (row < 0 || row >= _rows.Count) throw new ArgumentOutOfRangeException(nameof(row));
            if (column < 0 || column >= _columns.Count) throw new ArgumentOutOfRangeException(nameof(column));
        }

        private static List<MatrixLabel> Labels(IEnumerable<MatrixLabel> labels, string parameter) {
            if (labels == null) throw new ArgumentNullException(parameter);
            List<MatrixLabel> result = new List<MatrixLabel>(labels);
            if (result.Exists(label => label == null)) throw new ArgumentException("Axis labels cannot be null.", parameter);
            return result;
        }
    }
}
