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

        private static string Separator(RenderContext context) => context.Glyphs.Tier == GlyphTier.Ascii ? " | " : " · ";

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
            // Durations past the ladder count in its last bucket.
            int top = ladder.FindIndex(edge => edge > max);
            if (top < 0) { top = ladder.Count - 1; }
            // The first bucket starts at the fastest item's rung, so the bars spread over the range the items took.
            double fastest = seconds.Where(s => s > 0).DefaultIfEmpty(max).Min();
            int bottom = Math.Min(top - 1, Math.Max(Math.Max(0, top - most + 1), Math.Max(0, ladder.FindLastIndex(edge => edge <= fastest))));
            // Values under the first edge count in the first bucket, so no bucket is spent below the fastest item.
            List<double> edges = ladder.Skip(bottom).Take(Math.Max(2, top - bottom + 1)).ToList();
            Histogram histogram = new Histogram(edges, "run-board-durations") { Height = Math.Max(2, bars), Role = ThemeToken.Series1 };
            histogram.EdgeFormat = value => NumberFormat.Duration(TimeSpan.FromSeconds(value));
            foreach (double value in seconds) { histogram.Add(value); }
            return histogram;
        }

        // One cell per item. When the items do not fit in the rows, each cell stands for a few neighbouring items and shows
        // the worst of them, so a failure never disappears from the strip.
        private static int ItemsPerCell(int total, int width, int rows) => Math.Max(1, (total + width * rows - 1) / Math.Max(1, width * rows));

        private static int StripRows(int total, int width, int rows) {
            int cells = (total + ItemsPerCell(total, width, rows) - 1) / ItemsPerCell(total, width, rows);
            return Math.Max(1, (cells + width - 1) / width);
        }

        // The cells follow the lanes: a group folded into the skipped line has no cells, so every cell is work that ran,
        // runs or waits.
        private static List<StatusKind> StripStates(BoardFrame frame) {
            HashSet<RunItemSnapshot> folded = new HashSet<RunItemSnapshot>(frame.Collapsed.SelectMany(g => g.Items));
            return frame.Snapshot.Items.Where(i => !folded.Contains(i)).Select(i => i.Status).ToList();
        }

        private static CellMap Strip(BoardFrame frame, int width, int rows) {
            CellMap map = new CellMap("run-board-cells") { Gap = 0, Blocks = true, ShowLegend = false, SpinRunning = false };
            List<StatusKind> states = StripStates(frame);
            int per = ItemsPerCell(states.Count, width, rows);
            for (int i = 0; i < states.Count; i += per) {
                map.Add(per == 1 ? states[i] : RunDashboard.Worst(states.Skip(i).Take(per)));
            }
            return map;
        }
        private static string Eta(RunSnapshot snapshot) {
            if (snapshot.IsFinished || snapshot.Done == snapshot.Total) { return "done in " + NumberFormat.Duration(snapshot.Elapsed); }
            TimeSpan? remaining = snapshot.Remaining;
            // Before the moving rate settles, the average so far gives the estimate.
            if (!remaining.HasValue && snapshot.Done > 0 && snapshot.Elapsed > TimeSpan.Zero) {
                remaining = NumberFormat.Seconds(snapshot.Elapsed.TotalSeconds / snapshot.Done * (snapshot.Total - snapshot.Done));
            }
            return "ETA " + (remaining.HasValue ? NumberFormat.Remaining(remaining.Value) : "--");
        }

        // A widget drawn by one of the board's methods, so the dashboard's layout places it like any other.
        private sealed class Drawn : IWidget {
            private readonly Action<Region, RenderContext> _render;
            private readonly int _rows;
            internal Drawn(int rows, Action<Region, RenderContext> render) { _rows = rows; _render = render; }
            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, constraints.IsHeightUnbounded ? _rows : Math.Min(_rows, constraints.MaxHeight));
            public void Render(Region region, RenderContext context) => _render(region, context);
        }

        // A widget built for the width it is measured or drawn at.
        private sealed class Sized : IWidget {
            private readonly Func<int, IWidget> _build;
            internal Sized(Func<int, IWidget> build) { _build = build; }
            public Size Measure(Constraints constraints, RenderContext context) => _build(constraints.MaxWidth).Measure(constraints, context);
            public void Render(Region region, RenderContext context) => _build(region.Width).Render(region, context);
        }

        private string LaneState(BoardGroup lane, RenderContext context) {
            if (lane.Running > 0) { return lane.Running.ToString("N0", context.Culture) + " running"; }
            if (lane.Done == lane.Items.Length) { return "done"; }
            return lane.Done == 0 ? "waiting" : "queued";
        }

        // The running items with their full titles, then the most recently finished ones, newest first.
        private string RunningTitle(BoardFrame frame, RenderContext context) {
            int running = frame.Running.Length;
            return running > 0
                ? context.Own("Running · ") + (Workers > 0 ? running.ToString("N0", context.Culture) + " of " + Workers.ToString("N0", context.Culture) + " workers busy" : running.ToString("N0", context.Culture) + " " + ItemsLabel)
                : frame.Snapshot.IsFinished || frame.Snapshot.Done == frame.Snapshot.Total ? "Latest results" : "Waiting for work";
        }

        private void RenderRunning(Region region, BoardFrame frame, RenderContext context) {
            if (region.Height <= 0) { return; }
            int running = frame.Running.Length;
            int rows = region.Height;
            List<(StyledLine Left, string Right, Style RightStyle)> lines = new List<(StyledLine, string, Style)>();
            Style muted = context.Style(ThemeToken.Muted);
            string separator = Separator(context);
            int shownRunning = Math.Min(running, running > rows ? Math.Max(0, rows - 1) : rows);
            for (int i = 0; i < shownRunning; i++) {
                RunItemSnapshot item = frame.Running[i];
                List<TextSpan> spans = new List<TextSpan> {
                    new TextSpan(context.Spinner(item.Index) + " ", context.Style(ThemeToken.Running)),
                    new TextSpan(item.Item.Label, context.Style(ThemeToken.Strong))
                };
                if (item.Item.Target.Length > 0) { spans.Add(new TextSpan("  " + item.Item.Target, muted)); }
                if (item.Label.Length > 0) { spans.Add(new TextSpan(separator + item.Label, muted)); }
                lines.Add((new StyledLine(spans), NumberFormat.Duration(item.Duration), context.Style(ThemeToken.Running)));
            }
            if (running > shownRunning && rows > 0) {
                lines.Add((StyledLine.From("+" + (running - shownRunning).ToString("N0", context.Culture) + " more running", muted), string.Empty, muted));
            }
            for (int i = frame.Finished.Length - 1; i >= 0 && lines.Count < rows; i--) {
                RunItemSnapshot item = frame.Finished[i];
                // Skipped and deliberately not run items are counted in the lanes; the list keeps what actually ran.
                if (item.Status == StatusKind.Skip || item.Status == StatusKind.NotRun) { continue; }
                bool problem = RunDashboard.IsProblem(item.Status);
                List<TextSpan> spans = new List<TextSpan> {
                    new TextSpan(context.Glyphs.StatusSymbol(item.Status) + " ", context.Style(item.Status)),
                    new TextSpan(item.Item.Label, problem ? context.Style(ThemeToken.Text) : muted)
                };
                if (item.Item.Target.Length > 0) { spans.Add(new TextSpan("  " + item.Item.Target, muted)); }
                if (problem && item.Detail.Length > 0) { spans.Add(new TextSpan(separator + item.Detail.Replace("\r", " ").Replace("\n", " "), muted)); }
                lines.Add((new StyledLine(spans), NumberFormat.Duration(item.Duration), muted));
            }
            int rightWidth = lines.Count == 0 ? 0 : lines.Max(l => DisplayWidth.Measure(l.Right));
            for (int i = 0; i < lines.Count && i < rows; i++) {
                int leftWidth = Math.Max(1, region.Width - (rightWidth > 0 ? rightWidth + 2 : 0));
                region.Write(0, i, TextWrapper.Truncate(lines[i].Left, leftWidth, context.Ellipsis));
                if (lines[i].Right.Length > 0) {
                    region.Write(region.Width - DisplayWidth.Measure(lines[i].Right), i, lines[i].Right, lines[i].RightStyle);
                }
            }
        }
    }
}
