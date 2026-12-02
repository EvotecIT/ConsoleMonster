using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Text;

namespace ConsoleMonster.Frames;

/// <summary>Counts in labelled buckets with line bars on one shared scale; a bucket gets a role only when its owner marks it.</summary>
public sealed class Distribution : IWidget {
    private readonly List<Bucket> _buckets = new List<Bucket>();

    /// <summary>Adds a bucket.</summary>
    /// <param name="label">The literal label.</param><param name="count">The count.</param><param name="state">Optional state for buckets past a threshold the data owner supplied.</param>
    /// <returns>This instance.</returns>
    public Distribution Add(string label, long count, HealthState? state = null) {
        _buckets.Add(new Bucket(label ?? string.Empty, count, state, null));
        return this;
    }

    /// <summary>Adds a bucket with a short literal detail after its count, such as the worst finding of a group.</summary>
    /// <param name="label">The literal label.</param><param name="count">The count.</param><param name="state">Optional state for a bucket past a threshold the data owner supplied.</param><param name="detail">The literal detail, shown muted after the count.</param>
    /// <returns>This instance.</returns>
    public Distribution Add(string label, long count, HealthState? state, string detail) {
        _buckets.Add(new Bucket(label ?? string.Empty, count, state, null) { Detail = string.IsNullOrEmpty(detail) ? null : detail });
        return this;
    }

    /// <summary>Adds a row without a bar, such as items that were not read.</summary>
    /// <param name="label">The literal label.</param><param name="count">The count.</param><param name="state">The note's state.</param><param name="note">A literal note in place of the bar.</param>
    /// <returns>This instance.</returns>
    public Distribution Note(string label, long count, HealthState state, string note) {
        _buckets.Add(new Bucket(label ?? string.Empty, count, state, note ?? string.Empty));
        return this;
    }

    /// <summary>The bar width the distribution would like (default 25).</summary>
    public int BarWidth { get; set; } = 25;

    /// <summary>
    /// Whether the buckets are drawn worst first (default false: in the order added): by state (critical, failing, warning, not
    /// evaluated, unknown, then healthy and unmarked), then by count, largest first. Equal buckets keep their order.
    /// </summary>
    public bool WorstFirst { get; set; }

    private IEnumerable<Bucket> Ordered() {
        if (!WorstFirst) return _buckets;
        List<(Bucket Bucket, int Index)> indexed = new List<(Bucket, int)>();
        for (int i = 0; i < _buckets.Count; i++) indexed.Add((_buckets[i], i));
        indexed.Sort((a, b) => {
            int byState = Rank(a.Bucket.State).CompareTo(Rank(b.Bucket.State));
            if (byState != 0) return byState;
            int byCount = b.Bucket.Count.CompareTo(a.Bucket.Count);
            return byCount != 0 ? byCount : a.Index.CompareTo(b.Index);
        });
        return indexed.ConvertAll(entry => entry.Bucket);
    }

    // Lower is worse: the frame's own state order, unmarked buckets last.
    private static int Rank(HealthState? state) => state.HasValue ? -FrameText.Rank(state.Value) : 0;

    private List<StyledLine> Lines(int width, RenderContext context) {
        int label = 0, count = 0;
        long maximum = 0;
        foreach (Bucket bucket in _buckets) {
            label = Math.Max(label, FrameText.Width(FrameText.Escape(bucket.Label), context));
            count = Math.Max(count, FrameText.Number(bucket.Count, context).Length);
            if (bucket.Note == null) maximum = Math.Max(maximum, bucket.Count);
        }
        if (!context.HasColor) count += 2;
        // The count always shows whole. When the row is narrow the label shortens first (to 8 cells), then the bar
        // (to one cell), and only then the label again; a detail after the count takes what is left.
        int fixedWidth = count + 4;
        int bar = Math.Min(BarWidth, width - label - fixedWidth);
        if (bar < 6) {
            label = Math.Min(label, Math.Max(Math.Min(label, 8), width - fixedWidth - 6));
            bar = Math.Max(1, Math.Min(BarWidth, width - label - fixedWidth));
            if (label + bar + fixedWidth > width) label = Math.Max(1, width - fixedWidth - bar);
        }
        List<StyledLine> lines = new List<StyledLine>();
        foreach (Bucket bucket in Ordered()) {
            string role = bucket.State.HasValue && bucket.State.Value != HealthState.Healthy ? FrameText.Tag(bucket.State.Value) : string.Empty;
            List<TextSpan> spans = new List<TextSpan>();
            spans.AddRange(FrameText.Fit(FrameText.Line(FrameText.Escape(bucket.Label), context), label, false, context));
            spans.Add(new TextSpan("  "));
            string middle = bucket.Note != null
                ? FrameBars.Note(bucket.Note, bucket.State ?? HealthState.Unknown, bar, context)
                : Widgets.BarDrawer.Markup(bar, maximum == 0 ? 0 : (double)bucket.Count / maximum, role.Length == 0 ? "muted" : role, context, false, Widgets.BarShape.Block);
            spans.AddRange(FrameText.Fit(FrameText.Line(middle, context), bar, false, context));
            spans.Add(new TextSpan("  "));
            string number = FrameText.Number(bucket.Count, context);
            // Without colour a marked bucket keeps its state as a glyph before the count.
            if (role.Length > 0 && bucket.Count > 0 && !context.HasColor) number = FrameText.Glyph(bucket.State!.Value, context) + " " + number;
            spans.AddRange(FrameText.Fit(FrameText.Line(role.Length == 0 || bucket.Count == 0 ? number : "[" + role + "]" + number + "[/]", context), count, true, context));
            StyledLine line = new StyledLine(spans);
            if (bucket.Detail != null && width - line.Width > 3) {
                StyledLine detail = FrameText.Line("[muted]" + FrameText.Escape(bucket.Detail) + "[/]", context);
                List<TextSpan> withDetail = new List<TextSpan>(spans) { new TextSpan("  ") };
                withDetail.AddRange((detail.Width > width - line.Width - 2 ? TextWrapper.Truncate(detail, width - line.Width - 2, context.Ellipsis) : detail));
                line = new StyledLine(withDetail);
            }
            lines.Add(line.Width > width ? TextWrapper.Truncate(line, width, context.Ellipsis) : line);
        }
        return lines;
    }

    /// <inheritdoc />
    public Size Measure(Constraints constraints, RenderContext context) {
        List<StyledLine> lines = Lines(constraints.MaxWidth, context);
        int width = 0;
        foreach (StyledLine line in lines) width = Math.Max(width, line.Width);
        return new Size(Math.Min(width, constraints.MaxWidth), Math.Min(lines.Count, constraints.MaxHeight));
    }

    /// <inheritdoc />
    public void Render(Region region, RenderContext context) {
        List<StyledLine> lines = Lines(region.Width, context);
        for (int y = 0; y < lines.Count && y < region.Height; y++) region.Write(0, y, lines[y]);
    }

    private sealed class Bucket {
        internal Bucket(string label, long count, HealthState? state, string? note) { Label = label; Count = count; State = state; Note = note; }
        internal string Label { get; }
        internal long Count { get; }
        internal HealthState? State { get; }
        internal string? Note { get; }
        internal string? Detail { get; set; }
    }
}
