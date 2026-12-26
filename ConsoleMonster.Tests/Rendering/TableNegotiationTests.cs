using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Canvas;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Rendering {
    /// <summary>Width negotiation, overflow, stable widths, cards, record views, groups, totals and top-N.</summary>
    public sealed class TableNegotiationTests {
        private static string Render(Table table, int width, GlyphTier tier = GlyphTier.Full, ThemeDensity? density = null) {
            return TableShowcaseGoldenTests.WithInvariantCulture(() => Terminal.RenderText(table, TerminalProfile.Fixed(width, 60, ColorDepth.None, tier).WithDensity(density), Theme.Dark));
        }

        private static Table Wide() {
            Table table = new Table { Border = TableBorder.Rounded };
            table.Column(new TableColumn("Host") { IsKey = true });
            table.Column(new TableColumn("Site") { Priority = 1 });
            table.Column(new TableColumn("Owner") { Priority = 0 });
            table.Column(new TableColumn("Status") { Priority = 9, Presenter = CellPresenters.Status });
            table.Column(new TableColumn("Notes") { Priority = 0 });
            table.Values("dc01.ad.adatum.com", "Warsaw-HQ", "Przemyslaw Klys", StatusKind.Pass, "primary domain controller");
            table.Values("dc02.ad.adatum.com", "Krakow-Branch", "Ada Lovelace", StatusKind.Fail, "replication lag");
            return table;
        }

        [Fact]
        public void Negotiation_TooNarrow_HidesLowestPriorityRightmostFirstAndNamesThem() {
            Table table = Wide();
            table.CardsBelow = 0;
            Assert.Contains("+1 column (Notes)", Render(table, 64));
            string text = Render(table, 56);
            Assert.Contains("+2 columns (Owner, Notes)", text);
            Assert.Contains("Site", text);
            Assert.Contains("Status", text);
            Assert.True(text.Split('\n').All(line => line.Length <= 56));
        }

        [Fact]
        public void Negotiation_KeyColumn_NeverHides() {
            Table table = Wide();
            table.CardsBelow = 0;
            string text = Render(table, 30);
            Assert.Contains("Host", text);
            Assert.Contains("dc01", text);
        }

        [Fact]
        public void Negotiation_BelowCardThreshold_RendersRecordCards() {
            string text = Render(Wide(), 40);
            Assert.Contains("2 records", text);
            Assert.Contains("dc02.ad.adatum.com", text);
            Assert.Contains("Owner", text);
            Assert.Contains("Ada Lovelace", text);
            Assert.DoesNotContain("columns (", text);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CardsAndRecords_KeepExplicitTruncationAndOmissionHint(bool cards) {
            Table table = new Table { Caption = "+3 more rows", AlwaysCards = cards };
            table.Column(new TableColumn("Name") { IsKey = true });
            table.Column(new TableColumn("Command") { Overflow = ColumnOverflow.Truncate, MaxLines = 1 });
            table.Column(new TableColumn("Notes") { MaxLines = 2 });
            table.Values("api-01", "Get-Inventory -ComputerName api-01 -OutputPath /reports/very-long-file.json", "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen");
            string text = Render(table, 40);
            Assert.Contains("+3 more rows", text);
            Assert.Contains("Get-Inventory", text);
            Assert.DoesNotContain("very-long-file.json", text);
            Assert.Contains("…", text);
            Assert.True(text.Split('\n').Length < 10);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SparseCardsAndRecords_KeepTheirIdentity(bool cards) {
            Table table = new Table { AlwaysCards = cards };
            table.Column(new TableColumn("Name") { IsKey = true });
            table.Column("Owner").Column("Note");
            table.Values("api-01", null, null);
            Assert.Contains("api-01", Render(table, 48));
        }

        [Theory]
        [InlineData(false, 0)]
        [InlineData(true, 0)]
        [InlineData(false, 1)]
        [InlineData(true, 1)]
        public void CardsAndRecords_NeverOverflow_PreservesTheCompleteValue(bool cards, int maxLines) {
            const string identifier = "https://example.test/a-long-identifier-that-must-survive/";
            Table table = new Table { AlwaysCards = cards };
            table.Column(new TableColumn("Name") { IsKey = true });
            table.Column(new TableColumn("Identifier") { Overflow = ColumnOverflow.Never, MaxLines = maxLines });
            table.Column("Note");
            table.Values("api-01", identifier, "Ready");
            string text = Render(table, 40);
            Assert.DoesNotContain("…", text);
            Assert.Contains(identifier, text.Replace("\n", string.Empty).Replace(" ", string.Empty));
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void CardsAndRecords_WrappedValues_UseTheTableLimitUnlessExplicitlyUnlimited(bool cards, bool unlimited) {
            Table table = new Table { AlwaysCards = cards, WrapLines = 2 };
            table.Column(new TableColumn("Name") { IsKey = true });
            table.Column(new TableColumn("Notes") { MaxLines = unlimited ? TableColumn.Unlimited : 0 });
            table.Column("State");
            table.Values("api-01", string.Concat(Enumerable.Repeat("one two three four five six seven eight nine ten ", 4)) + "TAIL", "Ready");
            string text = Render(table, 40);
            if (unlimited) {
                Assert.Contains("TAIL", text);
                Assert.DoesNotContain("…", text);
            } else {
                Assert.DoesNotContain("TAIL", text);
                Assert.Contains("…", text);
            }
        }

        [Fact]
        public void Negotiation_SingleRow_RendersRecordView() {
            Table table = new Table { Title = "dc01" };
            table.Column("Host").Column("Site").Column("Owner");
            table.Values("dc01", "Warsaw", null);
            string text = Render(table, 60);
            Assert.Contains("Site", text);
            Assert.Contains("Warsaw", text);
            Assert.DoesNotContain("Owner", text);
            Assert.DoesNotContain("╭", text);
        }

        [Theory]
        [InlineData(ColumnOverflow.Truncate, "C:\\ProgramData\\DnsC…")]
        [InlineData(ColumnOverflow.TruncateMiddle, "…\\cache\\A.json")]
        public void Overflow_TruncateModes_KeepTheExpectedEnd(ColumnOverflow overflow, string expected) {
            Table table = new Table { Border = TableBorder.None, RecordViewRows = 0, CardsBelow = 0 };
            table.Column(new TableColumn("Path") { Overflow = overflow, Width = 20 });
            table.Values(@"C:\ProgramData\DnsCache\A.json");
            string text = Render(table, 40);
            Assert.Contains(overflow == ColumnOverflow.Truncate ? expected : "A.json", text);
            Assert.Contains("…", text);
        }

        [Fact]
        public void Overflow_WrapWithMaxLines_EndsWithEllipsis() {
            Table table = new Table { Border = TableBorder.None, RecordViewRows = 0, CardsBelow = 0 };
            table.Column(new TableColumn("Data") { Overflow = ColumnOverflow.Wrap, MaxLines = 2, Width = 12 });
            table.Values("v=spf1 include:spf.protection.outlook.com include:_spf.google.com -all");
            string[] lines = Render(table, 30).Split('\n').Where(l => l.Trim().Length > 0).ToArray();
            Assert.Equal(3, lines.Length);
            Assert.EndsWith("…", lines[2].TrimEnd());
        }

        [Fact]
        public void StableWidths_LiveValuesShrink_ColumnsKeepTheirWidth() {
            Table table = new Table { Border = TableBorder.None, RecordViewRows = 0 };
            table.Column("Name").Column("Detail");
            table.Values("a", "a fairly long detail value");
            table.Values("b", "x");
            int before = Render(table, 80).Split('\n')[0].TrimEnd().Length;
            Table again = table;
            again.Rows[0][1] = TableCell.FromValue("short");
            int after = Render(again, 80).Split('\n')[0].TrimEnd().Length;
            Assert.Equal(before, after);
        }

        [Theory]
        [InlineData(3, 0, true, "Compu…  …  Notes")]
        [InlineData(1, 0, true, "ComputerName  PendingRebootCount  Notes")]
        [InlineData(3, 0, false, "ComputerName  PendingRebootCount  Notes")]
        public void StableWidths_RuleHeadersThatBorrowFromText_KeepTheirWidthWhenTheTextChanges(int linesBefore, int linesAfter, bool stable, string expected) {
            static string Notes(int lines) => lines == 0 ? "short" : string.Join("\n", Enumerable.Repeat(new string('x', 109), lines));
            Table table = new Table { Border = TableBorder.Rule, CardsBelow = 0, RecordViewRows = 0, StableWidths = stable };
            table.Column(new TableColumn("ComputerName") { IsKey = true });
            table.Column("PendingRebootCount").Column("Notes");
            table.Values("WEB-01", "2", Notes(linesBefore));
            string before = Render(table, 120).Split('\n')[1];
            table.Rows[0][2] = TableCell.FromValue(Notes(linesAfter));
            string[] after = Render(table, 120).Split('\n');
            Assert.Equal(expected, after[0].TrimEnd());
            if (stable) { Assert.Equal(before, after[1]); }
            // A narrower frame still takes the space it needs.
            Assert.All(Render(table, 70).Split('\n'), line => Assert.True(line.Length <= 70, line));
        }

        [Fact]
        public void StableWidths_TextThatOutgrowsTheBorrowedWidth_ShowsWholeAndKeepsTheNewWidths() {
            Table table = new Table { Border = TableBorder.Rule, CardsBelow = 0, RecordViewRows = 0 };
            table.Column(new TableColumn("ComputerName") { IsKey = true });
            table.Column("PendingRebootCount").Column("Notes");
            table.Values("WEB-01", "2", new string('x', 109));
            Assert.StartsWith("ComputerName  PendingRebootCount  Notes", Render(table, 120));
            table.Rows[0][2] = TableCell.FromValue(new string('x', 327));
            string grown = Render(table, 120);
            Assert.Equal(327, grown.Count(ch => ch == 'x'));
            // Shorter text again: the columns stay where the longer text put them.
            table.Rows[0][2] = TableCell.FromValue(new string('x', 109));
            string[] shorter = Render(table, 120).Split('\n');
            Assert.Equal(grown.Split('\n')[0].TrimEnd(), shorter[0].TrimEnd());
            Assert.Equal(grown.Split('\n')[1].TrimEnd(), shorter[1].TrimEnd());
        }

        [Fact]
        public void StableWidths_TextThatIsCleared_KeepsTheBorrowedWidths() {
            Table table = new Table { Border = TableBorder.Rule, CardsBelow = 0, RecordViewRows = 0 };
            table.Column(new TableColumn("ComputerNumber") { IsKey = true });
            table.Column("PendingRebootCount").Column("Notes");
            table.Values(1, 2, new string('x', 109));
            string[] before = Render(table, 120).Split('\n');
            Assert.StartsWith("ComputerNumber  PendingRebootCount  Notes", before[0]);
            table.Rows[0][2] = TableCell.FromValue(string.Empty);
            Assert.Equal(before.Take(2), Render(table, 120).Split('\n').Take(2));
        }

        [Theory]
        [InlineData("Notes truncates")]
        [InlineData("Notes truncates in the middle")]
        [InlineData("Notes has a fixed width")]
        [InlineData("Notes has a minimum width")]
        [InlineData("Notes has a maximum width")]
        [InlineData("Notes shows one line")]
        [InlineData("the table shows one line")]
        [InlineData("the count has a fixed width")]
        [InlineData("the count has a maximum width")]
        [InlineData("the count has a short header")]
        [InlineData("the count is below the row")]
        [InlineData("the key has another header")]
        public void StableWidths_SettingChangedBetweenRenders_MatchesATableMadeWithIt(string setting) {
            void Set(Table table, bool on) {
                TableColumn count = table.Columns[1];
                TableColumn notes = table.Columns[2];
                switch (setting) {
                    case "Notes truncates": notes.Overflow = on ? ColumnOverflow.Truncate : ColumnOverflow.Wrap; break;
                    case "Notes truncates in the middle": notes.Overflow = on ? ColumnOverflow.TruncateMiddle : ColumnOverflow.Wrap; break;
                    case "Notes has a fixed width": notes.Width = on ? 109 : null; break;
                    case "Notes has a minimum width": notes.MinWidth = on ? 109 : null; break;
                    case "Notes has a maximum width": notes.MaxWidth = on ? 70 : null; break;
                    case "Notes shows one line": notes.MaxLines = on ? 1 : 0; break;
                    case "the table shows one line": table.WrapLines = on ? 1 : 3; break;
                    case "the count has a fixed width": count.Width = on ? 4 : null; break;
                    case "the count has a maximum width": count.MaxWidth = on ? 4 : null; break;
                    case "the count has a short header": count.ShortHeader = on ? "Reboots" : null; break;
                    case "the count is below the row": count.Placement = on ? ColumnPlacement.Below : ColumnPlacement.Inline; break;
                    case "the key has another header": table.Columns[0].Header = on ? "Name" : "ComputerName"; break;
                    default: throw new ArgumentOutOfRangeException(nameof(setting));
                }
            }
            Table Create(bool on) {
                Table table = new Table { Border = TableBorder.Rule, CardsBelow = 0, RecordViewRows = 0, WrapLines = 3 };
                table.Column(new TableColumn("ComputerName") { IsKey = true });
                table.Column(new TableColumn("PendingRebootCount") { BelowWidth = 200 }).Column("Notes");
                table.Values("WEB-01", "2", new string('x', 109));
                Set(table, on);
                return table;
            }
            Assert.NotEqual(Render(Create(false), 120), Render(Create(true), 120));
            foreach (bool on in new[] { true, false }) {
                Table changed = Create(!on);
                Render(changed, 120);
                Set(changed, on);
                Assert.Equal(Render(Create(on), 120), Render(changed, 120));
            }
        }

        [Fact]
        public void StableWidths_ColumnsReplacedAfterARender_BorrowForTheirOwnHeaders() {
            Table<ServerNote> table = Table.For(new[] { new ServerNote() });
            table.Border = TableBorder.Rule;
            table.CardsBelow = 0;
            table.RecordViewRows = 0;
            Assert.DoesNotContain("PendingRebootCount", Render(table, 120));
            table.Column("MachineLabel", note => note.ComputerName, column => column.IsKey = true)
                .Column("OutstandingCount", note => note.PendingRebootCount)
                .Column("Detail", note => note.Notes.Substring(0, 109));
            string replaced = Render(table, 120);
            Assert.StartsWith("MachineLabel  OutstandingCount  Detail", replaced);
            Assert.Equal(109, replaced.Count(ch => ch == 'x'));
        }

        [Fact]
        public void RuleTable_ShortHeaderLongerThanTheHeader_TakesNoWidthFromText() {
            Table table = new Table { Border = TableBorder.Rule, CardsBelow = 0, RecordViewRows = 0 };
            table.Column(new TableColumn("Id") { IsKey = true, ShortHeader = "Identifier" }).Column("Notes");
            table.Values("42", new string('x', 116));
            string[] lines = Render(table, 120).Split('\n');
            Assert.StartsWith("Id  Notes", lines[0]);
            Assert.Contains(new string('x', 116), lines[2]);
        }

        private sealed class ServerNote {
            public string ComputerName { get; } = "WEB-01";
            public string PendingRebootCount { get; } = "2";
            public string Notes { get; } = new string('x', 327);
        }

        [Fact]
        public void Groups_SubtotalsAndTotals_SumPerGroupAndOverall() {
            Table table = new Table { Border = TableBorder.None, ShowSubtotals = true, ShowTotals = true, RecordViewRows = 0 };
            table.Column(new TableColumn("Target") { IsKey = true });
            table.Column(new TableColumn("Failed") { Aggregate = ColumnAggregate.Sum, Presenter = CellPresenters.Number });
            table.Column(new TableColumn("Took") { Aggregate = ColumnAggregate.Sum, Presenter = CellPresenters.Duration });
            table.Group("Domains");
            table.Values("ad", 2, TimeSpan.FromSeconds(10));
            table.Values("eu", 1, TimeSpan.FromSeconds(20));
            table.Group("Controllers");
            table.Values("dc01", 4, TimeSpan.FromSeconds(30));
            string text = Render(table, 60);
            Assert.Contains("Domains · 2", text);
            Assert.Matches(@"Subtotal\s+3\s+30 s", text);
            Assert.Matches(@"Subtotal\s+4\s+30 s", text);
            Assert.Matches(@"Total\s+7\s+1 m 00 s", text);
        }

        [Fact]
        public void TopN_MaxRowsAndTotalRowCount_ShowsTheShowingFooter() {
            Table table = new Table { Border = TableBorder.None, MaxRows = 2, TotalRowCount = 1234, RecordViewRows = 0 };
            table.Column("Name");
            table.Values("a");
            table.Values("b");
            table.Values("c");
            string text = Render(table, 40);
            Assert.Contains("Showing 2 of 1,234", text);
            Assert.DoesNotContain(" c", text);
        }

        [Fact]
        public void DataBar_ScalesToColumnMaximumAndKeepsTheNumber() {
            Table table = new Table { Border = TableBorder.None, RecordViewRows = 0 };
            table.Column("Name").Column(new TableColumn("Score") { Presenter = CellPresenters.DataBar });
            table.Values("full", 100);
            table.Values("half", 50);
            string[] lines = Render(table, 40).Split('\n');
            int full = lines[1].Count(ch => ch == '▆');
            int half = lines[2].Count(ch => ch == '▆');
            Assert.True(full > half && half > 0, full + " vs " + half);
            Assert.Contains("100", lines[1]);
        }

        [Theory]
        [InlineData(TableBorder.Rounded)]
        [InlineData(TableBorder.Square)]
        [InlineData(TableBorder.Minimal)]
        public void Table_HeaderSeparator_IsFollowedDirectlyByTheFirstRow(TableBorder border) {
            Table table = Wide();
            table.Border = border;
            string[] lines = Render(table, 120).Replace("\r\n", "\n").Split('\n');
            int header = Array.FindIndex(lines, line => line.Contains("Host"));
            Assert.True(header >= 0);
            // Header, one separator row, then data: no blank padding row in between.
            Assert.Contains("dc01.ad.adatum.com", lines[header + 2]);
        }

        [Fact]
        public void Table_FirstGroupHeading_IsTheHeaderSeparator() {
            Table grouped = new Table { Border = TableBorder.Rounded };
            grouped.Column(new TableColumn("Host") { IsKey = true });
            grouped.Column(new TableColumn("Status") { Presenter = CellPresenters.Status });
            grouped.Group("Domain controllers");
            grouped.Values("dc01.example.test", StatusKind.Pass);
            string[] lines = Render(grouped, 80).Replace("\r\n", "\n").Split('\n');
            int header = Array.FindIndex(lines, line => line.Contains("Host"));
            Assert.StartsWith("├─ Domain controllers · 1 ", lines[header + 1]);
            Assert.EndsWith("┤", lines[header + 1].TrimEnd());
            Assert.Contains("dc01.example.test", lines[header + 2]);
        }

        [Theory]
        [InlineData(TableBorder.Rounded, "├─ Beta · 1 ", "┼")]
        [InlineData(TableBorder.Square, "├─ Beta · 1 ", "┼")]
        [InlineData(TableBorder.Double, "╠═ Beta · 1 ", "╬")]
        public void Table_GroupHeadings_AreLabelledRulesThatKeepTheColumnsJoined(TableBorder border, string heading, string cross) {
            Table grouped = new Table { Border = border, RecordViewRows = 0 };
            grouped.Column(new TableColumn("Name") { IsKey = true });
            grouped.Column(new TableColumn("Size"));
            grouped.Column(new TableColumn("Kind"));
            grouped.Group("Alpha");
            grouped.Values("a1", 1, "x");
            grouped.Values("a2", 2, "y");
            grouped.Group("Beta");
            grouped.Values("b1", 3, "z");
            string[] lines = Render(grouped, 60).Replace("\r\n", "\n").Split('\n');
            string rule = Array.Find(lines, line => line.Contains("Beta"))!;
            Assert.StartsWith(heading, rule);
            Assert.Contains(cross, rule);
            // No line inside the table interrupts the column lines: every body line has the same width as the top rule.
            int width = lines[0].TrimEnd().Length;
            Assert.All(lines.Where(line => line.Length > 0 && !line.StartsWith(" ", StringComparison.Ordinal)), line => Assert.Equal(width, line.TrimEnd().Length));
        }

        [Fact]
        public void Table_GroupCutByTop_ShowsShownOfTotalAndTheGroupCount() {
            Table grouped = new Table { Border = TableBorder.Rounded, MaxRows = 3, RecordViewRows = 0 };
            grouped.Column(new TableColumn("Name") { IsKey = true });
            grouped.Column(new TableColumn("Size"));
            grouped.Group("Alpha");
            grouped.Values("a1", 1);
            grouped.Values("a2", 2);
            grouped.Group("Beta");
            grouped.Values("b1", 3);
            grouped.Values("b2", 4);
            grouped.Values("b3", 5);
            grouped.Group("Gamma");
            grouped.Values("c1", 6);
            string text = Render(grouped, 60);
            Assert.Contains("Alpha · 2 ", text);
            Assert.Contains("Beta · 1 of 3 ", text);
            Assert.DoesNotContain("Gamma", text);
            Assert.Contains("Showing 3 of 6 · 2 of 3 groups", text);
        }

        [Theory]
        [InlineData(ThemeDensity.Comfortable)]
        [InlineData(ThemeDensity.Compact)]
        public void Table_GroupHeadingWiderThanTheFirstColumn_WidensItSoNoColumnLineIsCovered(ThemeDensity density) {
            Table grouped = new Table { Border = TableBorder.Rounded, RecordViewRows = 0 };
            grouped.Column(new TableColumn("Host"));
            grouped.Column(new TableColumn("Name"));
            grouped.Column(new TableColumn("Size"));
            grouped.Group("Small");
            grouped.Values("dc01.example.test", "dc01", 3);
            grouped.Group("Domain controllers");
            grouped.Values("dc02.example.test", "dc02", 4);
            string[] lines = Render(grouped, 80, density: density).Replace("\r\n", "\n").Split('\n');
            string row = Array.Find(lines, line => line.Contains("dc02"))!;
            foreach (string rule in lines.Where(line => line.Contains("Small") || line.Contains("Domain controllers"))) {
                for (int i = 0; i < row.Length; i++) {
                    if (row[i] == '│') {
                        Assert.True(i < rule.Length && "├┼┤".IndexOf(rule[i]) >= 0, $"column line at {i} is covered in '{rule}'");
                    }
                }
            }
        }

        [Fact]
        public void Table_GroupHeadingFarWiderThanANarrowFirstColumn_CrossesInsteadOfStretchingIt() {
            Table grouped = new Table { Border = TableBorder.Rounded, RecordViewRows = 0 };
            grouped.Column(new TableColumn("Id"));
            grouped.Column(new TableColumn("Name"));
            grouped.Group("A rather long group heading");
            grouped.Values(1, "a");
            string[] lines = Render(grouped, 80).Replace("\r\n", "\n").Split('\n');
            string row = Array.Find(lines, line => line.Contains(" a "))!;
            // The Id column keeps its own width ("│ Id │"); the table is still wide enough for the whole heading.
            Assert.Equal(5, row.IndexOf('│', 1));
            Assert.Contains("A rather long group heading · 1", string.Join("\n", lines));
            Assert.EndsWith("┤", Array.Find(lines, line => line.Contains("A rather long"))!.TrimEnd());
        }

        [Fact]
        public void Table_GroupHeadings_DoNotWidenAColumnPastItsMaxWidth() {
            Table grouped = new Table { Border = TableBorder.Rounded, RecordViewRows = 0 };
            grouped.Column(new TableColumn("Id") { MaxWidth = 4 });
            grouped.Column(new TableColumn("Name"));
            grouped.Group("Domain controllers");
            grouped.Values(1, "dc01");
            string[] lines = Render(grouped, 80).Replace("\r\n", "\n").Split('\n');
            string row = Array.Find(lines, line => line.Contains("dc01"))!;
            // "│ " + at most 4 + " │"
            Assert.InRange(row.IndexOf('│', 1), 1, 7);
            Assert.Contains("Domain controllers · 1", string.Join("\n", lines));
        }

        [Fact]
        public void Table_WithoutAHeader_FirstGroupHeadingIsTheTopRule() {
            Table grouped = new Table { Border = TableBorder.Rounded, ShowHeader = false, RecordViewRows = 0 };
            grouped.Column(new TableColumn("Name") { IsKey = true });
            grouped.Column(new TableColumn("Size"));
            grouped.Group("Alpha");
            grouped.Values("a1", 1);
            grouped.Group("Beta");
            grouped.Values("b1", 2);
            string[] lines = Render(grouped, 40).Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            Assert.StartsWith("╭─ Alpha · 1 ", lines[0]);
            Assert.EndsWith("╮", lines[0].TrimEnd());
            Assert.Contains("a1", lines[1]);
            Assert.StartsWith("├─ Beta · 1 ", lines[2]);
            Assert.StartsWith("╰", lines[lines.Length - 1]);
            Assert.Equal(5, lines.Length);
        }

        [Fact]
        public void Table_WindowStartingOnAGroupHeading_DrawsItInPlaceOfTheHeaderSeparator() {
            Table grouped = new Table { Border = TableBorder.Rounded, RecordViewRows = 0 };
            grouped.Column(new TableColumn("Name") { IsKey = true });
            grouped.Column(new TableColumn("Size"));
            grouped.Group("Alpha");
            grouped.Values("a1", 1);
            grouped.Group("Beta");
            grouped.Values("b1", 2);
            RenderContext context = new RenderContext(TerminalProfile.Fixed(40, 20, ColorDepth.None, GlyphTier.Full), Theme.Dark);
            // Rows: 0 Alpha, 1 a1, 2 Beta, 3 b1. A window from row 2 starts on the Beta heading.
            CellBuffer buffer = grouped.RenderWindow(40, 2, 2, context, out int headHeight, out List<int> rowLines, out _);
            string[] lines = buffer.ToPlainText().Replace("\r\n", "\n").Split('\n');
            Assert.Equal(2, headHeight);
            Assert.Contains("Name", lines[1]);
            Assert.StartsWith("├─ Beta · 1 ", lines[2]);
            Assert.Contains("b1", lines[3]);
            Assert.Equal(new List<int> { 2, 3 }, rowLines);
        }

        [Fact]
        public void Table_TooNarrowForAGroupLabel_KeepsTheRuleAndItsBorder() {
            Table grouped = new Table { Border = TableBorder.Rounded, RecordViewRows = 0 };
            grouped.Column(new TableColumn("N"));
            grouped.Group("Alpha");
            grouped.Values("a");
            string[] lines = Render(grouped, 5).Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            string rule = lines[2];
            Assert.StartsWith("├", rule);
            Assert.EndsWith("┤", rule.TrimEnd());
            Assert.Equal(lines[0].TrimEnd().Length, rule.TrimEnd().Length);
        }

        [Fact]
        public void Table_SingleGroupedRow_RecordViewKeepsTheGroupHeading() {
            Table grouped = new Table { Border = TableBorder.Rounded };
            grouped.Column(new TableColumn("Id"));
            grouped.Column(new TableColumn("Cpu"));
            grouped.Column(new TableColumn("Handles"));
            grouped.Group("pwsh");
            grouped.Values(4242, 1.5, 300);
            string[] lines = Render(grouped, 60).Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            Assert.Contains(lines, line => line.Trim().StartsWith("pwsh", StringComparison.Ordinal) && line.Contains("1"));
            Assert.Contains(lines, line => line.Contains("Handles"));
            Assert.DoesNotContain(lines, line => line.Contains("record"));
        }

        [Fact]
        public void Table_MinimalAndNoneBorders_ShowGroupHeadings() {
            foreach (TableBorder border in new[] { TableBorder.Minimal, TableBorder.None }) {
                Table grouped = new Table { Border = border, RecordViewRows = 0 };
                grouped.Column(new TableColumn("Name") { IsKey = true });
                grouped.Column(new TableColumn("Size"));
                grouped.Group("Alpha");
                grouped.Values("a1", 1);
                Assert.Contains("Alpha · 1", Render(grouped, 40));
            }
        }
    }
}
