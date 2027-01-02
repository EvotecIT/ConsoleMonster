using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    /// <summary>A height-bounded view of a declared run: totals, active work, queued work, groups and pinned problems.</summary>
    public sealed partial class RunDashboard : IWidget, IContainer {
        private readonly RunTracker _tracker;
        /// <summary>Creates a dashboard over a tracker with declared <see cref="RunItem"/> metadata.</summary>
        /// <param name="tracker">The shared run state.</param>
        public RunDashboard(RunTracker tracker) { _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker)); }
        /// <summary>The run name, shown as literal text.</summary>
        public string Title { get; set; } = "Run";
        /// <summary>Whether group rows may use spare dashboard space.</summary>
        public bool ShowGroups { get; set; } = true;
        /// <summary>Whether the key hints are visible.</summary>
        public bool ShowKeys { get; set; }
        /// <summary>Whether the key help is expanded.</summary>
        public bool ShowHelp { get; set; }
        /// <summary>Whether completion lines are temporarily held.</summary>
        public bool LogPaused { get; set; }
        /// <summary>Whether only problems are appended to the log.</summary>
        public bool ProblemsOnly { get; set; }
        /// <summary>The optional throughput trend beside the rate.</summary>
        public bool ShowTrend { get; set; }
        /// <summary>Captured output and completion events. Entries stream to scrollback while its retained history stays bounded.</summary>
        public LogRegion Log { get; } = new LogRegion("run-log") { ShowElapsed = false, Scrollback = true, Capacity = 1000 };
        /// <inheritdoc />
        public IReadOnlyList<IWidget> Children => new IWidget[] { Log }.Concat(_sections.Where(s => s.Content != null).Select(s => s.Content!)).ToArray();
        /// <summary>
        /// Takes the height it is given: a live run gives it <see cref="LiveRunOptions.HeightPercent"/> of the terminal, and
        /// its parts shed by priority when that is short. Without a height limit (an export of the whole block) it uses 20 rows.
        /// </summary>
        public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, constraints.IsHeightUnbounded ? UnboundedHeight : constraints.MaxHeight);
        private const int UnboundedHeight = 20;
        /// <inheritdoc />
        public void Render(Region region, RenderContext context) {
            if (region.Height == 0 || region.Width == 0) { return; }
            if (region.Height >= 4) {
                Line(new string(context.Glyphs.Tier == Capabilities.GlyphTier.Ascii ? '-' : '─', region.Width), ThemeToken.Muted).Render(region.Sub(0, 0, region.Width, 1), context);
                region = region.Sub(0, 1, region.Width, region.Height - 1);
            }
            RunSnapshot snapshot = _tracker.Snapshot();
            List<IWidget> rows = Header(snapshot, context, region.Width);
            RunItemSnapshot[] problems = snapshot.Items.Where(i => IsProblem(i.Status))
                .OrderBy(i => ProblemRank(i.Status)).ThenBy(i => SeverityRank(i)).ThenByDescending(i => i.CompletionOrder).ToArray();
            RunItemSnapshot[] running = snapshot.Items.Where(i => i.Status == StatusKind.Running).ToArray();
            RunItemSnapshot[] next = snapshot.Items.Where(i => i.Status == StatusKind.Pending).ToArray();
            if (region.Height <= 3) {
                ViewFacts totals = new ViewFacts();
                if (region.Height > 1) { totals.Add(Title); }
                totals.Add(snapshot.Done.ToString("N0", context.Culture) + "/" + snapshot.Total.ToString("N0", context.Culture), label: string.Empty);
                // The outcomes that need attention, each once it happens.
                foreach (var pair in new[] { (StatusKind.Fail, snapshot.Failed), (StatusKind.Error, snapshot.Errors), (StatusKind.Investigate, snapshot.Investigate), (StatusKind.Warn, snapshot.Warned) }) {
                    if (pair.Item2 > 0) { totals.Add(CountFact(pair.Item1, pair.Item2, null, pair.Item1.ToToken(), context)); }
                }
                totals.Render(region.Sub(0, 0, region.Width, 1), context);
                if (region.Height == 1) { return; }
                if (region.Height == 3) { Line(running.Length + " running" + context.Own(" · ") + next.Length + " queued", ThemeToken.Muted).Render(region.Sub(0, 1, region.Width, 1), context); }
                IWidget last = problems.Length > 0 ? Problem(problems[0], context) : Line("Problems" + context.Own(" · ") + "0", ThemeToken.Muted);
                last.Render(region.Sub(0, region.Height - 1, region.Width, 1), context);
                return;
            }
            if (region.Height < 7) {
                List<IWidget> compact = new List<IWidget> {
                    Label(Title + context.Own(" · ") + snapshot.Done + "/" + snapshot.Total + context.Own(" · ") + (snapshot.Total > 0 ? 100 * snapshot.Done / snapshot.Total : 100) + "%"),
                    Counts(snapshot, context, includeGlyphs: false),
                    Line(running.Length + " running" + context.Own(" · ") + next.Length + " queued" + context.Own(" · ") + "ETA " + (snapshot.Remaining.HasValue ? NumberFormat.Duration(snapshot.Remaining.Value) : "--"), ThemeToken.Muted),
                    Label("Problems" + context.Own(" · ") + problems.Length)
                };
                if (problems.Length > 0) {
                    if (region.Height == 4) { compact[3] = Problem(problems[0], context); }
                    else { compact.Add(Problem(problems[0], context)); }
                }
                for (int i = 0; i < Math.Min(region.Height, compact.Count); i++) { compact[i].Render(region.Sub(0, i, region.Width, 1), context); }
                return;
            }
            int problemRows = Math.Min(Math.Max(1, region.Height - 5 - (ShowKeys ? 1 : 0)), problems.Length == 0 ? 1 : Math.Min(3, problems.Length + 1));
            // Reserve totals and pinned problems first; the parts between them share the rest by priority.
            // A row widget takes the lines it needs: the counts wrap onto a second line when their words do not fit.
            int RowHeight(IWidget row) => row is StackedRows stacked ? stacked.Height : Math.Max(1, row.Measure(new Constraints(region.Width), context).Height);
            int spare = Math.Max(0, region.Height - rows.Sum(RowHeight) - problemRows - (ShowKeys ? 1 : 0));
            rows.AddRange(Blocks(snapshot, running, next, spare, region.Width, context));
            // The title counts every problem, as "Up next" counts every queued item, so the rows show problems only.
            List<IWidget> pinned = new List<IWidget> { SectionTitle("Problems so far" + context.Own(" · ") + problems.Length) };
            int visible = Math.Max(0, problemRows - 1);
            foreach (RunItemSnapshot item in problems.Take(visible)) {
                pinned.Add(Problem(item, context));
            }
            int y = 0;
            int beforePinned = Math.Max(0, region.Height - pinned.Count - (ShowKeys && region.Height > 7 ? 1 : 0));
            foreach (IWidget row in rows) {
                int height = Math.Min(RowHeight(row), beforePinned - y);
                if (height <= 0) { break; }
                row.Render(region.Sub(0, y, region.Width, height), context);
                y += height;
            }
            foreach (IWidget row in pinned) { if (y < region.Height) { row.Render(region.Sub(0, y++, region.Width, 1), context); } }
            if (ShowKeys && y < region.Height) {
                string keys = ShowHelp ? "p pause/resume log" + context.Own(" · ") + "f problems only" + context.Own(" · ") + "g groups" + context.Own(" · ") + "? help" : "p log" + (LogPaused ? " paused" : "") + context.Own(" · ") + "f " + (ProblemsOnly ? "problems" : "all") + context.Own(" · ") + "g groups" + context.Own(" · ") + "? help";
                Line(keys, ThemeToken.Muted).Render(region.Sub(0, y, region.Width, 1), context);
            }
        }

        private List<IWidget> Header(RunSnapshot snapshot, RenderContext context, int width) {
            string eta = snapshot.Remaining.HasValue ? NumberFormat.Duration(snapshot.Remaining.Value) : "--";
            List<IWidget> rows = new List<IWidget> {
                new HeaderRow(Title, snapshot),
                new RateRow(snapshot, "Elapsed " + NumberFormat.Duration(snapshot.Elapsed) + context.Own(" · ") + "ETA " + eta + context.Own(" · ") + (snapshot.Rate * 60).ToString("0.0", CultureInfo.InvariantCulture) + "/min", ShowTrend),
                Counts(snapshot, context)
            };
            return rows;
        }

        // Every layout words its counts in the render language ("3 failed", "1 errored").
        internal static IWidget Counts(RunSnapshot snapshot, RenderContext context, bool includeGlyphs = true) {
            ViewFacts facts = new ViewFacts();
            foreach (var pair in new[] { (StatusKind.Pass, snapshot.Passed), (StatusKind.Fail, snapshot.Failed), (StatusKind.Error, snapshot.Errors), (StatusKind.Warn, snapshot.Warned), (StatusKind.Investigate, snapshot.Investigate), (StatusKind.Skip, snapshot.Skipped), (StatusKind.NotRun, snapshot.NotRun) }) {
                // Passed always shows; every other outcome only once it happens.
                if (pair.Item2 == 0 && pair.Item1 != StatusKind.Pass) { continue; }
                string? caption = includeGlyphs ? context.Glyphs.StatusSymbol(pair.Item1) : null;
                ThemeToken role = pair.Item2 == 0 ? ThemeToken.Muted : pair.Item1.ToToken();
                facts.Add(CountFact(pair.Item1, pair.Item2, caption, role, context));
            }
            return facts;
        }

        // A count with its word in the render language, singular or plural ("1 warning", "3 warnings").
        internal static ViewFact CountFact(StatusKind status, int count, string? caption, ThemeToken role, RenderContext context) {
            Localization.WidgetLabels labels = context.Labels;
            string format;
            switch (status) {
                case StatusKind.Pass: format = labels.TestsPassedCount; break;
                case StatusKind.Fail: format = labels.FailedCount; break;
                case StatusKind.Error: format = labels.ErrorCount; break;
                case StatusKind.Warn: format = labels.Warnings(count); break;
                case StatusKind.Investigate: format = labels.InvestigateCount; break;
                case StatusKind.Skip: format = labels.SkippedCount; break;
                case StatusKind.NotRun: format = labels.TestsNotRunCount; break;
                default: format = "{0}"; break;
            }
            string number = count.ToString("N0", context.Culture);
            // A label that puts the number first keeps the bold count and its word; another word order stays whole.
            return format.StartsWith("{0} ", StringComparison.Ordinal)
                ? new ViewFact(number, format.Substring(4), caption: caption, role: role)
                : new ViewFact(Localization.WidgetLabels.Format(format, number), string.Empty, caption: caption, role: role);
        }

        // A section title in the Title role (bold, the text colour), so it stands apart from the muted rows below it.
        internal static IWidget SectionTitle(string text) => new TextBlock(Markup.Escape(text)) { IsMarkup = true, Role = ThemeToken.Title, Overflow = TextOverflow.Ellipsis };
        internal static IWidget Label(string text) => new TextBlock("[bold]" + Markup.Escape(text) + "[/]") { IsMarkup = true, Role = ThemeToken.Muted, Overflow = TextOverflow.Ellipsis };
        internal static IWidget Line(string text, ThemeToken role = ThemeToken.Text) => new TextBlock(Markup.Escape(text)) { IsMarkup = true, Role = role, Overflow = TextOverflow.Ellipsis };
        internal static string ItemName(RunItemSnapshot item, RenderContext context) => item.Item.Label + (item.Item.Target.Length > 0 ? context.Own(" · ") + item.Item.Target : string.Empty);
        internal static IWidget Problem(RunItemSnapshot item, RenderContext context) => Line(context.Glyphs.StatusSymbol(item.Status) + " " + ItemName(item, context) + (item.Detail.Length > 0 ? ": " + item.Detail : ""), item.Status.ToToken());
        internal static bool IsProblem(StatusKind status) => status == StatusKind.Fail || status == StatusKind.Warn || status == StatusKind.Error || status == StatusKind.Investigate;
        // Failures first, then checks that could not run, results to investigate and warnings; the newest first within each.
        internal static int ProblemRank(StatusKind status) => status == StatusKind.Fail ? 0 : status == StatusKind.Error ? 1 : status == StatusKind.Investigate ? 2 : 3;
        // Within one outcome, the most severe item first (RunItem.Severity); items without a severity come last.
        internal static int SeverityRank(RunItemSnapshot item) => TestRuns.TestOutcomes.Rank(item.Severity);
    }
}
