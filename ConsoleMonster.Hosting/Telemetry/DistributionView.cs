using System;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Hosting {
    /// <summary>The busiest histogram of the last minute as a titled bar chart; nothing while there is none.</summary>
    internal sealed class DistributionView : IWidget {
        private const int BarRows = 3;
        private const int BarWidth = 6;

        private readonly Func<TelemetrySnapshot> _latest;
        private readonly string _period;

        internal DistributionView(Func<TelemetrySnapshot> latest, TimeSpan sampleInterval) {
            _latest = latest;
            _period = sampleInterval > TimeSpan.FromMinutes(1) ? "since the last sample" : "last minute";
        }

        internal const int Height = BarRows + 2;

        public Size Measure(Constraints constraints, RenderContext context) {
            int height = _latest().Distribution == null ? 0 : Height;
            return new Size(constraints.MaxWidth, constraints.IsHeightUnbounded ? height : Math.Min(height, constraints.MaxHeight));
        }

        public void Render(Region region, RenderContext context) {
            Distribution? distribution = _latest().Distribution;
            if (distribution == null || region.Height < 3) {
                return;
            }
            string title = Markup.Escape(distribution.Name) + " [muted]" + context.Glyphs.Get(Glyphs.Glyph.Dot) + " " + _period + "[/]";
            new Rule(title).Render(region.Sub(0, 0, region.Width, 1), context);
            Build(distribution, Math.Max(2, Math.Min(24, region.Width / BarWidth))).Render(region.Sub(0, 1, region.Width, region.Height - 1), context);
        }

        // Neighbouring buckets join until the filled range fits the bars.
        internal static Histogram Build(Distribution distribution, int maximumBars) {
            long[] counts = distribution.Counts;
            int first = Array.FindIndex(counts, count => count > 0);
            int last = Array.FindLastIndex(counts, count => count > 0);
            int group = Math.Max(1, (last - first + maximumBars) / maximumBars);
            int bars = (last - first) / group + 1;
            double[] edges = new double[bars + 1];
            for (int i = 0; i <= bars; i++) {
                edges[i] = HistogramBuckets.LowerEdge(first + i * group);
            }
            Histogram histogram = new Histogram(edges) { Height = BarRows, EdgeFormat = value => TelemetryText.Number(value, distribution.Unit) };
            long[] shown = new long[bars];
            for (int i = first; i <= last; i++) {
                shown[(i - first) / group] += counts[i];
            }
            // The chart counts in int: past that, all bars shrink by the same factor.
            double scale = Math.Min(1, (double)int.MaxValue / distribution.Total);
            for (int i = 0; i < bars; i++) {
                histogram.Add(edges[i], (int)(shown[i] * scale));
            }
            return histogram;
        }
    }
}
