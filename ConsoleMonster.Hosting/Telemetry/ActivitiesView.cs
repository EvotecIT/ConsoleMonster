using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Hosting {
    /// <summary>
    /// Recent traces as lanes: each root activity spans the whole bar, and what ran inside it is indented below, placed
    /// where it started and as long as it took. Failed activities carry the failure mark and their error.
    /// </summary>
    internal sealed class ActivitiesView : IWidget {
        private readonly Func<TelemetrySnapshot> _latest;
        private readonly int _maximumRows;
        private int _rows = 1;

        internal ActivitiesView(Func<TelemetrySnapshot> latest, int maximumRows) {
            _latest = latest;
            _maximumRows = Math.Max(1, maximumRows);
        }

        public Size Measure(Constraints constraints, RenderContext context) {
            int needed = 0;
            foreach (ActivityTrace trace in _latest().Traces) {
                needed = Math.Min(_maximumRows, needed + trace.Rows.Count);
            }
            // It never shrinks, so shorter traces do not move everything below.
            _rows = Math.Max(_rows, needed);
            return new Size(constraints.MaxWidth, constraints.IsHeightUnbounded ? _rows : Math.Min(_rows, constraints.MaxHeight));
        }

        public void Render(Region region, RenderContext context) {
            TelemetrySnapshot snapshot = _latest();
            if (snapshot.Traces.Count == 0) {
                region.Write(0, 0, "No finished activities yet.", context.Style(ThemeToken.Muted));
                return;
            }
            Lanes lanes = new Lanes("activities");
            Dictionary<string, Bar> bars = new Dictionary<string, Bar>(StringComparer.Ordinal);
            int left = region.Height;
            foreach (ActivityTrace trace in snapshot.Traces) {
                if (left <= 0) {
                    break;
                }
                // One row is too few for a trace with children, unless there is nothing else to show.
                if (left == 1 && trace.Rows.Count > 1 && bars.Count > 0) {
                    continue;
                }
                left -= Add(trace, left, lanes, bars);
            }
            lanes.Columns = new List<ProgressColumn> {
                new NameColumn { MaxWidth = Math.Max(12, Math.Min(40, region.Width * 2 / 5)) },
                new BarColumn(bars),
                new TimeColumn(bars),
                new DetailColumn { MaxWidth = Math.Max(10, region.Width / 3) }
            };
            lanes.Render(region.Sub(0, 0, region.Width, lanes.Items.Count), context);
        }

        private static int Add(ActivityTrace trace, int room, Lanes lanes, Dictionary<string, Bar> bars) {
            int shown = trace.Rows.Count <= room ? trace.Rows.Count : Math.Max(1, room - 1);
            double length = Math.Max(1, trace.Length.Ticks);
            for (int i = 0; i < shown; i++) {
                ActivityRow row = trace.Rows[i];
                ActivityRecord activity = row.Activity;
                TimeSpan duration = activity.IsRunning ? trace.Taken - activity.Start : activity.Duration;
                string key = bars.Count.ToString(CultureInfo.InvariantCulture);
                Lane lane = lanes.Add(key, new string(' ', Math.Min(row.Depth, 8) * 2) + activity.Name);
                lane.Status = activity.IsRunning ? StatusKind.Running : activity.Failed ? StatusKind.Fail : StatusKind.Pass;
                lane.Detail = activity.Detail;
                bars[key] = new Bar((activity.Start - trace.Start).Ticks / length, duration.Ticks / length, TelemetryText.Duration(duration));
            }
            if (shown == trace.Rows.Count || shown >= room) {
                return shown;
            }
            int failed = 0;
            for (int i = shown; i < trace.Rows.Count; i++) {
                failed += trace.Rows[i].Activity.Failed ? 1 : 0;
            }
            string more = bars.Count.ToString(CultureInfo.InvariantCulture);
            Lane rest = lanes.Add(more, "  +" + (trace.Rows.Count - shown).ToString(CultureInfo.InvariantCulture) + " more" + (failed > 0 ? ", " + failed.ToString(CultureInfo.InvariantCulture) + " failed" : string.Empty));
            rest.Status = failed > 0 ? StatusKind.Fail : StatusKind.Pending;
            bars[more] = new Bar(0, -1, string.Empty);
            return shown + 1;
        }

        // Where a bar starts and how long it is, as shares of its trace; a negative length draws nothing.
        private readonly struct Bar {
            internal Bar(double start, double length, string time) {
                Start = start;
                Length = length;
                Time = time;
            }

            internal double Start { get; }

            internal double Length { get; }

            internal string Time { get; }
        }

        private sealed class NameColumn : ProgressColumn {
            internal NameColumn() : base("Activity") {
                Priority = 100;
            }

            public override StyledLine Render(ProgressRow row, RenderContext context) =>
                StyledLine.From(row.Label, context.Style(row.Status == StatusKind.Pending ? ThemeToken.Muted : ThemeToken.Text));
        }

        private sealed class TimeColumn : ProgressColumn {
            private readonly Dictionary<string, Bar> _bars;

            internal TimeColumn(Dictionary<string, Bar> bars) : base("Duration") {
                _bars = bars;
                Priority = 90;
                Alignment = HorizontalAlignment.Right;
            }

            public override StyledLine Render(ProgressRow row, RenderContext context) => StyledLine.From(_bars[row.Key].Time, context.Style(ThemeToken.Muted));
        }

        private sealed class DetailColumn : ProgressColumn {
            internal DetailColumn() : base("Detail") {
                Priority = 40;
            }

            public override StyledLine Render(ProgressRow row, RenderContext context) =>
                StyledLine.From(row.Detail ?? string.Empty, context.Style(row.Status == StatusKind.Fail ? ThemeToken.Fail : ThemeToken.Muted));
        }

        private sealed class BarColumn : ProgressColumn {
            private readonly Dictionary<string, Bar> _bars;

            internal BarColumn(Dictionary<string, Bar> bars) : base("Waterfall") {
                _bars = bars;
                Priority = 80;
            }

            public override bool Flexible => true;

            public override int MinWidth => 10;

            public override StyledLine Render(ProgressRow row, RenderContext context) => StyledLine.Empty;

            public override void Draw(Region region, int x, int y, int width, ProgressRow row, RenderContext context) {
                Bar bar = _bars[row.Key];
                if (bar.Length < 0 || width <= 0) {
                    return;
                }
                // Clocks of parent and child can disagree by a little, so both ends stay inside the trace.
                int from = Math.Min(width - 1, (int)(Math.Max(0, bar.Start) * width));
                int to = Math.Max(from + 1, Math.Min(width, (int)Math.Round((bar.Start + bar.Length) * width)));
                Style style = context.Style(row.Status == StatusKind.Fail ? ThemeToken.Fail : row.Status == StatusKind.Running ? ThemeToken.Running : ThemeToken.Accent);
                // Three-quarter blocks keep a gap between rows, as in the library's bars.
                string glyph = context.Glyphs.Tier == Capabilities.GlyphTier.Full ? context.Glyphs.VerticalFill(6)
                    : context.Glyphs.Tier == Capabilities.GlyphTier.Basic ? context.Glyphs.Get(Glyph.HalfLower) : context.Glyphs.Get(Glyph.BlockFull);
                region.HorizontalLine(x + from, y, to - from, glyph, new Style(style.Color, style.BackgroundColor));
            }
        }
    }
}
