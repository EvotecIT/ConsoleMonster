using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Output;
using ConsoleMonster.Styling;
using ConsoleMonster.Testing;
using ConsoleMonster.Text;
using ConsoleMonster.Tests.Rendering;
using ConsoleMonster.TestRuns;
using Xunit;

namespace ConsoleMonster.Tests.TestRuns {
    /// <summary>Assessment-style runs: errors, results to investigate, not-run reasons, groups and severities.</summary>
    public sealed class TestRunResultsTests {
        private const string Exchange = @"C:\checks\Exchange.Tests.ps1";
        private const string Entra = @"C:\checks\Entra.Tests.ps1";
        private const string Teams = @"C:\checks\Teams.Tests.ps1";

        private static TimeSpan _now;

        // Three products in three files: Exchange is not connected, Entra has findings, Teams has a check that threw.
        internal static TestRun Assessment(bool finished = true) {
            _now = TimeSpan.Zero;
            TestRun run = new TestRun(() => _now);
            run.Discovered(finished ? 12 : 14);
            run.ContainerStarted(Entra, "Entra.Tests.ps1", Entra, 6);
            run.TestFinished(Check(Entra, "Entra ID", "MT.1001 Conditional Access blocks legacy authentication", StatusKind.Pass, Severity.Critical, 210));
            run.TestFinished(Check(Entra, "Entra ID", "MT.1003 Break-glass accounts are excluded", StatusKind.Fail, Severity.High, 95, "Expected 2, but got 0."));
            run.TestFinished(Check(Entra, "Entra ID", "MT.1005 Guest invitations are restricted", StatusKind.Fail, Severity.Medium, 40, "Expected 'adminsAndGuestInviters', but got 'everyone'."));
            run.TestFinished(Check(Entra, "Entra ID", "MT.1008 Sign-in risk policy reviewed", StatusKind.Investigate, Severity.Low, 15, "Two sign-in risk policies are in report-only mode."));
            run.TestFinished(Check(Entra, "Entra ID", "MT.1011 Security defaults", StatusKind.Skip, Severity.Info, 0, reasonCode: "NotApplicable"));
            run.TestFinished(Check(Entra, "Entra ID", "MT.1012 Admin consent workflow", StatusKind.Pass, Severity.Medium, 30));
            _now = TimeSpan.FromSeconds(4);
            run.ContainerFinished(Entra);
            run.ContainerStarted(Exchange, "Exchange.Tests.ps1", Exchange, 3);
            foreach (string name in new[] { "EXO.1001 Mailbox auditing", "EXO.1002 External forwarding blocked", "EXO.1003 DKIM signing" }) {
                run.TestFinished(Check(Exchange, "Exchange Online", name, StatusKind.NotRun, Severity.High, 0, reasonCode: "ServiceNotConnected"));
            }
            _now = TimeSpan.FromSeconds(5);
            run.ContainerFinished(Exchange);
            run.ContainerStarted(Teams, "Teams.Tests.ps1", Teams, finished ? 3 : 5);
            run.TestFinished(Check(Teams, "Teams", "TMS.1001 External access limited", StatusKind.Pass, Severity.Medium, 120));
            run.TestFinished(new TestRecord(Teams, "TMS.1002 Meeting lobby", StatusKind.Error) {
                Group = "Teams", Severity = Severity.High, Blocks = new[] { "Teams" }, Duration = TimeSpan.FromMilliseconds(30000), File = Teams, Line = 21,
                ErrorType = "System.TimeoutException", Message = "The Teams admin API did not answer within 30 seconds."
            });
            if (!finished) {
                run.TestStarted(Teams, new[] { "Teams" }, "TMS.1003 Anonymous join");
                _now = TimeSpan.FromSeconds(41);
                return run;
            }
            run.TestFinished(Check(Teams, "Teams", "TMS.1003 Anonymous join", StatusKind.Pass, Severity.Low, 80));
            _now = TimeSpan.FromSeconds(42);
            run.ContainerFinished(Teams);
            run.Finished();
            return run;
        }

        private static TestRecord Check(string container, string group, string name, StatusKind status, Severity severity, int ms, string? message = null, string? reasonCode = null) =>
            new TestRecord(container, name, status) {
                Group = group, Severity = severity, Blocks = new[] { group }, Duration = TimeSpan.FromMilliseconds(ms), Message = message,
                File = message == null ? null : container, Line = message == null ? 0 : 12, ReasonCode = reasonCode
            };

        [Theory]
        [InlineData("Error", StatusKind.Error)]
        [InlineData("Errored", StatusKind.Error)]
        [InlineData("Timeout", StatusKind.Error)]
        [InlineData("Investigate", StatusKind.Investigate)]
        [InlineData("NotExecuted", StatusKind.NotRun)]
        public void ParseStatus_AssessmentWords_MapToTheNewStatuses(string word, StatusKind expected) => Assert.Equal(expected, TestRecord.ParseStatus(word));

        [Fact]
        public void TryParse_EveryStatusName_RoundTripsInAnyCase() {
            // Live updates send a status by its name, so each name must read back as the same status.
            foreach (StatusKind status in (StatusKind[])Enum.GetValues(typeof(StatusKind))) {
                Assert.True(StatusKinds.TryParse(status.ToString().ToUpperInvariant(), out StatusKind parsed), status.ToString());
                Assert.Equal(status, parsed);
            }
            Assert.True(StatusKinds.TryParse("errored", out StatusKind errored));
            Assert.Equal(StatusKind.Error, errored);
            Assert.True(StatusKinds.TryParse("not run", out StatusKind notRun));
            Assert.Equal(StatusKind.NotRun, notRun);
        }

        [Theory]
        [InlineData(GlyphTier.Full, "‼", "?", "Ø")]
        [InlineData(GlyphTier.Basic, "‼", "?", "Ø")]
        [InlineData(GlyphTier.Ascii, "E", "?", "/")]
        public void StatusSymbol_NewStatuses_OneDistinctCellPerTier(GlyphTier tier, string error, string investigate, string notRun) {
            IGlyphSet glyphs = GlyphSet.For(tier);
            Assert.Equal(new[] { error, investigate, notRun }, new[] { StatusKind.Error, StatusKind.Investigate, StatusKind.NotRun }.Select(glyphs.StatusSymbol).ToArray());
            // Never the same symbol as a failure, a warning or a skip, so the outcome is readable without colour.
            string[] others = new[] { StatusKind.Fail, StatusKind.Warn, StatusKind.Skip, StatusKind.Pass }.Select(glyphs.StatusSymbol).ToArray();
            Assert.Empty(new[] { error, investigate, notRun }.Intersect(others));
        }

        [Fact]
        public void StatusMarker_AsciiWords_NameTheNewStatuses() {
            Assert.Equal(new[] { "[ERROR]", "[REVIEW]", "[NOTRUN]" }, new[] { StatusKind.Error, StatusKind.Investigate, StatusKind.NotRun }.Select(GlyphSet.Ascii.StatusMarker).ToArray());
        }

        [Fact]
        public void ToToken_NewStatuses_UseDistinctExistingRoles() {
            Assert.Equal(ThemeToken.Gap, StatusKind.Error.ToToken());
            Assert.Equal(ThemeToken.Warn, StatusKind.Investigate.ToToken());
            Assert.Equal(ThemeToken.Muted, StatusKind.NotRun.ToToken());
            Assert.Equal(Tone.Named("gap"), StatusKind.Error.ToTone());
        }

        [Fact]
        public void Snapshot_Assessment_CountsGroupsSeveritiesAndReasons() {
            TestRunSnapshot snapshot = Assessment().Snapshot();
            Assert.Equal(new[] { 4, 2, 1, 1, 1, 3 }, new[] { snapshot.Passed, snapshot.Failed, snapshot.Errors, snapshot.Investigate, snapshot.Skipped, snapshot.NotRun });
            Assert.Equal(12, snapshot.Done);
            Assert.Equal(StatusKind.Fail, snapshot.Status);
            // The passed critical check carries no finding: the worst finding is the high-severity failure.
            Assert.Equal(Severity.High, snapshot.WorstSeverity);
            Assert.Equal(new[] { "Entra ID", "Exchange Online", "Teams" }, snapshot.Groups.Select(group => group.Name).ToArray());
            Assert.Equal(new[] { StatusKind.Fail, StatusKind.NotRun, StatusKind.Error }, snapshot.Groups.Select(group => group.Status).ToArray());
            Assert.Equal(new Severity?[] { Severity.High, null, Severity.High }, snapshot.Groups.Select(group => group.WorstSeverity).ToArray());
            Assert.Equal(new[] { "Skip NotApplicable 1", "NotRun ServiceNotConnected 3" }, snapshot.Reasons.Select(reason => reason.Status + " " + reason.Reason + " " + reason.Count).ToArray());
            // An error with a message is listed with the failures, after them in the order it happened.
            Assert.Equal(StatusKind.Error, snapshot.Failures.Last().Status);
            Assert.Equal(StatusKind.Error, snapshot.Containers.Last().Status);
        }

        [Fact]
        public void Snapshot_ErrorsWithoutFailures_IsAnErrorRunThenInvestigate() {
            TestRun run = new TestRun(() => TimeSpan.Zero);
            run.TestFinished(new TestRecord("a", "passes", StatusKind.Pass));
            run.TestFinished(new TestRecord("a", "needs a look", StatusKind.Investigate));
            run.Finished();
            Assert.Equal(StatusKind.Investigate, run.Snapshot().Status);
            run.TestFinished(new TestRecord("a", "threw", StatusKind.Error));
            Assert.Equal(StatusKind.Error, run.Snapshot().Status);
            Assert.Empty(run.Snapshot().Groups);
        }

        [Fact]
        public void Snapshot_GroupedBlockFailure_FailsItsGroupAndCarriesItsSeverity() {
            TestRun run = new TestRun(() => TimeSpan.Zero);
            run.TestFinished(new TestRecord("c1", "passes", StatusKind.Pass).Group("Product"));
            run.TestFinished(new TestRecord("c1", "AfterAll", StatusKind.Fail) { IsBlockFailure = true, Message = "teardown broke", Severity = Severity.Critical }.Group("Product"));
            TestRunSnapshot snapshot = run.Snapshot();
            TestGroupState product = Assert.Single(snapshot.Groups);
            Assert.Equal(StatusKind.Fail, product.Status);
            Assert.Equal(1, product.Done);
            Assert.Equal(1, product.BlockFailures);
            Assert.Equal(Severity.Critical, product.WorstSeverity);
            Assert.True(snapshot.HasSeverity);
            Assert.Equal(Severity.Critical, snapshot.WorstSeverity);
            Assert.Equal(1, snapshot.BlockFailures);
        }

        [Fact]
        public void SummaryLines_TallerThanTheConstraint_MeasureNoTallerThanIt() {
            var lines = new TestRunSummary.LinesWidget(new List<StyledLine> { StyledLine.From("a"), StyledLine.From("b"), StyledLine.From("c") });
            RenderContext context = Terminal.CreateContext(TestTerminal.Profile(40));
            Assert.Equal(1, lines.Measure(new Constraints(40, 1), context).Height);
            Assert.Equal(3, lines.Measure(new Constraints(40), context).Height);
        }

        [Fact]
        public void Snapshot_SomeRecordsGrouped_OthersCountUnderTheirContainerName() {
            TestRun run = new TestRun(() => TimeSpan.Zero);
            run.ContainerStarted("c1", "Core.Tests.ps1", null, 2);
            run.TestFinished(new TestRecord("c1", "plain", StatusKind.Pass));
            run.TestFinished(new TestRecord("c1", "grouped", StatusKind.Fail).Group("Identity"));
            Assert.Equal(new[] { "Core.Tests.ps1:1", "Identity:1" }, run.Snapshot().Groups.Select(group => group.Name + ":" + group.Done).ToArray());
        }

        [Theory]
        [InlineData(GlyphTier.Full)]
        [InlineData(GlyphTier.Ascii)]
        public void Summary_Grouped_MatchesGolden(GlyphTier tier) {
            TestRunSummary summary = new TestRunSummary(Assessment().Snapshot()) { GroupLabel = "Product", ReportPath = @"C:\checks\out\maester-report.html" };
            string text = TestTerminal.RenderText(summary, 120, 0, tier);
            Golden.Match("testrun/summary.grouped." + tier.ToString().ToLowerInvariant() + ".txt", text);
        }

        [Fact]
        public void Summary_StatusCounts_TakeTheirColumnRoleAndZerosAreMuted() {
            Canvas.RenderContext context = Terminal.CreateContext(TerminalProfile.Fixed(120, 40, ColorDepth.TrueColor), Theme.Dark);
            Canvas.CellBuffer frame = global::ConsoleMonster.Rendering.FrameComposer.RenderBlock(new TestRunSummary(Assessment().Snapshot()), 120, context);
            foreach (string name in new[] { "Teams ", "Total " }) {
                int row = Enumerable.Range(0, frame.Height).First(y => frame.GetRowText(y).Contains(name));
                string text = frame.GetRowText(row);
                // The right-aligned count of column i ends two cells before the next separator.
                int[] separators = Enumerable.Range(0, text.Length).Where(x => text[x] == '│').ToArray();
                Func<int, Color> count = column => frame[separators[column + 1] - 2, row].Style.Color;
                // Teams: 2 passed, 0 failed, 1 error, 0 to investigate; totals: 4 passed, 2 failed, 1 error, 1 to investigate.
                Assert.Equal(context.Style(ThemeToken.Pass).Color, count(2));
                Assert.Equal(context.Style(name == "Teams " ? ThemeToken.Muted : ThemeToken.Fail).Color, count(3));
                Assert.Equal(context.Style(ThemeToken.Gap).Color, count(4));
                Assert.Equal(context.Style(name == "Teams " ? ThemeToken.Muted : ThemeToken.Warn).Color, count(5));
            }
        }

        [Fact]
        public void LiveView_Lanes_CountEveryOutcomeAndKeepNotRunFilesApart() {
            string text = TestTerminal.RenderText(new TestRunView(Assessment(finished: false)) { Title = "Maester" }, 110, 34);
            string entra = text.Split('\n').First(line => line.Contains("Entra.Tests.ps1"));
            Assert.Contains("✓ 2 ✗ 2 – 1 ‼ 0 ? 1 Ø 0", entra);
            Assert.Contains("Ø Exchange.Tests.ps1", text);
            Assert.DoesNotContain("skipped: Exchange", text);
            Assert.Contains("2 of 3 done", text);
        }

        [Fact]
        public void Summary_NoGroupsOrSeverities_KeepsTheFileTableWithoutTheNewColumns() {
            TestRun run = new TestRun(() => TimeSpan.Zero);
            run.ContainerStarted("a", "A.Tests.ps1", null, 1);
            run.TestFinished(new TestRecord("a", "passes", StatusKind.Pass));
            run.ContainerFinished("a");
            run.Finished();
            string text = TestTerminal.RenderText(new TestRunSummary(run.Snapshot()), 100);
            Assert.Contains("Results by file", text);
            foreach (string absent in new[] { "Severity", "Error", "Investigate", "Not run", "Report" }) {
                Assert.DoesNotContain(absent, text);
            }
        }

        [Fact]
        public void Summary_ReportPath_IsAHyperlinkWhereSupportedAndPlainOtherwise() {
            TestRunSummary summary = new TestRunSummary(Assessment().Snapshot()) { ReportPath = "https://example.org/runs/42/report.html" };
            TerminalProfile links = TerminalProfile.Fixed(110, 24, ColorDepth.TrueColor).WithHyperlinks(true);
            string linked = Ansi(summary, links);
            Assert.Contains("\u001b]8;;https://example.org/runs/42/report.html\u001b\\", linked);
            string plain = Ansi(summary, links.WithHyperlinks(false));
            Assert.DoesNotContain("\u001b]8;;https", plain);
            Assert.Contains("Report: https://example.org/runs/42/report.html", TestTerminal.RenderText(summary, 110));
        }

        [Fact]
        public void ReportLink_LocalPathOrUrl_GivesAnOpenableUri() {
            Assert.Equal("https://example.org/r.html", TestRunSummary.ReportLink("https://example.org/r.html"));
            Assert.StartsWith("file:///", TestRunSummary.ReportLink(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "report.html")));
        }

        [Theory]
        [InlineData(GlyphTier.Full)]
        [InlineData(GlyphTier.Ascii)]
        public void LiveView_AssessmentMidRun_MatchesGolden(GlyphTier tier) {
            string text = TestTerminal.RenderText(new TestRunView(Assessment(finished: false)) { Title = "Maester" }, 110, 34, tier);
            Golden.Match("testrun/full.assessment." + tier.ToString().ToLowerInvariant() + ".txt", text);
        }

        [Fact]
        public void StreamLines_ErrorUsesTheErrorSymbolAndTheTotalsCountIt() {
            TestRunSnapshot snapshot = Assessment().Snapshot();
            TestRecord error = snapshot.Failures.Last();
            Assert.StartsWith("‼ Teams › TMS.1002 Meeting lobby: System.TimeoutException:", TestRunText.FailureLine(error, GlyphSet.Full));
            Assert.Equal("x Tests failed: 2 failed | 1 errored | 4 passed | 1 to investigate | 1 skipped | 3 not run | 12 tests | 00:00:42",
                TestRunText.SummaryLine(snapshot, GlyphSet.Ascii));
        }

        private static string Ansi(Layout.IWidget widget, TerminalProfile profile) {
            StringTerminalWriter writer = new StringTerminalWriter();
            Terminal.Write(widget, profile, writer);
            return writer.ToString();
        }
    }
}
