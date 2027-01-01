using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    public sealed partial class RunBoard {
        // One panel resolved for a frame: a built-in one or the host's, with its widget for this snapshot.
        private sealed class BoardPanel {
            internal BoardPanel(string title, string? caption, IWidget content, RunBoardPlacement placement, int priority, int order, int minHeight, int maxHeight, RunBoardParts kind) {
                Title = title; Caption = caption; Content = content; Placement = placement; Priority = priority; Order = order;
                MinHeight = minHeight; MaxHeight = maxHeight; Kind = kind;
            }
            internal string Title { get; }
            internal string? Caption { get; }
            internal IWidget Content { get; }
            internal RunBoardPlacement Placement { get; }
            internal int Priority { get; }
            internal int Order { get; }
            // 0: the whole content or nothing.
            internal int MinHeight { get; }
            internal int MaxHeight { get; }
            internal RunBoardParts Kind { get; }
            internal int TitleWidth => DisplayWidth.Measure(Title);

            // The panel as the dashboard draws it: the title in the border, and a priority that decides which panels
            // stay when the height is short. Its minimum is its whole content unless the panel reads in part.
            internal IWidget Box(int width, RenderContext context) {
                int inner = Math.Max(1, width - 4);
                int rows = Content.Measure(new Constraints(inner), context).Height;
                if (MaxHeight > 0) { rows = Math.Min(rows, MaxHeight); }
                string? caption = Caption != null && TitleWidth + DisplayWidth.Measure(Caption) + 10 <= width ? Markup.Escape(Caption) : null;
                Panel panel = new Panel(MaxHeight > 0 ? new Rows().Add(Content, LayoutSize.Fixed(rows)) : Content, Markup.Escape(Title)) { HeaderRight = caption };
                int minimum = (MinHeight > 0 ? Math.Min(MinHeight, rows) : rows) + 2;
                return new Prioritized(panel, Priority, minimum, Math.Min(width, TitleWidth + 6));
            }
        }

        private List<BoardPanel> BuildPanels(BoardFrame frame, RenderContext context) {
            List<BoardPanel> panels = new List<BoardPanel>();
            RunSnapshot snapshot = frame.Snapshot;
            if (Has(RunBoardParts.Results)) {
                panels.Add(new BoardPanel("Results", snapshot.Done.ToString("N0", context.Culture) + " of " + snapshot.Total.ToString("N0", context.Culture),
                    Results(frame), RunBoardPlacement.Rail, 95, 10, 0, 0, RunBoardParts.Results));
            }
            RunItemSnapshot[] failed = frame.Ran.Where(i => i.Status == StatusKind.Fail || i.Status == StatusKind.Error).ToArray();
            if (Has(RunBoardParts.Severity) && failed.Any(i => i.Severity.HasValue)) {
                panels.Add(new BoardPanel("Failed by severity", failed.Length.ToString("N0", context.Culture), Severities(failed, context), RunBoardPlacement.Rail, 70, 30, 0, 0, RunBoardParts.Severity));
            }
            if (Has(RunBoardParts.Slowest) && frame.Ran.Length > 0) {
                panels.Add(new BoardPanel("Slowest so far", null, Slowest(frame, context), RunBoardPlacement.Rail, 40, 40, 3, 12, RunBoardParts.Slowest));
            }
            if (Has(RunBoardParts.FixFirst) && frame.Problems.Length > 0) {
                panels.Add(new BoardPanel("Fix first", frame.Problems.Length.ToString("N0", context.Culture) + " to look at", FixFirst(frame, context), RunBoardPlacement.Rail, 80, 50, 2, 10, RunBoardParts.FixFirst));
            }
            if (Has(RunBoardParts.PassRate) && frame.Ran.Length > 1) {
                (IWidget chart, string now) = PassRate(frame);
                panels.Add(new BoardPanel("Pass rate so far", now, chart, RunBoardPlacement.Insights, 60, 10, 4, 0, RunBoardParts.PassRate));
            }
            if (Has(RunBoardParts.TimePerItem) && frame.Ran.Length > 1) {
                panels.Add(new BoardPanel("Time per " + Singular(ItemsLabel), "in finishing order", TimePerItem(frame), RunBoardPlacement.Insights, 55, 20, 4, 0, RunBoardParts.TimePerItem));
            }
            foreach (RunBoardPanel host in Panels) {
                IWidget content;
                try { content = host.Resolve(snapshot); }
                catch (Exception ex) { content = RunDashboard.Line("Panel failed: " + ex.Message, ThemeToken.Fail); }
                panels.Add(new BoardPanel(host.Title, host.Caption, content, host.Placement, host.Priority, host.Order, host.MinHeight, host.MaxHeight, RunBoardParts.None));
            }
            return panels;
        }

        private static StackedBar Results(BoardFrame frame) {
            // The title gives the total; passed keeps the pass colour the cells and lanes use, and each legend row has one marker.
            StackedBar bar = new StackedBar("run-board-results") { ShowTotal = false, ShowSwatches = false, ColorPassing = true };
            foreach (StatusKind outcome in frame.Columns) {
                int count = frame.All.Count(outcome);
                if (count == 0 && outcome != StatusKind.Pass) { continue; }
                bar.Add(StatusWord(outcome, count), count, outcome.ToToken(), outcome.ToString());
                bar.Segments[bar.Segments.Count - 1].Status = outcome;
            }
            return bar;
        }

        private static string StatusWord(StatusKind outcome, int count) {
            switch (outcome) {
                case StatusKind.Pass: return "passed";
                case StatusKind.Fail: return "failed";
                case StatusKind.Error: return "errored";
                case StatusKind.Warn: return count == 1 ? "warning" : "warnings";
                case StatusKind.Investigate: return "to investigate";
                case StatusKind.Skip: return "skipped";
                case StatusKind.NotRun: return "not run";
                default: return outcome.ToString().ToLowerInvariant();
            }
        }

        private static IWidget Severities(RunItemSnapshot[] failed, RenderContext context) {
            BarChart chart = new BarChart("run-board-severity") { ShowTrack = false };
            foreach (Severity severity in new[] { Severity.Critical, Severity.High, Severity.Medium, Severity.Low }) {
                int count = failed.Count(i => i.Severity == severity);
                ThemeToken role = SeverityBarRole(severity);
                chart.Add(StatusScale.Marker(severity, context.Glyphs.Tier) + " " + severity, count, role);
            }
            int other = failed.Count(i => !i.Severity.HasValue || i.Severity > Severity.Low);
            if (other > 0) { chart.Add("  Other", other, ThemeToken.Muted); }
            return chart;
        }

        // Critical carries a background in its own role, for badges; bars and plain values use the failure colour, and the
        // marker and word tell the two apart.
        private static ThemeToken SeverityBarRole(Severity severity) => severity == Severity.Critical ? ThemeToken.Fail : StatusScale.Role(severity);

        private IWidget Slowest(BoardFrame frame, RenderContext context) {
            BoardRows rows = new BoardRows();
            foreach (RunItemSnapshot item in frame.Ran.OrderByDescending(i => i.Duration).ThenBy(i => i.CompletionOrder).Take(12)) {
                rows.Add(ItemLine(item, context, glyph: true, target: false), Target(item, context), NumberFormat.Duration(item.Duration), ThemeToken.Muted);
            }
            return rows;
        }

        private IWidget FixFirst(BoardFrame frame, RenderContext context) {
            BoardRows rows = new BoardRows();
            foreach (RunItemSnapshot item in frame.Problems.Take(10)) {
                bool rated = item.Severity.HasValue && item.Severity <= Severity.Low;
                string right = rated ? StatusScale.Marker(item.Severity!.Value, context.Glyphs.Tier) + " " + StatusScale.Word(item.Severity.Value) : string.Empty;
                rows.Add(ItemLine(item, context, glyph: true, target: false), Target(item, context), right, rated ? SeverityBarRole(item.Severity!.Value) : ThemeToken.Muted);
            }
            return rows;
        }

        private static StyledLine? Target(RunItemSnapshot item, RenderContext context)
            => item.Item.Target.Length > 0 ? new StyledLine(new List<TextSpan> { new TextSpan(item.Item.Target, context.Style(ThemeToken.Muted)) }) : null;

        private static StyledLine ItemLine(RunItemSnapshot item, RenderContext context, bool glyph, bool target) {
            List<TextSpan> spans = new List<TextSpan>();
            if (glyph) { spans.Add(new TextSpan(context.Glyphs.StatusSymbol(item.Status) + " ", context.Style(item.Status))); }
            spans.Add(new TextSpan(item.Item.Label, context.Style(ThemeToken.Text)));
            if (target && item.Item.Target.Length > 0) { spans.Add(new TextSpan("  " + item.Item.Target, context.Style(ThemeToken.Muted))); }
            return new StyledLine(spans);
        }

        // The share of finished items that passed after each completion. The line is sampled to the width it is drawn at, so
        // it runs from the first result to the latest whatever the panel's width or glyph tier.
        private static (IWidget Chart, string Now) PassRate(BoardFrame frame) {
            int passed = 0, judged = 0;
            List<double> rates = new List<double>();
            foreach (RunItemSnapshot item in frame.Ran) {
                judged++;
                if (item.Status == StatusKind.Pass) { passed++; }
                rates.Add(100.0 * passed / judged);
            }
            // The axis starts at the lowest rate rounded down to ten, so the line uses the plot's height.
            // The first few results swing the rate widely, so they do not set the axis.
            IEnumerable<double> settled = rates.Skip(Math.Min(rates.Count - 1, Math.Max(5, rates.Count / 10)));
            double minimum = rates.Count == 0 ? 0 : Math.Max(0, Math.Floor(Math.Min(settled.Min(), 99) / 10) * 10);
            IWidget Chart(int width) {
                LineChart chart = new LineChart("run-board-pass-rate") { Maximum = 100, Minimum = minimum, Unit = "%", Height = 8 };
                // The axis labels take at most six columns; every plot column holds at least one pixel.
                int points = Math.Max(2, width - 6);
                int step = Math.Max(1, (rates.Count + points - 1) / points);
                ChartSeries series = chart.GetOrAddSeries("pass rate", ThemeToken.Series2);
                for (int i = 0; i < rates.Count; i += step) { series.Add(rates[i], chart.Capacity); }
                if (rates.Count > 0 && (rates.Count - 1) % step != 0) { series.Add(rates[rates.Count - 1], chart.Capacity); }
                return chart;
            }
            return (new Sized(Chart), rates.Count == 0 ? "--" : Math.Round(rates[rates.Count - 1]).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%");
        }

        private static IWidget TimePerItem(BoardFrame frame) {
            ScatterPlot plot = new ScatterPlot("run-board-time") { Height = 9, StartLabel = "first", EndLabel = "latest" };
            plot.ValueFormat = value => NumberFormat.Duration(TimeSpan.FromSeconds(value));
            // Only the points the plot keeps are added, so a long run does not rebuild thousands of points each frame. Each point
            // takes its outcome's colour, as the cells do, and its status symbol where there is no colour.
            foreach (RunItemSnapshot item in frame.Ran.Skip(Math.Max(0, frame.Ran.Length - plot.Capacity))) {
                plot.Add(item.CompletionOrder, item.Duration.TotalSeconds, item.Status.ToToken());
            }
            return plot;
        }

        // Rows of a left line and a right value; the values share one right-aligned column.
        private sealed class BoardRows : IWidget {
            // A title shorter than this gives way to its tail (the target or id) rather than losing it.
            private const int ShortestTitle = 12;
            private readonly List<(StyledLine Left, StyledLine? Tail, string Right, ThemeToken Role)> _rows = new List<(StyledLine, StyledLine?, string, ThemeToken)>();
            internal void Add(StyledLine left, StyledLine? tail, string right, ThemeToken role) => _rows.Add((left, tail, right, role));
            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(_rows.Count, constraints.MaxHeight));
            public void Render(Region region, RenderContext context) {
                int rightWidth = _rows.Count == 0 ? 0 : _rows.Max(r => DisplayWidth.Measure(r.Right));
                int tailWidth = _rows.Count == 0 ? 0 : _rows.Max(r => r.Tail?.Width ?? 0);
                for (int i = 0; i < _rows.Count && i < region.Height; i++) {
                    int leftWidth = Math.Max(1, region.Width - (rightWidth > 0 ? rightWidth + 2 : 0));
                    // The title is shortened before the target or id after it, which stays whole, as in the running list.
                    StyledLine? tail = _rows[i].Tail;
                    if (tail != null && leftWidth >= tailWidth + 2 + ShortestTitle) {
                        // Shortened titles end where the tails start, so the ids line up in one column.
                        bool shortened = _rows[i].Left.Width > leftWidth - tailWidth - 2;
                        StyledLine head = TextWrapper.Truncate(_rows[i].Left, leftWidth - tailWidth - 2, context.Ellipsis);
                        region.Write(0, i, head);
                        region.Write(shortened ? leftWidth - tailWidth : head.Width + 2, i, tail);
                    } else {
                        region.Write(0, i, TextWrapper.Truncate(tail == null ? _rows[i].Left : Joined(_rows[i].Left, tail), leftWidth, context.Ellipsis));
                    }
                    if (_rows[i].Right.Length > 0) {
                        region.Write(region.Width - DisplayWidth.Measure(_rows[i].Right), i, _rows[i].Right, context.Style(_rows[i].Role));
                    }
                }
            }

            private static StyledLine Joined(StyledLine left, StyledLine tail) {
                List<TextSpan> spans = new List<TextSpan>(left) { new TextSpan("  ") };
                spans.AddRange(tail);
                return new StyledLine(spans);
            }
        }
    }
}
