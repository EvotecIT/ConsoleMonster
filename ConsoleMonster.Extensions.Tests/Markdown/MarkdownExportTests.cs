using System;
using System.Globalization;
using System.IO;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Export;
using ConsoleMonster.Markdown;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Sessions;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Extensions.Tests.Markdown {
    public sealed class MarkdownExportTests {
        [Fact]
        public void JobSummaryUsesTheOptionalSemanticExporterWithoutCroppingTheTable() {
            using IDisposable scope = ContinuousIntegration.UseProvider(ContinuousIntegrationProvider.None);
            var table = new Table().Column("Check").Column("Result").Row("Build | tests", "Passed");
            string markdown = ContinuousIntegration.AddSummary(table, new ExportOptions { Width = 10 }, new MarkdownFrameExportProvider());
            Assert.Contains("| Check | Result |\n| :--- | :--- |", markdown);
            Assert.Contains("| Build \\| tests | Passed |", markdown);
            Assert.DoesNotContain("```", markdown);
        }
        [Fact]
        public void NullOrDefaultWidgetOptionsResolveWithoutSelectingTheRecordingOverload() {
            var table = new Table().Column("Host").Row("web-01");
            Assert.Equal(MarkdownExporter.ToMarkdown(table), MarkdownExporter.ToMarkdown(table, null));
            Assert.Equal(MarkdownExporter.ToMarkdown(table), MarkdownExporter.ToMarkdown(table, default));
            Assert.Equal(MarkdownExporter.ToMarkdown(table), MarkdownExporter.ToMarkdown(table, null, default));
        }

        [Theory]
        [InlineData(GlyphTier.Full)]
        [InlineData(GlyphTier.Ascii)]
        public void MarkdownUsesPipeTablesAndPreservesPresentedCulture(GlyphTier glyphs) {
            Table table = new Table();
            table.Column("Host");
            table.Column("Status");
            table.Column("Amount");
            table.Columns[2].Presenter = new NumberPresenter();
            table.Row("日本", "[pass]Ready[/]", TableCell.FromValue(12.5));
            IWidget widget = new Rows(table, new TextBlock("**literal** <script>\n```\n````") { IsMarkup = false });
            ExportOptions options = new ExportOptions { Width = 35, Glyphs = glyphs, Culture = CultureInfo.GetCultureInfo("pl-PL") };
            string text = ConsoleExporter.ToText(widget, options);
            string markdown = MarkdownExporter.ToMarkdown(widget, options);
            Assert.Contains("| Host | Status | Amount |\n| :--- | :--- | ---: |", markdown);
            Assert.Contains(glyphs == GlyphTier.Ascii ? "| ?? | Ready | 12,5 |" : "| 日本 | Ready | 12,5 |", markdown);
            Assert.Equal("~~~text\n" + text + "~~~\n", MarkdownExporter.ToMarkdown(widget, options, fenced: true));
            Assert.Contains("Ready", markdown);
            Assert.Contains("12,5", markdown);
            Assert.DoesNotContain("[pass]", markdown);
            Assert.Equal(-1, markdown.IndexOf('\u001b'));
        }

        [Fact]
        public void FrameMarkdownKeepsWideGlyphsLiteralTextAndSize() {
            CellBuffer frame = new CellBuffer(30, 3);
            frame.Write(0, 0, "日本 **bold** | <tag>", Style.Plain);
            frame.Write(0, 1, "  ``` trailing", Style.Plain);
            Assert.Equal("~~~text\n" + ConsoleExporter.ToText(frame) + "~~~\n", MarkdownExporter.ToMarkdown(frame));
        }

        [Fact]
        public void TableMarkdownEscapesCellsKeepsCollectionsAndDoesNotCropToConsoleWidth() {
            Table table = new Table { RecordViewRows = 0 };
            table.Column(new TableColumn("Left|header") { Alignment = HorizontalAlignment.Left });
            table.Column(new TableColumn("Center") { Alignment = HorizontalAlignment.Center });
            table.Column(new TableColumn("Right") { Alignment = HorizontalAlignment.Right });
            table.Values("a|b\r\n<script> & *literal*", new[] { "one", "two" }, 12);
            string markdown = MarkdownExporter.ToMarkdown(table, new ExportOptions { Width = 5, Culture = CultureInfo.InvariantCulture });
            Assert.Equal("| Left\\|header | Center | Right |\n| :--- | :---: | ---: |\n| a\\|b<br>&lt;script&gt; &amp; \\*literal\\* | one, two | 12 |\n\n", markdown);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TableMarkdownNamesLeftOutColumnsUnlessTheNoteIsOff(bool note) {
            var table = new Table { ShowHiddenColumns = note, OmittedColumns = new[] { "c13", "c14" } };
            table.Column(new TableColumn("Name"));
            table.Values("web-01");
            Assert.Equal(note, MarkdownExporter.ToMarkdown(table).Contains("+2 columns (c13, c14)"));
        }

        [Fact]
        public void GroupedMarkdownUsesHeadingsAndBoldSubtotalsAndFinalTotal() {
            Table table = new Table { Title = "Report", ShowTotals = true, ShowSubtotals = true };
            table.Column(new TableColumn("Name") { IsKey = true });
            table.Column(new TableColumn("Count") { Aggregate = ColumnAggregate.Sum });
            table.Group("East").Values("first", 2).Values("second", 3);
            table.Group("West").Values("third", 4);
            string markdown = MarkdownExporter.ToMarkdown(table, new ExportOptions { Culture = CultureInfo.InvariantCulture });
            Assert.Contains("### East · 2\n\n| Name | Count |", markdown);
            Assert.Contains("| **Subtotal** | **5** |", markdown);
            Assert.EndsWith("\n\n### Total\n\n| Name | Count |\n| :--- | ---: |\n| **Total** | **9** |\n\n", markdown);
            table.TotalLabel = "Grand total";
            Assert.EndsWith("\n\n### Grand total\n\n| Name | Count |\n| :--- | ---: |\n| **Grand total** | **9** |\n\n",
                MarkdownExporter.ToMarkdown(table, new ExportOptions { Culture = CultureInfo.InvariantCulture }));
        }

        [Fact]
        public void InspectedTreeUsesMemberPresentersAndOmitsOnlyScalarCollectionIndexes() {
            Tree tree = InspectorTree.Build(ConsoleMonster.Data.ObjectInspector.Inspect(new {
                State = "Pass", Bytes = 2048L, Duration = TimeSpan.FromSeconds(125),
                Tags = new[] { "production", "web" }, Services = new[] { new { State = "Warning", Bytes = 4096L } }
            }), "Service");
            ExportOptions options = new ExportOptions { Culture = CultureInfo.InvariantCulture };
            string markdown = MarkdownExporter.ToMarkdown(tree, options);
            Assert.Contains("  - State: ✓ Pass\n  - Bytes: 2 KB\n  - Duration: 2 m 05 s\n", markdown);
            Assert.Contains("    - production\n    - web\n", markdown);
            Assert.Contains("    - \\[0\\]", markdown);
            Assert.Contains("      - State: ▲ Warning\n      - Bytes: 4 KB\n", markdown);
            string console = ConsoleExporter.ToText(tree, options);
            Assert.Contains("2 KB", console);
            Assert.Contains("✓ Pass", console);
            Assert.Contains("[0]", console);
        }

        [Fact]
        public void RecordsAndTreesUseSemanticStructureAndExistingStatusPresenters() {
            RecordView record = new RecordView("Server");
            record.Field("State", TableCell.FromValue("Pass"), CellPresenters.StatusWord);
            record.Field("Notes", TableCell.FromValue("first\nsecond"));
            Tree tree = new Tree("Root");
            tree.Add("Child", StatusKind.Warn).Add("Leaf");
            string markdown = MarkdownExporter.ToMarkdown(new Rows(record, tree));
            Assert.Contains("| State | ✓ Pass |", markdown);
            Assert.Contains("| Notes | first<br>second |", markdown);
            Assert.Contains("- Root\n  - ▲ Child\n    - Leaf\n", markdown);
        }

        [Fact]
        public void CultureScopesAndCustomPresentersAreKeptInMarkdown() {
            Table table = new Table();
            table.Column(new TableColumn("Size") { Presenter = CellPresenters.Bytes });
            table.Values(1536);
            string markdown = MarkdownExporter.ToMarkdown(new CultureScope(table, CultureInfo.GetCultureInfo("pl-PL")), new ExportOptions { Culture = CultureInfo.GetCultureInfo("en-US") });
            Assert.Contains("| 1,5 KB |", markdown);
        }

        [Fact]
        public void ContentBearingContainersKeepTitlesCaptionsStatusAndFooters() {
            Panel panel = new Panel(new TextBlock("body"), "Deployment result") { HeaderRight = "3 hosts", Caption = "2 failures" };
            Dashboard dashboard = new Dashboard("Run result", panel) { Subtitle = "Production", Detail = "Failed", Status = StatusKind.Fail, Footer = "Review failures" };
            string markdown = MarkdownExporter.ToMarkdown(dashboard, new ExportOptions { Width = 100 });
            foreach (string value in new[] { "Run result", "Production", "Failed", "Deployment result", "3 hosts", "2 failures", "body", "Review failures" }) {
                Assert.Contains(value, markdown);
            }
        }

        [Fact]
        public void TestRunSummaryMarkdownKeepsGroupsSeverityReasonsAndTheReportLink() {
            TestRuns.TestRun run = new TestRuns.TestRun(() => TimeSpan.FromSeconds(3));
            run.TestFinished(new TestRuns.TestRecord("a", "MT.1 Legacy auth blocked", StatusKind.Fail) { Group = "Entra ID", Severity = Severity.High, Message = "Expected 1, but got 0." });
            run.TestFinished(new TestRuns.TestRecord("a", "MT.2 Lobby", StatusKind.Error) { Group = "Teams", Severity = Severity.Medium, Message = "Timed out." });
            run.TestFinished(new TestRuns.TestRecord("b", "EXO.1 Auditing", StatusKind.NotRun) { Group = "Exchange Online", ReasonCode = "ServiceNotConnected" });
            run.TestFinished(new TestRuns.TestRecord("a", "MT.3 Risk policy", StatusKind.Investigate) { Group = "Entra ID", Message = "Report-only." });
            run.Finished();
            var summary = new TestRuns.TestRunSummary(run.Snapshot()) { GroupLabel = "Product", ReportPath = "https://example.org/report.html" };
            string markdown = MarkdownExporter.ToMarkdown(summary, new ExportOptions { Width = 60 });
            Assert.Contains("| Product | Tests | Passed | Failed | Error | Investigate | Skipped | Not run | Severity | Test time |", markdown);
            Assert.Contains("| ✗ Entra ID | 2 | 0 | 1 | 0 | 1 | 0 | 0 | ▲ high | 0ms |", markdown);
            Assert.Contains("| **Total** | **4** | **0** | **1** | **1** | **1** | **0** | **1** | **▲ high** |", markdown);
            Assert.Contains("Not run: ServiceNotConnected 1", markdown);
            Assert.Contains("MT.2 Lobby", markdown);
            Assert.Contains("### To investigate\n\n| Test | Message | File | Line |", markdown);
            Assert.Contains("| MT.3 Risk policy | Report-only. |", markdown);
            Assert.Contains("Report: [https://example.org/report.html](https://example.org/report.html)", markdown);
        }

        [Fact]
        public void TestRunSummaryMarkdownEncodesParenthesesInTheReportLink() {
            var run = new TestRuns.TestRun(() => System.TimeSpan.Zero);
            run.Finished();
            var summary = new TestRuns.TestRunSummary(run.Snapshot()) { ReportPath = "https://example.org/report(1).html" };
            string markdown = MarkdownExporter.ToMarkdown(summary, new ExportOptions { Width = 60 });
            Assert.Contains("](https://example.org/report%281%29.html)", markdown);
        }

        [Fact]
        public void UnsupportedWidgetFallbackKeepsTheEffectiveScopedCulture() {
            IWidget widget = new CultureScope(new KeyValueList().Value("Amount", 12.5), CultureInfo.GetCultureInfo("pl-PL"));
            string markdown = MarkdownExporter.ToMarkdown(widget, new ExportOptions { Culture = CultureInfo.GetCultureInfo("en-US") });
            Assert.Contains("12,5", markdown);
            Assert.DoesNotContain("12.5", markdown);
        }

        [Fact]
        public void SemanticMarkdownSanitizesTerminalSequencesWithoutLosingLineBreaks() {
            string input = "\u001b[31mred\u001b[0m\r\n\u001b]8;;https://example.com\u0007link\u001b]8;;\u001b\\\u0001";
            Table table = new Table();
            table.Column("Value");
            table.Values(input);
            string markdown = MarkdownExporter.ToMarkdown(new Rows(table, new TextBlock(input) { IsMarkup = false }));
            Assert.Contains("| red<br>link |", markdown);
            Assert.EndsWith("red<br>link\n\n", markdown);
            Assert.Equal(-1, markdown.IndexOf('\u001b'));
            Assert.Equal(-1, markdown.IndexOf('\u0001'));
            Assert.DoesNotContain("https://example.com", markdown);
        }

        [Fact]
        public void LiteralProseAndTreeLabelsCannotBecomeMarkdownBlockSyntax() {
            Tree tree = new Tree("# Service");
            tree.Add("1. ordered").Add("---");
            string markdown = MarkdownExporter.ToMarkdown(new Rows(new TextBlock("---") { IsMarkup = false }, tree));
            Assert.StartsWith("\\---\n\n", markdown);
            Assert.Contains("- \\# Service\n  - 1\\. ordered\n    - \\---\n", markdown);
            Assert.Equal("export-marker\n\n", MarkdownExporter.ToMarkdown(new TextBlock("export-marker")));
        }

        [Fact]
        public void EmptyFrameIsAClosedCodeBlock() =>
            Assert.Equal("```text\n```\n", MarkdownExporter.ToMarkdown(new CellBuffer(0, 0)));

        [Fact]
        public void RecordingExportKeepsScrollbackAndLiteralTranscriptContent() {
            const string cast = "{\"version\":2,\"width\":20,\"height\":2}\n[0,\"o\",\"first\\r\\nsecond\\r\\nthird\\r\\nlast\"]\n";
            SessionRecording recording = SessionRecording.Read(new StringReader(cast));
            Assert.Equal("```text\nfirst\nsecond\nthird\nlast\n```\n", MarkdownExporter.ToMarkdown(recording));
        }

        [Fact]
        public void DashboardEventsExportMarkdownFramesInsteadOfAnHtmlFallback() {
            LiveTable table = new LiveTable(new Table().Column("Name"), "rows");
            var events = new[] { new LiveEvent("rows", "add", key: "1", text: "first") };
            string markdown = MarkdownExporter.ReplayToMarkdown(table, events, new RecordingExportOptions { Width = 40, Height = 5 });
            Assert.Contains("### 00:00:00", markdown);
            Assert.Contains("```text", markdown);
            Assert.Contains("first", markdown);
            Assert.DoesNotContain("<html", markdown);
        }

        [Fact]
        public void NullWidgetAndFrameAreRejected() {
            Assert.Throws<ArgumentNullException>(() => MarkdownExporter.ToMarkdown((IWidget)null!));
            Assert.Throws<ArgumentNullException>(() => MarkdownExporter.ToMarkdown((CellBuffer)null!));
        }

        [Fact]
        public void TreeEndsAtACycleAndKeepsItsValueColumns() {
            var tree = new Tree("Groups");
            tree.ValueColumns.Add(new TableColumn("Members") { Key = "members" });
            TreeNode admins = tree.Add("Admins");
            admins.Values["members"] = TableCell.FromValue(12);
            TreeNode nested = admins.Add("Nested");
            nested.Add(admins);
            string markdown = MarkdownExporter.ToMarkdown(tree);
            Assert.Contains("- Admins · Members: 12", markdown);
            Assert.Contains("cycle", markdown);
        }
    }
}
