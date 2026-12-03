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
            internal int Minimum(int width, RenderContext context) => MinHeight > 0 ? MinHeight : Desired(width, context);
            internal int MaxHeight { get; }
            internal RunBoardParts Kind { get; }
            internal int TitleWidth(RenderContext context) => DisplayWidth.Measure(Title);
            // The content rows it would like at an inner width, at least its minimum and at most its maximum.
            internal int Desired(int width, RenderContext context) {
                int rows = Content.Measure(new Constraints(Math.Max(1, width)), context).Height;
                if (MaxHeight > 0) { rows = Math.Min(rows, MaxHeight); }
                return Math.Max(Math.Max(1, MinHeight), rows);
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

        // The rail: panels stacked top to bottom. Each takes its minimum by priority while the height lasts, then the rows
        // left grow them toward what they want, again by priority. They are drawn in their order, not their priority.
        private static void RenderRail(Region region, List<BoardPanel> panels, RenderContext context) {
            int inner = region.Width - 4;
            List<(BoardPanel Panel, int Rows, int Desired)> chosen = new List<(BoardPanel, int, int)>();
            int room = region.Height;
            foreach (BoardPanel panel in panels.OrderByDescending(p => p.Priority).ThenBy(p => p.Order)) {
                if (panel.TitleWidth(context) + 6 > region.Width) { continue; }
                int minimum = panel.Minimum(inner, context);
                int need = minimum + 2 + (chosen.Count > 0 ? 1 : 0);
                if (need > room) { continue; }
                chosen.Add((panel, minimum, panel.Desired(inner, context)));
                room -= need;
            }
            void Grow() {
                for (int i = 0; i < chosen.Count && room > 0; i++) {
                    int grow = Math.Min(room, chosen[i].Desired - chosen[i].Rows);
                    if (grow <= 0) { continue; }
                    chosen[i] = (chosen[i].Panel, chosen[i].Rows + grow, chosen[i].Desired);
                    room -= grow;
                }
            }
            Grow();
            // A panel left with less than half of what it wants takes the rows of the lowest-priority panel below it.
            for (int i = 0; i < chosen.Count; i++) {
                while (chosen[i].Rows < Math.Max(chosen[i].Panel.MinHeight, chosen[i].Desired / 2) && chosen.Count > i + 1) {
                    room += chosen[chosen.Count - 1].Rows + 3;
                    chosen.RemoveAt(chosen.Count - 1);
                    Grow();
                }
            }
            int y = 0;
            foreach (var entry in chosen.OrderBy(c => c.Panel.Order).ThenByDescending(c => c.Panel.Priority)) {
                int height = entry.Rows + 2;
                DrawBox(region.Sub(0, y, region.Width, height), entry.Panel, context);
                y += height + 1;
            }
        }

        private static void DrawBox(Region region, BoardPanel panel, RenderContext context) {
            string? caption = panel.Caption;
            // The title always shows whole; the caption gives way when both do not fit in the top border.
            if (caption != null && panel.TitleWidth(context) + DisplayWidth.Measure(caption) + 10 > region.Width) { caption = null; }
            Layout.Panel box = new Layout.Panel(panel.Content, Markup.Escape(panel.Title)) { HeaderRight = caption == null ? null : Markup.Escape(caption) };
            box.Render(region, context);
        }

        private static StackedBar Results(BoardFrame frame) {
            StackedBar bar = new StackedBar("run-board-results");
            foreach (StatusKind outcome in frame.Columns) {
                int count = frame.All.Count(outcome);
                if (count == 0 && outcome != StatusKind.Pass) { continue; }
                bar.Add(StatusWord(outcome), count, outcome.ToToken(), outcome.ToString());
            }
            return bar;
        }

        private static string StatusWord(StatusKind outcome) {
            switch (outcome) {
                case StatusKind.Pass: return "passed";
                case StatusKind.Fail: return "failed";
                case StatusKind.Error: return "errored";
                case StatusKind.Warn: return "warnings";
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
                rows.Add(ItemLine(item, context, glyph: true, target: true), NumberFormat.Duration(item.Duration), ThemeToken.Muted);
            }
            return rows;
        }

        private IWidget FixFirst(BoardFrame frame, RenderContext context) {
            BoardRows rows = new BoardRows();
            foreach (RunItemSnapshot item in frame.Problems.Take(10)) {
                bool rated = item.Severity.HasValue && item.Severity <= Severity.Low;
                string right = rated ? StatusScale.Marker(item.Severity!.Value, context.Glyphs.Tier) + " " + StatusScale.Word(item.Severity.Value) : string.Empty;
                rows.Add(ItemLine(item, context, glyph: true, target: true), right, rated ? SeverityBarRole(item.Severity!.Value) : ThemeToken.Muted);
            }
            return rows;
        }

        private static StyledLine ItemLine(RunItemSnapshot item, RenderContext context, bool glyph, bool target) {
            List<TextSpan> spans = new List<TextSpan>();
            if (glyph) { spans.Add(new TextSpan(context.Glyphs.StatusSymbol(item.Status) + " ", context.Style(item.Status))); }
            spans.Add(new TextSpan(item.Item.Label, context.Style(ThemeToken.Text)));
            if (target && item.Item.Target.Length > 0) { spans.Add(new TextSpan("  " + item.Item.Target, context.Style(ThemeToken.Muted))); }
            return new StyledLine(spans);
        }

        // The share of finished items that passed after each completion, sampled so the line keeps its shape.
        private static (IWidget Chart, string Now) PassRate(BoardFrame frame) {
            LineChart chart = new LineChart("run-board-pass-rate") { Maximum = 100, Unit = "%", Height = 8 };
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
            chart.Minimum = rates.Count == 0 ? 0 : Math.Max(0, Math.Floor(Math.Min(settled.Min(), 99) / 10) * 10);
            int step = Math.Max(1, rates.Count / 200);
            for (int i = 0; i < rates.Count; i += step) { chart.GetOrAddSeries("pass rate", ThemeToken.Series2).Add(rates[i], chart.Capacity); }
            if (rates.Count > 0 && (rates.Count - 1) % step != 0) { chart.GetOrAddSeries("pass rate", ThemeToken.Series2).Add(rates[rates.Count - 1], chart.Capacity); }
            return (chart, rates.Count == 0 ? "--" : Math.Round(rates[rates.Count - 1]).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%");
        }

        private static IWidget TimePerItem(BoardFrame frame) {
            ScatterPlot plot = new ScatterPlot("run-board-time") { Height = 9, StartLabel = "first", EndLabel = "latest" };
            plot.ValueFormat = value => NumberFormat.Duration(TimeSpan.FromSeconds(value));
            foreach (RunItemSnapshot item in frame.Ran) {
                plot.Add(item.CompletionOrder, item.Duration.TotalSeconds, item.Status == StatusKind.Pass ? ThemeToken.Series1 : item.Status.ToToken());
            }
            return plot;
        }

        // Rows of a left line and a right value; the values share one right-aligned column.
        private sealed class BoardRows : IWidget {
            private readonly List<(StyledLine Left, string Right, ThemeToken Role)> _rows = new List<(StyledLine, string, ThemeToken)>();
            internal void Add(StyledLine left, string right, ThemeToken role) => _rows.Add((left, right, role));
            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(_rows.Count, constraints.MaxHeight));
            public void Render(Region region, RenderContext context) {
                int rightWidth = _rows.Count == 0 ? 0 : _rows.Max(r => DisplayWidth.Measure(r.Right));
                for (int i = 0; i < _rows.Count && i < region.Height; i++) {
                    int leftWidth = Math.Max(1, region.Width - (rightWidth > 0 ? rightWidth + 2 : 0));
                    region.Write(0, i, TextWrapper.Truncate(_rows[i].Left, leftWidth, context.Ellipsis));
                    if (_rows[i].Right.Length > 0) {
                        region.Write(region.Width - DisplayWidth.Measure(_rows[i].Right), i, _rows[i].Right, context.Style(_rows[i].Role));
                    }
                }
            }
        }
    }
}
