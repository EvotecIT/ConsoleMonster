using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    public sealed partial class RunBoard {
        private const int RailFrom = 140;
        private const int BoxesFrom = 100;
        private const int MinimumBoxWidth = 40;
        private const int FullStripFrom = 36;

        // The board for one frame, built from the snapshot out of the dashboard parts: a Dashboard (header bar, body,
        // footer), Panels, Lanes, a CellMap, the charts, Columns for the rail and the insight row, and Rows that drop
        // panels by priority when the height is short.
        private Dashboard Compose(BoardFrame frame, int width, int height, RenderContext context) {
            int inner = Math.Max(1, width - 2);
            List<BoardPanel> panels = BuildPanels(frame, context);
            IWidget body;
            if (width >= RailFrom) {
                int rail = Math.Max(44, Math.Min(64, width * 34 / 100));
                int work = inner - rail - 2;
                Rows railRows = new Rows { DropByPriority = true };
                foreach (BoardPanel panel in panels.Where(p => p.Placement == RunBoardPlacement.Rail).OrderBy(p => p.Order).ThenByDescending(p => p.Priority)) {
                    if (panel.TitleWidth + 6 <= rail) { railRows.Add(panel.Box(rail, context)); }
                }
                body = new Columns { Gap = 2 }
                    .Add(Work(frame, work, height, panels.Where(p => p.Placement == RunBoardPlacement.Insights).ToList(), 1, false, context, 32), LayoutSize.Fraction(1))
                    .Add(railRows, LayoutSize.Fixed(rail));
            } else if (width >= BoxesFrom) {
                body = Work(frame, inner, height, panels, 2, false, context);
            } else {
                body = Work(frame, inner, height, panels.Where(p => p.Kind == RunBoardParts.Results).ToList(), 1, true, context);
            }
            Dashboard dashboard = new Dashboard(Markup.Escape(Title), new Padding(body, 1, 0, 1, 0), "run-board") {
                Subtitle = string.IsNullOrEmpty(Subtitle) ? null : Markup.Escape(Subtitle!),
                Detail = Markup.Escape(Progress(frame.Snapshot, context)),
                Status = !frame.Snapshot.IsFinished ? StatusKind.Running
                    : frame.Problems.Any(p => p.Status == StatusKind.Fail || p.Status == StatusKind.Error) ? StatusKind.Fail
                    : frame.Problems.Any(p => p.Status == StatusKind.Warn || p.Status == StatusKind.Investigate) ? StatusKind.Warn : StatusKind.Pass,
                MinimumSize = new Size(MinimumWidth, MinimumHeight)
            };
            if (Dashboard.ShowKeys) { foreach (KeyHint hint in RunKeys()) { dashboard.FooterHints.Add(hint); } }
            foreach (FooterSegment segment in Footer) { dashboard.FooterSegments.Add(segment); }
            return dashboard;
        }

        // The run's keys with their current state, as the inline dashboard shows them; ? spells out what each key does.
        // The footer leaves key hints out of a final frame.
        private IEnumerable<KeyHint> RunKeys() {
            RunDashboard run = Dashboard;
            yield return new KeyHint("p", run.ShowHelp ? "pause/resume log" : run.LogPaused ? "log paused" : "log");
            yield return new KeyHint("f", run.ShowHelp ? "problems only" : run.ProblemsOnly ? "problems" : "all");
            yield return new KeyHint("g", "groups");
            yield return new KeyHint("?", "help");
        }

        // "200/300 · 66% · ETA 27s": the header bar's detail, beside the status and the clock.
        private static string Progress(RunSnapshot snapshot, RenderContext context) {
            int percent = snapshot.Total > 0 ? 100 * snapshot.Done / snapshot.Total : 100;
            return snapshot.Done.ToString("N0", context.Culture) + "/" + snapshot.Total.ToString("N0", context.Culture) + context.Own(" · ") + percent + context.Own("% · ") + Eta(snapshot);
        }

        // The work area: the wordmark and its chart, the stage track, the groups with their cells, the running work and
        // rows of boxed panels. The running work takes the height the others leave; panels go first when it is short.
        private IWidget Work(BoardFrame frame, int width, int height, List<BoardPanel> boxes, int maxBoxRows, bool compact, RenderContext context, int minimumBox = MinimumBoxWidth) {
            // Panels stack border to border; the rows a gap would take go to the running work.
            Rows rows = new Rows { DropByPriority = true };
            if (!compact) {
                IWidget? header = Header(frame, width, context);
                if (header != null) { rows.Add(new Prioritized(new Padding(header, 0, 0, 0, 1), 60, header.Measure(new Constraints(width), context).Height + 1, width)); }
            }
            if (Stages != null) { rows.Add(new Prioritized(Stages, 90, 1, Math.Min(width, 20))); }
            rows.Add(Groups(frame, width, compact || height < FullStripFrom, context));
            int running = Math.Max(1, frame.Running.Length) + Math.Min(6, frame.Ran.Length);
            // The running work keeps a few items (and a "+N more" line), more on a taller terminal, before lower panels
            // stay; it grows into whatever height is left.
            int shown = Math.Min(compact ? 2 : Math.Max(3, (height - 24) / 2), Math.Max(1, frame.Running.Length));
            rows.Add(new Panel(new Drawn(running, (region, ctx) => RenderRunning(region, frame, ctx)), Markup.Escape(RunningTitle(frame, context))), LayoutSize.Fraction(1, 2 + shown + (frame.Running.Length > shown ? 1 : 0)));
            List<BoardPanel> waiting = boxes.OrderByDescending(p => p.Priority).ThenBy(p => p.Order).ToList();
            waiting.RemoveAll(p => p.TitleWidth + 6 > width);
            for (int r = 0; r < maxBoxRows && waiting.Count > 0; r++) {
                // The most important panel waiting sets how many boxes share the row: a long title gets a wider box.
                int count = Math.Max(1, Math.Min(waiting.Count, (width + 1) / (minimumBox + 1)));
                while (count > 1 && waiting[0].TitleWidth + 6 > (width - (count - 1)) / count) { count--; }
                int boxWidth = (width - (count - 1)) / count;
                List<BoardPanel> row = waiting.Where(p => p.TitleWidth + 6 <= boxWidth).Take(count).ToList();
                if (row.Count == 0) { break; }
                foreach (BoardPanel panel in row) { waiting.Remove(panel); }
                Columns columns = new Columns { Gap = 1 };
                IWidget[] boxed = row.OrderBy(p => p.Order).Select(p => p.Box(boxWidth, context)).ToArray();
                foreach (IWidget box in boxed) { columns.Add(box, LayoutSize.Fraction(1)); }
                // A row of boxes is as tall as its tallest panel and shows whole or not at all.
                int tallest = boxed.Max(b => ((Prioritized)b).MinimumSize.Height);
                rows.Add(new Prioritized(columns, row.Max(p => p.Priority), tallest, width), LayoutSize.Auto);
            }
            return rows;
        }

        // The wordmark (or the title), the version under it, and the header chart beside it.
        private IWidget? Header(BoardFrame frame, int width, RenderContext context) {
            IWidget mark = Wordmark ?? new TextBlock("[accent bold]" + Markup.Escape(Title) + "[/]") { IsMarkup = true };
            Rows left = new Rows().Add(mark);
            if (!string.IsNullOrEmpty(Version)) { left.Add(RunDashboard.Line(Version!, ThemeToken.Muted)); }
            Size leftSize = left.Measure(new Constraints(Math.Max(1, width / 2)), context);
            int height = Math.Max(HasChart ? 4 : 1, Math.Min(6, leftSize.Height));
            int chartWidth = width - leftSize.Width - 3;
            if (!HasChart || chartWidth < 24) { return left; }
            IWidget chart = HeaderChart != null ? HeaderChart(frame.Snapshot) : DurationHistogram(frame, height - 2, chartWidth, context);
            RunItemSnapshot? longest = frame.Ran.OrderByDescending(i => i.Duration).FirstOrDefault();
            string facts = Rate(frame.Snapshot) + (longest != null ? Separator(context) + "longest " + NumberFormat.Duration(longest.Duration) : string.Empty);
            Rows right = new Rows().Add(chart, LayoutSize.Fixed(height - 1))
                .Add(RunDashboard.Line((HeaderChart == null ? "time per " + Singular(ItemsLabel) + "   " : string.Empty) + facts, ThemeToken.Muted));
            return new Columns { Gap = 3 }.Add(left, LayoutSize.Fixed(leftSize.Width)).Add(right, LayoutSize.Fraction(1));
        }

        // The groups as lanes (progress, counts and what each is doing), skipped groups folded into one line, and one
        // cell per item under them.
        private IWidget Groups(BoardFrame frame, int width, bool compact, RenderContext context) {
            Rows content = new Rows();
            if (Dashboard.ShowGroups && frame.Groups.Count + frame.Collapsed.Count > 0) {
                Lanes lanes = new Lanes("run-board-groups") { MaxLabelWidth = 24, CollapseWhen = StatusKind.Skip, BoldActive = true, DimPending = true };
                foreach (BoardGroup group in frame.Groups.Concat(frame.Collapsed)) {
                    Lane lane = lanes.Add(group.Name, group.Name, group.Items.Length);
                    lane.Value = group.Done;
                    lane.Passed = group.Count(StatusKind.Pass);
                    lane.Failed = group.Count(StatusKind.Fail);
                    lane.Warned = group.Count(StatusKind.Warn);
                    lane.Skipped = group.Count(StatusKind.Skip);
                    lane.Errors = group.Count(StatusKind.Error);
                    lane.Investigate = group.Count(StatusKind.Investigate);
                    lane.NotRun = group.Count(StatusKind.NotRun);
                    lane.Status = group.Idle ? StatusKind.Skip : group.Running > 0 ? StatusKind.Running : group.Done < group.Items.Length ? StatusKind.Pending
                        : lane.Failed + lane.Errors > 0 ? StatusKind.Fail : lane.Warned + lane.Investigate > 0 ? StatusKind.Warn : StatusKind.Pass;
                    lane.Detail = LaneState(group, context);
                }
                content.Add(lanes);
            }
            int perRow = Math.Max(1, width - 4);
            int strip = StripStates(frame).Count;
            if (Has(RunBoardParts.Cells) && strip > 0) {
                int cells = StripRows(strip, perRow, Math.Min(compact ? 1 : 3, (strip + perRow - 1) / perRow));
                content.Add(Strip(frame, perRow, cells), LayoutSize.Fixed(cells));
            }
            int groups = frame.Groups.Count + frame.Collapsed.Count;
            Panel panel = new Panel(content, "Progress") { HeaderRight = groups > 0 ? groups.ToString("N0", context.Culture) + (groups == 1 ? " group" : " groups") : null };
            // The lanes show whole or the panel waits for a taller terminal; lower panels give way first.
            return new Prioritized(panel, 98, panel.Measure(new Constraints(width), context).Height, Math.Min(width, 20));
        }
    }
}
