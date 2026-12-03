using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    public sealed partial class RunBoard {
        // The overall row, one lane per group and one line for the groups with nothing to do. Every row shares one grid:
        // name, bar, done/total, percent, one column per outcome and the lane state, so the numbers line up.
        private void RenderLanes(Region region, BoardFrame frame, RenderContext context) {
            List<BoardGroup> lanes = Dashboard.ShowGroups ? frame.Groups : new List<BoardGroup>();
            int rows = region.Height;
            bool collapsedLine = Dashboard.ShowGroups && frame.Collapsed.Count > 0;
            int laneRows = Math.Max(0, rows - 1 - (collapsedLine ? 1 : 0));
            bool more = lanes.Count > laneRows;
            if (more) { laneRows = Math.Max(0, laneRows - 1); }
            string totalName = "Total";
            int nameWidth = Math.Min(28, Math.Max(DisplayWidth.Measure(totalName), lanes.Count == 0 ? 0 : lanes.Max(l => DisplayWidth.Measure(l.Name))));
            nameWidth = Math.Min(nameWidth, Math.Max(8, region.Width / 4));
            int digits = frame.Snapshot.Total.ToString("N0", context.Culture).Length;
            int doneWidth = digits * 2 + 1;
            int[] countWidths = frame.Columns.Select(c => 2 + Math.Max(1, frame.All.Count(c).ToString("N0", context.Culture).Length)).ToArray();
            string eta = Eta(frame.Snapshot);
            string[] states = lanes.Select(l => LaneState(l, context)).ToArray();
            int stateWidth = Math.Max(DisplayWidth.Measure(eta), states.Length == 0 ? 0 : states.Max(s => DisplayWidth.Measure(s)));
            bool percent = true;
            int Bar() => region.Width - nameWidth - 4 - doneWidth - (percent ? 5 : 0) - countWidths.Sum(w => w + 2) - (stateWidth > 0 ? stateWidth + 2 : 0);
            if (Bar() < 10) { stateWidth = 0; }
            if (Bar() < 10) { percent = false; }
            while (Bar() < 6 && countWidths.Length > 1) { countWidths = countWidths.Take(countWidths.Length - 1).ToArray(); }
            int barWidth = Math.Max(0, Bar());
            Style muted = context.Style(ThemeToken.Muted);

            void Row(int y, string name, Style nameStyle, BoardGroup group, string state, Style stateStyle) {
                int x = 0;
                region.Write(x, y, TextWrapper.Truncate(name, nameWidth, context.Ellipsis), nameStyle);
                x += nameWidth + 2;
                LaneBar(region, x, y, barWidth, group, context);
                x += barWidth + 2;
                string done = group.Done.ToString("N0", context.Culture) + "/" + group.Items.Length.ToString("N0", context.Culture);
                region.Write(x + doneWidth - DisplayWidth.Measure(done), y, done, context.Style(ThemeToken.Text));
                x += doneWidth;
                if (percent) {
                    string share = (group.Items.Length == 0 ? 100 : 100 * group.Done / group.Items.Length) + "%";
                    region.Write(x + 5 - share.Length, y, share, muted);
                    x += 5;
                }
                for (int c = 0; c < countWidths.Length; c++) {
                    x += 2;
                    StatusKind outcome = frame.Columns[c];
                    int count = group.Count(outcome);
                    string number = count.ToString("N0", context.Culture);
                    Style style = count == 0 ? muted : context.Style(outcome);
                    region.Write(x, y, context.Glyphs.StatusSymbol(outcome), style);
                    region.Write(x + countWidths[c] - number.Length, y, number, style);
                    x += countWidths[c];
                }
                if (stateWidth > 0) { region.Write(x + 2, y, TextWrapper.Truncate(state, stateWidth, context.Ellipsis), stateStyle); }
            }

            Row(0, totalName, context.Style(ThemeToken.Title), frame.All, eta, muted);
            int line = 1;
            for (int i = 0; i < laneRows && i < lanes.Count; i++) {
                BoardGroup lane = lanes[i];
                Style nameStyle = lane.Running > 0 ? context.Style(ThemeToken.Text).With(TextDecoration.Bold) : lane.Done == 0 ? muted : context.Style(ThemeToken.Text);
                Style stateStyle = lane.Running > 0 ? context.Style(ThemeToken.Running) : muted;
                Row(line++, lane.Name, nameStyle, lane, states[i], stateStyle);
            }
            if (more && line < rows) {
                region.Write(0, line++, "+" + (lanes.Count - laneRows).ToString("N0", context.Culture) + " more groups", muted);
            }
            if (collapsedLine && line < rows) {
                region.Write(0, line, TextWrapper.Truncate(CollapsedLine(frame.Collapsed, context), region.Width, context.Ellipsis));
            }
        }

        private static string Eta(RunSnapshot snapshot) {
            if (snapshot.IsFinished || snapshot.Done == snapshot.Total) { return "done in " + NumberFormat.Duration(snapshot.Elapsed); }
            TimeSpan? remaining = snapshot.Remaining;
            // Before the moving rate settles, the average so far gives the estimate.
            if (!remaining.HasValue && snapshot.Done > 0 && snapshot.Elapsed > TimeSpan.Zero) {
                remaining = TimeSpan.FromSeconds(snapshot.Elapsed.TotalSeconds / snapshot.Done * (snapshot.Total - snapshot.Done));
            }
            return "ETA " + (remaining.HasValue ? NumberFormat.Remaining(remaining.Value) : "--");
        }

        private string LaneState(BoardGroup lane, RenderContext context) {
            if (lane.Running > 0) { return lane.Running.ToString("N0", context.Culture) + " running"; }
            if (lane.Done == lane.Items.Length) { return "done"; }
            return lane.Done == 0 ? "waiting" : "queued";
        }

        // "– Skipped  Purview (6) · SharePoint (14)", and the same for groups that were deliberately not run.
        private static StyledLine CollapsedLine(List<BoardGroup> groups, RenderContext context) {
            List<TextSpan> spans = new List<TextSpan>();
            Style muted = context.Style(ThemeToken.Muted);
            foreach (StatusKind outcome in new[] { StatusKind.Skip, StatusKind.NotRun }) {
                BoardGroup[] some = groups.Where(g => (outcome == StatusKind.Skip ? g.Count(StatusKind.Skip) >= g.Count(StatusKind.NotRun) : g.Count(StatusKind.NotRun) > g.Count(StatusKind.Skip))).ToArray();
                if (some.Length == 0) { continue; }
                if (spans.Count > 0) { spans.Add(new TextSpan("   ", muted)); }
                spans.Add(new TextSpan(context.Glyphs.StatusSymbol(outcome) + " " + (outcome == StatusKind.Skip ? "Skipped" : "Not run") + "  ", context.Style(outcome)));
                for (int i = 0; i < some.Length; i++) {
                    if (i > 0) { spans.Add(new TextSpan(Separator(context), muted)); }
                    spans.Add(new TextSpan(some[i].Name + " (" + some[i].Items.Length.ToString("N0", context.Culture) + ")", muted));
                }
            }
            return new StyledLine(spans);
        }

        // A thin bar of the lane's finished items, one segment per outcome in its colour, over the empty track.
        private static void LaneBar(Region region, int x, int y, int width, BoardGroup group, RenderContext context) {
            if (width <= 0) { return; }
            GlyphTier tier = context.Glyphs.Tier;
            string fill = tier == GlyphTier.Ascii ? "=" : tier == GlyphTier.Basic ? "═" : "━";
            string track = tier == GlyphTier.Ascii ? "-" : "─";
            int total = Math.Max(1, group.Items.Length);
            int done = 0, used = 0;
            foreach (StatusKind outcome in Outcomes.Concat(new[] { StatusKind.Running })) {
                int count = group.Count(outcome);
                if (count == 0) { continue; }
                done += count;
                int end = Math.Min(width, (int)Math.Round((double)done / total * width));
                if (end == used && count > 0 && used < width) { end = used + 1; }
                region.HorizontalLine(x + used, y, end - used, fill, BarDrawer.ColorStyle(context.Style(outcome)));
                used = end;
            }
            if (used < width) { region.HorizontalLine(x + used, y, width - used, track, BarDrawer.ColorStyle(context.Style(ThemeToken.Subtle))); }
        }

        // The running items with their full titles, then the most recently finished ones, newest first.
        private void RenderRunning(Region region, BoardFrame frame, RenderContext context) {
            if (region.Height <= 0) { return; }
            int running = frame.Running.Length;
            string title = running > 0
                ? "Running · " + (Workers > 0 ? running.ToString("N0", context.Culture) + " of " + Workers.ToString("N0", context.Culture) + " workers busy" : running.ToString("N0", context.Culture) + " " + ItemsLabel)
                : frame.Snapshot.IsFinished || frame.Snapshot.Done == frame.Snapshot.Total ? "Finished · " + frame.Snapshot.Done.ToString("N0", context.Culture) + " " + ItemsLabel
                : "Waiting for work";
            RunDashboard.SectionTitle(title).Render(region.Sub(0, 0, region.Width, 1), context);
            int rows = region.Height - 1;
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
                region.Write(0, i + 1, TextWrapper.Truncate(lines[i].Left, leftWidth, context.Ellipsis));
                if (lines[i].Right.Length > 0) {
                    region.Write(region.Width - DisplayWidth.Measure(lines[i].Right), i + 1, lines[i].Right, lines[i].RightStyle);
                }
            }
        }
    }
}
