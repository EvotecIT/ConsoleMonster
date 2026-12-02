using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.TestRuns {
    /// <summary>
    /// The end of a test run, for the scrollback: a table of results by file, or by group when the records named one
    /// (<see cref="TestRecord.Group"/>), with a totals row (each row's status is its colour signal) and a worst-severity
    /// column when the records had severities; the skip and not-run reasons; the failures and errors as in the live view; a
    /// closing line with the outcome and the totals; and the report path, as a link where the terminal supports links.
    /// </summary>
    public sealed class TestRunSummary : IWidget {
        private readonly TestRunSnapshot _snapshot;
        internal TestRunSnapshot Snapshot => _snapshot;

        /// <summary>Creates the summary of a snapshot.</summary>
        /// <param name="snapshot">The snapshot (usually taken after the run finished).</param>
        public TestRunSummary(TestRunSnapshot snapshot) {
            _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        }

        /// <summary>The most failures listed (default 20), and the most results to investigate; the rest are counted.</summary>
        public int MaxFailures { get; set; } = 20;

        /// <summary>Whether the failures are listed (default true); off when the test framework already printed them.</summary>
        public bool ShowFailures { get; set; } = true;

        /// <summary>The heading of the group column when the records named groups (for example <c>Product</c>), or null for the built-in word.</summary>
        public string? GroupLabel { get; set; }

        /// <summary>
        /// The report written for the run (a file path or an http, https or file URL), shown on the last line; a link where
        /// the terminal supports links, the plain path otherwise. Null (default) shows no report line.
        /// </summary>
        public string? ReportPath { get; set; }

        /// <inheritdoc />
        public Size Measure(Constraints constraints, RenderContext context) => Build(context).Measure(constraints, context);

        /// <inheritdoc />
        public void Render(Region region, RenderContext context) => Build(context).Render(region, context);

        private IWidget Build(RenderContext context) {
            Rows rows = new Rows();
            if (_snapshot.Containers.Count > 0 || _snapshot.Groups.Count > 0) {
                rows.Add(ResultTable(), LayoutSize.Auto);
            }
            if (_snapshot.Reasons.Count > 0) {
                rows.Add(new LinesWidget(ReasonLines(context)), LayoutSize.Auto);
            }
            if (ShowFailures && _snapshot.Failures.Count > 0) {
                rows.Add(new FailureBlock(context.Labels.TestsFailures, _snapshot.Failures, MaxFailures, true), LayoutSize.Auto);
            }
            if (ShowFailures && _snapshot.Investigations.Count > 0) {
                rows.Add(new FailureBlock(context.Labels.TestsToInvestigate, _snapshot.Investigations, MaxFailures, false), LayoutSize.Auto);
            }
            rows.Add(new ClosingLine(_snapshot), LayoutSize.Auto);
            if (!string.IsNullOrEmpty(ReportPath)) {
                rows.Add(new LinesWidget(new List<StyledLine> { ReportLine(context) }), LayoutSize.Auto);
            }
            return rows;
        }

        /// <summary>The results table: one row per group (or per file), the totals in the footer.</summary>
        internal Table ResultTable() {
            Localization.WidgetLabels labels = Localization.WidgetLabels.Current;
            bool grouped = _snapshot.Groups.Count > 0;
            bool errors = _snapshot.Errors > 0;
            bool investigate = _snapshot.Investigate > 0;
            bool notRun = _snapshot.NotRun > 0;
            bool severity = _snapshot.HasSeverity;
            Table table = new Table { Title = Markup.Escape(grouped ? labels.TestsResults : labels.TestsResultsByFile) };
            table.Column(Markup.Escape(grouped ? GroupLabel ?? labels.TestsGroup : labels.TestsFile));
            table.Column(Markup.Escape(labels.TestsCount), HorizontalAlignment.Right);
            table.Column(Markup.Escape(labels.TestsPassedColumn), HorizontalAlignment.Right);
            table.Column(Markup.Escape(labels.TestsFailedColumn), HorizontalAlignment.Right);
            if (errors) { table.Column(Markup.Escape(labels.TestsErrorColumn), HorizontalAlignment.Right); }
            if (investigate) { table.Column(Markup.Escape(labels.TestsInvestigateColumn), HorizontalAlignment.Right); }
            table.Column(Markup.Escape(labels.TestsSkippedColumn), HorizontalAlignment.Right);
            if (notRun) { table.Column(Markup.Escape(labels.TestsNotRunColumn), HorizontalAlignment.Right); }
            if (severity) { table.Column(Markup.Escape(labels.TestsSeverityColumn)); }
            table.Column(Markup.Escape(labels.TestsTimeColumn), HorizontalAlignment.Right);
            TimeSpan time = TimeSpan.Zero;
            if (grouped) {
                foreach (TestGroupState group in _snapshot.Groups) {
                    time += group.Duration;
                    table.Row(Cells(TableCell.ForStatus(group.Status, group.Name), group.Done, group.Passed, group.Failed, group.Errors, group.Investigate, group.Skipped, group.NotRun, group.WorstSeverity, group.Duration, errors, investigate, notRun, severity));
                }
            } else {
                foreach (TestContainerState container in _snapshot.Containers) {
                    time += container.Duration;
                    table.Row(Cells(TableCell.ForStatus(container.Status, container.Name), container.Done, container.Passed, container.Failed, container.Errors, container.Investigate, container.Skipped, container.NotRun, container.WorstSeverity, container.Duration, errors, investigate, notRun, severity));
                }
            }
            table.Footer(Cells(new TableCell(Markup.Escape(labels.Total)), _snapshot.Done, _snapshot.Passed, _snapshot.Failed, _snapshot.Errors, _snapshot.Investigate, _snapshot.Skipped, _snapshot.NotRun, _snapshot.WorstSeverity, time, errors, investigate, notRun, severity));
            return table;
        }

        private static TableCell[] Cells(TableCell name, int done, int passed, int failed, int errors, int investigate, int skipped, int notRun, Severity? worst, TimeSpan duration,
            bool showErrors, bool showInvestigate, bool showNotRun, bool showSeverity) {
            List<TableCell> cells = new List<TableCell> { name, Number(done), Count(passed, StatusKind.Pass), Count(failed, StatusKind.Fail) };
            if (showErrors) { cells.Add(Count(errors, StatusKind.Error)); }
            if (showInvestigate) { cells.Add(Count(investigate, StatusKind.Investigate)); }
            cells.Add(Count(skipped, StatusKind.Skip));
            if (showNotRun) { cells.Add(Count(notRun, StatusKind.NotRun)); }
            if (showSeverity) { cells.Add(worst.HasValue ? TableCell.ForSeverity(worst.Value) : new TableCell(string.Empty)); }
            cells.Add(NumberFormat.Duration(duration));
            return cells.ToArray();
        }

        // One line per status: "Not run: ServiceNotConnected 12 · NotApplicable 3".
        internal List<StyledLine> ReasonLines(RenderContext context) {
            Style muted = context.Style(ThemeToken.Muted);
            Style text = context.Style(ThemeToken.Text);
            string dot = " " + Interactive.InteractiveGlyphs.For(context).Separator + " ";
            List<StyledLine> lines = new List<StyledLine> { StyledLine.Empty };
            foreach (StatusKind status in new[] { StatusKind.Skip, StatusKind.NotRun }) {
                List<TextSpan> spans = new List<TextSpan>();
                foreach (TestReasonCount reason in _snapshot.Reasons) {
                    if (reason.Status != status) {
                        continue;
                    }
                    spans.Add(new TextSpan(spans.Count == 0 ? " " + context.Glyphs.StatusSymbol(status) + " " + (status == StatusKind.Skip ? context.Labels.TestsSkippedColumn : context.Labels.TestsNotRunColumn) + ": " : dot, spans.Count == 0 ? context.Style(status) : muted));
                    spans.Add(new TextSpan(reason.Reason + " ", text));
                    spans.Add(new TextSpan(Number(reason.Count), text.With(TextDecoration.Bold)));
                }
                if (spans.Count > 0) {
                    lines.Add(new StyledLine(spans));
                }
            }
            return lines;
        }

        private StyledLine ReportLine(RenderContext context) {
            Style muted = context.Style(ThemeToken.Muted);
            string? link = ReportLink(ReportPath!);
            return new StyledLine(new[] {
                new TextSpan(" " + context.Labels.TestsReport + ": ", muted),
                new TextSpan(ReportPath!, link == null ? context.Style(ThemeToken.Text) : context.Style(ThemeToken.Text).With(TextDecoration.Underline).WithLink(link))
            });
        }

        /// <summary>The link for a report path: the URL itself, or a file URI for a local path; null for a path from another system.</summary>
        /// <param name="path">A file path or an http, https or file URL.</param>
        /// <returns>The URI, or null.</returns>
        internal static string? ReportLink(string path) {
            if (Uri.TryCreate(path, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeFile && path.StartsWith("file:", StringComparison.OrdinalIgnoreCase)))) {
                return uri.AbsoluteUri;
            }
            return TestRunText.Link(new TestRecord(string.Empty, string.Empty, StatusKind.Pass) { File = path });
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        // A status count takes its column's colour; a zero is Muted, as in every report count (Docs/Design-System.md).
        private static TableCell Count(int value, StatusKind status) => new TableCell(Number(value)).WithTone(value == 0 ? Tone.Muted : status.ToTone());

        // Ready-made lines, cut to the width.
        internal sealed class LinesWidget : IWidget {
            private readonly List<StyledLine> _lines;

            public LinesWidget(List<StyledLine> lines) {
                _lines = lines;
            }

            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(constraints.MaxHeight, _lines.Count));

            public void Render(Region region, RenderContext context) {
                for (int y = 0; y < _lines.Count && y < region.Height; y++) {
                    region.Write(0, y, TextWrapper.Truncate(_lines[y], region.Width, context.Ellipsis));
                }
            }
        }

        private sealed class FailureBlock : IWidget {
            private readonly IReadOnlyList<TestRecord> _failures;
            private readonly int _limit;

            private readonly string _title;
            private readonly bool _failureWords;

            // Failures say "+ 3 more failures"; other lists use the plain "+3 more".
            public FailureBlock(string title, IReadOnlyList<TestRecord> failures, int limit, bool failureWords) {
                _title = title;
                _failures = failures;
                _limit = Math.Max(1, limit);
                _failureWords = failureWords;
            }

            private List<StyledLine> Lines(RenderContext context) {
                List<StyledLine> lines = new List<StyledLine> { StyledLine.Empty };
                Style title = context.Style(ThemeToken.Title);
                lines.Add(StyledLine.From(" " + _title, title));
                int shown = Math.Min(_failures.Count, _limit);
                for (int i = 0; i < shown; i++) {
                    lines.Add(StyledLine.Empty);
                    foreach (StyledLine line in TestRunText.FailureLines(_failures[i], context, 6)) {
                        List<TextSpan> spans = new List<TextSpan> { new TextSpan(" ") };
                        spans.AddRange(line);
                        lines.Add(new StyledLine(spans));
                    }
                }
                if (shown < _failures.Count) {
                    int more = _failures.Count - shown;
                    string format = !_failureWords ? context.Labels.MoreCount : more == 1 ? context.Labels.TestsOneMoreFailure : context.Labels.TestsManyMoreFailures;
                    lines.Add(StyledLine.From(" " + Localization.WidgetLabels.Format(format, more.ToString(CultureInfo.InvariantCulture)), context.Style(ThemeToken.Muted)));
                }
                return lines;
            }

            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Lines(context).Count);

            public void Render(Region region, RenderContext context) {
                List<StyledLine> lines = Lines(context);
                for (int y = 0; y < lines.Count && y < region.Height; y++) {
                    region.Write(0, y, TextWrapper.Truncate(lines[y], region.Width, context.Ellipsis));
                }
            }
        }

        private sealed class ClosingLine : IWidget {
            private readonly TestRunSnapshot _snapshot;

            public ClosingLine(TestRunSnapshot snapshot) {
                _snapshot = snapshot;
            }

            // The outcome and the totals share a line when they fit; otherwise the totals go on the next line, indented.
            private bool Wraps(int width, RenderContext context, out string outcome, out string totals) {
                StatusKind status = Outcome();
                string label = _snapshot.IncompleteReason ?? TestRunText.Outcome(status);
                outcome = " " + context.Glyphs.StatusSymbol(status) + " " + label;
                totals = TestRunText.Totals(_snapshot, context.Glyphs);
                return DisplayWidth.Measure(outcome) + 2 + DisplayWidth.Measure(totals) > width;
            }

            private StatusKind Outcome() => _snapshot.Status == StatusKind.Running ? StatusKind.Info : _snapshot.Status;

            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Wraps(constraints.MaxWidth, context, out _, out _) ? 3 : 2);

            public void Render(Region region, RenderContext context) {
                if (region.Height < 2) {
                    return;
                }
                bool wraps = Wraps(region.Width, context, out string outcome, out string totals);
                Style style = context.Style(Outcome());
                Style muted = context.Style(ThemeToken.Muted);
                int x = region.Write(0, 1, outcome, style.With(TextDecoration.Bold));
                if (wraps) {
                    if (region.Height > 2) {
                        region.Write(3, 2, totals, muted);
                    }
                } else {
                    region.Write(x + 2, 1, totals, muted);
                }
            }
        }
    }
}
