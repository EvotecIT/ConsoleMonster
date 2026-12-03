using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    public sealed partial class RunBoard {
        // The outcomes in column order; passed always has a column, the others once any item has them.
        private static readonly StatusKind[] Outcomes = { StatusKind.Pass, StatusKind.Fail, StatusKind.Error, StatusKind.Warn, StatusKind.Investigate, StatusKind.Skip, StatusKind.NotRun };

        // The state one frame draws, read once from the snapshot.
        private sealed class BoardFrame {
            internal BoardFrame(RunSnapshot snapshot, RenderContext context) {
                Snapshot = snapshot;
                RunItemSnapshot[] items = snapshot.Items.ToArray();
                Running = items.Where(i => i.Status == StatusKind.Running).OrderByDescending(i => i.Duration).ThenBy(i => i.Index).ToArray();
                Finished = items.Where(i => i.CompletionOrder > 0).OrderBy(i => i.CompletionOrder).ToArray();
                Ran = Finished.Where(i => i.Status != StatusKind.Skip && i.Status != StatusKind.NotRun).ToArray();
                Problems = items.Where(i => RunDashboard.IsProblem(i.Status)).OrderBy(i => RunDashboard.ProblemRank(i.Status))
                    .ThenBy(RunDashboard.SeverityRank).ThenByDescending(i => i.CompletionOrder).ToArray();
                Columns = Outcomes.Where(o => o == StatusKind.Pass || items.Any(i => i.Status == o)).ToArray();
                foreach (IGrouping<string, RunItemSnapshot> group in items.Where(i => i.Item.Group.Length > 0).GroupBy(i => i.Item.Group)) {
                    BoardGroup lane = new BoardGroup(group.Key, group.ToArray());
                    (lane.Idle ? Collapsed : Groups).Add(lane);
                }
                All = new BoardGroup(string.Empty, items);
            }
            internal RunSnapshot Snapshot { get; }
            internal RunItemSnapshot[] Running { get; }
            internal RunItemSnapshot[] Finished { get; }
            // The finished items that ran: their durations and outcomes feed the charts.
            internal RunItemSnapshot[] Ran { get; }
            internal RunItemSnapshot[] Problems { get; }
            internal StatusKind[] Columns { get; }
            internal List<BoardGroup> Groups { get; } = new List<BoardGroup>();
            // Groups with nothing to do: every item skipped or deliberately not run.
            internal List<BoardGroup> Collapsed { get; } = new List<BoardGroup>();
            internal BoardGroup All { get; }
        }

        private sealed class BoardGroup {
            internal BoardGroup(string name, RunItemSnapshot[] items) {
                Name = name;
                Items = items;
                foreach (RunItemSnapshot item in items) {
                    if (RunTracker.IsTerminal(item.Status)) { Done++; }
                    if (item.Status == StatusKind.Running) { Running++; }
                    Counts.TryGetValue(item.Status, out int count);
                    Counts[item.Status] = count + 1;
                }
                Idle = items.Length > 0 && items.All(i => i.Status == StatusKind.Skip || i.Status == StatusKind.NotRun);
            }
            internal string Name { get; }
            internal RunItemSnapshot[] Items { get; }
            internal int Done { get; }
            internal int Running { get; }
            internal bool Idle { get; }
            internal Dictionary<StatusKind, int> Counts { get; } = new Dictionary<StatusKind, int>();
            internal int Count(StatusKind status) => Counts.TryGetValue(status, out int count) ? count : 0;
        }

        private bool Has(RunBoardParts part) => (Parts & part) == part;

        private bool HasChart => HeaderChart != null || Has(RunBoardParts.Durations);

        // The work area, top to bottom: header, stage track, lanes, cells, running work and rows of boxed panels. Fixed
        // parts keep their rows first; boxes take what the running work can spare; blank rows separate parts with room.
        private void RenderWork(Region region, BoardFrame frame, List<BoardPanel> boxPanels, int maxBoxRows, bool compact, RenderContext context) {
            int width = region.Width;
            int header = compact ? 1 : HeaderHeight(width, context);
            int stage = Stages == null ? 0 : Math.Max(1, Math.Min(2, Stages.Measure(new Constraints(width), context).Height));
            int lanes = 1 + frame.Groups.Count + (frame.Collapsed.Count > 0 ? 1 : 0);
            int perRow = Math.Max(1, width);
            int cells = Has(RunBoardParts.Cells) && frame.Snapshot.Total > 0 ? Math.Min(compact ? 1 : 3, (frame.Snapshot.Total + perRow - 1) / perRow) : 0;
            // Cells that stand for several items can need fewer rows than the cap.
            if (cells > 0) { cells = StripRows(frame.Snapshot.Total, perRow, cells); }
            // The running list keeps its title and up to four running items (or recent results); panels come before the rest.
            int runningMin = 1 + Math.Max(1, Math.Max(Math.Min(frame.Running.Length, 4) + (frame.Running.Length > 4 ? 1 : 0), Math.Min(3, frame.Finished.Length)));
            int room = region.Height - header - stage - lanes - cells - runningMin;
            if (room < 0 && cells > 1) { int cut = Math.Min(cells - 1, -room); cells -= cut; room += cut; }
            if (room < 0 && !compact && header > 1) { room += header - 1; header = 1; compact = true; }
            if (room < 0) { int cut = Math.Min(lanes - 1, -room); lanes -= cut; room += cut; }
            // Rows of boxes, highest priority first, each holding as many panels as fit at their minimum width and height.
            List<List<BoardPanel>> rows = new List<List<BoardPanel>>();
            List<int> rowHeights = new List<int>();
            List<BoardPanel> waiting = boxPanels.OrderByDescending(p => p.Priority).ThenBy(p => p.Order).ToList();
            while (rows.Count < maxBoxRows && waiting.Count > 0) {
                int most = Math.Max(1, Math.Min(waiting.Count, (width + 1) / (MinimumBoxWidth + 1)));
                List<BoardPanel>? placed = null;
                int placedHeight = 0;
                for (int count = most; count >= 1 && placed == null; count--) {
                    int[] widths = BoxWidths(count, width);
                    List<BoardPanel> row = waiting.Where(p => p.TitleWidth(context) + 6 <= widths[0]).Take(count).ToList();
                    if (row.Count < count) { continue; }
                    int desired = 0, minimum = 0;
                    for (int i = 0; i < row.Count; i++) {
                        desired = Math.Max(desired, row[i].Desired(widths[i] - 4, context) + 2);
                        minimum = Math.Max(minimum, row[i].Minimum(widths[i] - 4, context) + 2);
                    }
                    if (minimum > room) { continue; }
                    placed = row;
                    placedHeight = Math.Max(minimum, Math.Min(Math.Min(desired, Math.Max(6, region.Height / 4)), room));
                }
                if (placed == null) { break; }
                foreach (BoardPanel panel in placed) { waiting.Remove(panel); }
                rows.Add(placed);
                rowHeights.Add(placedHeight);
                room -= placedHeight;
            }
            // Blank rows go under the header, before the cells, before the running work and before each row of boxes.
            int slots = 2 + (cells > 0 ? 1 : 0) + rows.Count;
            int gaps = room >= slots + 2 ? slots : 0;
            room -= gaps;
            int running = runningMin + Math.Max(0, room);
            int y = 0;
            void Gap() { if (gaps > 0) { y++; gaps--; } }
            if (compact) { CompactHeader(region.Sub(0, y, width, 1), frame, context); }
            else { RenderHeader(region.Sub(0, y, width, header), frame, context); }
            y += header;
            Gap();
            if (stage > 0) {
                Stages!.Render(region.Sub(0, y, width, stage), context);
                y += stage;
            }
            RenderLanes(region.Sub(0, y, width, lanes), frame, context);
            y += lanes;
            if (cells > 0) {
                Gap();
                Strip(frame, width, cells).Render(region.Sub(0, y, width, cells), context);
                y += cells;
            }
            Gap();
            RenderRunning(region.Sub(0, y, width, running), frame, context);
            y += running;
            for (int r = 0; r < rows.Count; r++) {
                Gap();
                List<BoardPanel> row = rows[r].OrderBy(p => p.Order).ToList();
                int[] widths = BoxWidths(row.Count, width);
                int x = 0;
                for (int i = 0; i < row.Count; i++) {
                    DrawBox(region.Sub(x, y, widths[i], rowHeights[r]), row[i], context);
                    x += widths[i] + 1;
                }
                y += rowHeights[r];
            }
        }

        private const int MinimumBoxWidth = 40;

        private static int[] BoxWidths(int count, int width) {
            int[] widths = new int[count];
            int share = (width - (count - 1)) / count;
            int extra = (width - (count - 1)) - share * count;
            for (int i = 0; i < count; i++) { widths[i] = share + (i < extra ? 1 : 0); }
            return widths;
        }

        private int HeaderHeight(int width, RenderContext context) {
            int left = Wordmark != null ? Math.Max(1, Math.Min(5, Wordmark.Measure(new Constraints(Math.Max(1, width / 2)), context).Height)) : 1;
            if (MetaLine(context).Width > 0) { left++; }
            return HasChart ? Math.Max(4, Math.Min(6, left)) : Math.Min(6, left);
        }

        private StyledLine MetaLine(RenderContext context) {
            List<TextSpan> spans = new List<TextSpan>();
            if (!string.IsNullOrEmpty(Version)) { spans.Add(new TextSpan(Version!, context.Style(ThemeToken.Text))); }
            if (!string.IsNullOrEmpty(Subtitle)) {
                if (spans.Count > 0) { spans.Add(new TextSpan(Separator(context), context.Style(ThemeToken.Muted))); }
                spans.Add(new TextSpan(Subtitle!, context.Style(ThemeToken.Muted)));
            }
            return new StyledLine(spans);
        }

        private static string Separator(RenderContext context) => context.Glyphs.Tier == GlyphTier.Ascii ? " | " : " · ";

        private void RenderHeader(Region region, BoardFrame frame, RenderContext context) {
            StyledLine meta = MetaLine(context);
            int leftWidth;
            if (Wordmark != null) {
                Size size = Wordmark.Measure(new Constraints(Math.Max(1, region.Width / 2)), context);
                int rows = Math.Min(size.Height, region.Height - (meta.Width > 0 ? 1 : 0));
                Wordmark.Render(region.Sub(0, 0, Math.Min(size.Width, region.Width / 2), Math.Max(0, rows)), context);
                leftWidth = Math.Max(size.Width, meta.Width);
            } else {
                string title = TextWrapper.Truncate(Title, region.Width / 2, context.Ellipsis);
                region.Write(0, 0, title, context.Style(ThemeToken.Accent).With(TextDecoration.Bold));
                leftWidth = Math.Max(DisplayWidth.Measure(title), meta.Width);
            }
            leftWidth = Math.Min(leftWidth, region.Width / 2);
            if (meta.Width > 0) { region.Write(0, region.Height - 1, TextWrapper.Truncate(meta, leftWidth, context.Ellipsis)); }
            int x = leftWidth + 3;
            int chartWidth = region.Width - x;
            if (!HasChart || chartWidth < 24 || region.Height < 3) { return; }
            Region chart = region.Sub(x, 0, chartWidth, region.Height);
            IWidget widget = HeaderChart != null ? HeaderChart(frame.Snapshot) : DurationHistogram(frame, chart.Height - 2, chartWidth, context);
            widget.Render(chart.Sub(0, 0, chart.Width, chart.Height - 1), context);
            string rate = Rate(frame.Snapshot);
            RunItemSnapshot? longest = frame.Ran.OrderByDescending(i => i.Duration).FirstOrDefault();
            string right = rate + (longest != null ? Separator(context) + "longest " + NumberFormat.Duration(longest.Duration) : string.Empty);
            Style muted = context.Style(ThemeToken.Muted);
            int rightWidth = DisplayWidth.Measure(right);
            if (HeaderChart == null) {
                string caption = "time per " + Singular(ItemsLabel);
                if (DisplayWidth.Measure(caption) + rightWidth + 2 <= chart.Width) { chart.Write(0, chart.Height - 1, caption, muted); }
            }
            chart.Write(Math.Max(0, chart.Width - rightWidth), chart.Height - 1, TextWrapper.Truncate(right, chart.Width, context.Ellipsis), muted);
        }

        private static string Singular(string plural) => plural.EndsWith("s", StringComparison.Ordinal) && plural.Length > 1 ? plural.Substring(0, plural.Length - 1) : plural;

        // Throughput in the unit that keeps a readable number: per second, or per minute for slow runs.
        private string Rate(RunSnapshot snapshot) {
            double rate = snapshot.Rate;
            if (rate <= 0 && snapshot.Done > 0 && snapshot.Elapsed > TimeSpan.Zero) { rate = snapshot.Done / snapshot.Elapsed.TotalSeconds; }
            return rate >= 0.5
                ? rate.ToString("0.0", CultureInfo.InvariantCulture) + " " + ItemsLabel + "/s"
                : (rate * 60).ToString("0.0", CultureInfo.InvariantCulture) + " " + ItemsLabel + "/min";
        }

        // A histogram of finished durations on a 1-2-5 ladder of bucket edges (10ms, 20ms, 50ms, 100ms…), which keeps the
        // fast and the slow items apart and labels its edges with round values.
        private IWidget DurationHistogram(BoardFrame frame, int bars, int width, RenderContext context) {
            double[] seconds = frame.Ran.Select(i => i.Duration.TotalSeconds).ToArray();
            if (seconds.Length == 0) {
                return RunDashboard.Line("waiting for the first finished " + Singular(ItemsLabel), ThemeToken.Muted);
            }
            double max = Math.Max(0.01, seconds.Max());
            int most = Math.Max(3, Math.Min(14, width / 5));
            List<double> ladder = new List<double>();
            for (double decade = 0.001; decade < 1e7; decade *= 10) {
                foreach (double step in new[] { 1.0, 2.0, 5.0 }) { ladder.Add(decade * step); }
            }
            int top = ladder.FindIndex(edge => edge > max);
            // The first bucket starts at the fastest item's rung, so the bars spread over the range the items took.
            double fastest = seconds.Where(s => s > 0).DefaultIfEmpty(max).Min();
            int bottom = Math.Max(Math.Max(0, top - most + 1), Math.Max(0, ladder.FindLastIndex(edge => edge <= fastest)));
            // Values under the first edge count in the first bucket, so no bucket is spent below the fastest item.
            List<double> edges = ladder.Skip(bottom).Take(Math.Max(2, top - bottom + 1)).ToList();
            Histogram histogram = new Histogram(edges, "run-board-durations") { Height = Math.Max(2, bars), Role = ThemeToken.Series1 };
            histogram.EdgeFormat = value => NumberFormat.Duration(TimeSpan.FromSeconds(value));
            foreach (double value in seconds) { histogram.Add(value); }
            return histogram;
        }

        private void CompactHeader(Region region, BoardFrame frame, RenderContext context) {
            List<TextSpan> spans = new List<TextSpan> { new TextSpan(Title, context.Style(ThemeToken.Accent).With(TextDecoration.Bold)) };
            StyledLine meta = MetaLine(context);
            if (meta.Width > 0) { spans.Add(new TextSpan("  ")); spans.AddRange(meta); }
            string right = Rate(frame.Snapshot) + Separator(context) + Eta(frame.Snapshot);
            int rightWidth = DisplayWidth.Measure(right);
            region.Write(0, 0, TextWrapper.Truncate(new StyledLine(spans), Math.Max(1, region.Width - rightWidth - 2), context.Ellipsis));
            region.Write(region.Width - rightWidth, 0, right, context.Style(ThemeToken.Muted));
        }

        // One cell per item. When the items do not fit in the rows, each cell stands for a few neighbouring items and shows
        // the worst of them, so a failure never disappears from the strip.
        private static int ItemsPerCell(int total, int width, int rows) => Math.Max(1, (total + width * rows - 1) / Math.Max(1, width * rows));

        private static int StripRows(int total, int width, int rows) {
            int cells = (total + ItemsPerCell(total, width, rows) - 1) / ItemsPerCell(total, width, rows);
            return Math.Max(1, (cells + width - 1) / width);
        }

        private static CellMap Strip(BoardFrame frame, int width, int rows) {
            CellMap map = new CellMap("run-board-cells") { Gap = 0, Blocks = true, ShowLegend = false, SpinRunning = false };
            IReadOnlyList<StatusKind> states = frame.Snapshot.States;
            int per = ItemsPerCell(states.Count, width, rows);
            for (int i = 0; i < states.Count; i += per) {
                map.Add(per == 1 ? states[i] : RunDashboard.Worst(states.Skip(i).Take(per)));
            }
            return map;
        }
    }
}
