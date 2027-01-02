using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    /// <summary>Print-once run totals, group counts and complete wrapped problem details. It is never height-limited by the live dashboard.</summary>
    public sealed class RunSummary : IWidget {
        private readonly RunTracker _tracker;
        /// <summary>Creates a final summary over the shared tracker.</summary>
        /// <param name="tracker">The run state.</param>
        public RunSummary(RunTracker tracker) { _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker)); }
        /// <summary>The literal run name.</summary>
        public string Title { get; set; } = "Run";
        /// <summary>Optional report location printed after the problems.</summary>
        public string? ReportPath { get; set; }
        /// <inheritdoc />
        public Size Measure(Constraints constraints, RenderContext context) => Build(context).Measure(constraints, context);
        /// <inheritdoc />
        public void Render(Region region, RenderContext context) => Build(context).Render(region, context);
        private IWidget Build(RenderContext context) {
            RunSnapshot snapshot = _tracker.Snapshot();
            List<IWidget> rows = new List<IWidget> {
                RunDashboard.Line(Title + context.Own(" · ") + snapshot.Done + " / " + snapshot.Total + context.Own(" finished · ") + NumberFormat.Duration(snapshot.Elapsed)),
                RunDashboard.Counts(snapshot, context)
            };
            var groups = snapshot.Items.Where(i => i.Item.Group.Length > 0).GroupBy(i => i.Item.Group).ToArray();
            if (groups.Length > 0) {
                Table table = new Table { CardsBelow = 80 };
                // The same outcomes as the live group rows, in their order: the everyday four always, and errors, results to
                // investigate and not-run items as columns only when some group has them.
                var outcomes = new[] {
                    (Styling.StatusKind.Pass, "Passed"), (Styling.StatusKind.Fail, "Failed"), (Styling.StatusKind.Error, "Errors"), (Styling.StatusKind.Warn, "Warnings"),
                    (Styling.StatusKind.Investigate, "Investigate"), (Styling.StatusKind.Skip, "Skipped"), (Styling.StatusKind.NotRun, "Not run")
                }.Where(o => o.Item1 != Styling.StatusKind.Error && o.Item1 != Styling.StatusKind.Investigate && o.Item1 != Styling.StatusKind.NotRun
                    || groups.Any(g => g.Any(i => i.Status == o.Item1))).ToArray();
                table.Column("Group"); table.Column("Done");
                foreach (var outcome in outcomes) { table.Column(outcome.Item2); }
                foreach (var group in groups) {
                    List<TableCell> cells = new List<TableCell> { Markup.Escape(group.Key), group.Count(i => RunTracker.IsTerminal(i.Status)) + "/" + group.Count() };
                    foreach (var outcome in outcomes) { cells.Add(TableCell.FromValue(group.Count(i => i.Status == outcome.Item1))); }
                    table.Row(cells.ToArray());
                }
                rows.Add(RunDashboard.Label("Groups"));
                rows.Add(table);
            }
            var problems = snapshot.Items.Where(i => RunDashboard.IsProblem(i.Status))
                .OrderBy(i => RunDashboard.ProblemRank(i.Status)).ThenBy(RunDashboard.SeverityRank).ThenBy(i => i.CompletionOrder).ToArray();
            if (problems.Length > 0) {
                // Each problem keeps its entire message. Table's narrow cards wrap rather than hiding detail columns.
                Table table = new Table { CardsBelow = 160, ShowKeyField = true };
                table.Column(new TableColumn("Item") { IsKey = true, MaxLines = TableColumn.Unlimited });
                foreach (string column in new[] { "Target", "State", "Duration", "Message" }) { table.Column(new TableColumn(column) { MaxLines = TableColumn.Unlimited }); }
                foreach (var item in problems) { table.Row(Markup.Escape(item.Item.Label), Markup.Escape(item.Item.Target), TableCell.ForStatus(item.Status), NumberFormat.Duration(item.Duration), Markup.Escape(item.Detail)); }
                rows.Add(RunDashboard.Label("Problems"));
                rows.Add(table);
            }
            if (!string.IsNullOrEmpty(ReportPath)) { rows.Add(TextBlock.FromMarkup(Markup.Escape("Report: " + ReportPath))); }
            return new Rows(rows.ToArray());
        }
    }
}
