using System;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Hosting {
    /// <summary>
    /// The telemetry part of the dashboard. Metrics and activities share the height they are given; the bar chart appears
    /// only when both are complete and there is room left, and in a very short space the metrics stay alone.
    /// </summary>
    internal sealed class TelemetrySection : IWidget {
        /// <summary>A title, the column names and two rows.</summary>
        internal const int SmallestPart = 4;

        private readonly IWidget? _metrics;
        private readonly IWidget? _distribution;
        private readonly IWidget? _activities;

        internal TelemetrySection(Func<TelemetrySnapshot> latest, ConsoleTelemetryOptions options) {
            if (options.ShowMetrics) {
                _metrics = new Rows(new Rule("metrics"), new MetricsView(latest, options.MetricRows));
                _distribution = options.ShowDistribution ? new DistributionView(latest, options.SampleInterval) : null;
            }
            if (options.ShowActivities) {
                _activities = new Rows(new Rule("activities"), new ActivitiesView(latest, options.ActivityRows));
            }
        }

        public Size Measure(Constraints constraints, RenderContext context) {
            int height = Natural(_metrics, constraints.MaxWidth, context) + Natural(_distribution, constraints.MaxWidth, context) + Natural(_activities, constraints.MaxWidth, context);
            return new Size(constraints.MaxWidth, constraints.IsHeightUnbounded ? height : Math.Min(height, constraints.MaxHeight));
        }

        public void Render(Region region, RenderContext context) {
            int metricsWanted = Natural(_metrics, region.Width, context);
            int activitiesWanted = Natural(_activities, region.Width, context);
            int distributionWanted = Natural(_distribution, region.Width, context);
            int metrics = Math.Min(metricsWanted, SmallestPart);
            int activities = Math.Min(activitiesWanted, SmallestPart);
            int spare = region.Height - metrics - activities;
            if (spare < 0) {
                metrics = metrics > 0 ? region.Height : 0;
                activities = metrics > 0 ? 0 : region.Height;
                spare = 0;
            }
            // Rows go to both in turn until one has all it wants.
            while (spare > 0 && (metrics < metricsWanted || activities < activitiesWanted)) {
                if (activities < activitiesWanted && (activities <= metrics || metrics >= metricsWanted)) {
                    activities++;
                } else {
                    metrics++;
                }
                spare--;
            }
            int distribution = distributionWanted > 0 && spare >= distributionWanted ? distributionWanted : 0;
            int y = 0;
            y = Draw(_metrics, metrics, region, y, context);
            y = Draw(_distribution, distribution, region, y, context);
            Draw(_activities, activities, region, y, context);
        }

        private static int Natural(IWidget? widget, int width, RenderContext context) =>
            widget?.Measure(new Constraints(width, Constraints.Unbounded), context).Height ?? 0;

        private static int Draw(IWidget? widget, int height, Region region, int y, RenderContext context) {
            if (widget != null && height > 0) {
                widget.Render(region.Sub(0, y, region.Width, height), context);
            }
            return y + height;
        }
    }
}
