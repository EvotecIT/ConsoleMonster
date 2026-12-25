using System;
using System.Linq;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Styling;
using ConsoleMonster.Testing;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Widgets;

public sealed class ConsoleViewLayoutTests {
    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    public void StreamingHeader_NaturalFrameWidth_IncludesTheStreamingFact(int width) {
        ViewHeader header = new ViewHeader("Users", null, "corp.contoso.com") { Streaming = true };
        string text = TestTerminal.RenderText(new ConsoleViewFrame(header), width);
        Assert.Single(text.Split('\n'), line => !string.IsNullOrWhiteSpace(line));
        Assert.Contains("Users · corp.contoso.com · streaming", text);
    }

    [Fact]
    public void Tree_EightyColumnsWithWideValues_KeepsIdentityAndContinuesRoles() {
        Tree tree = new Tree { ValuePlacement = TreeValuePlacement.AfterLabel, ShowValueHeaders = false };
        tree.ValueColumns.Add(new TableColumn("Roles") { Priority = 3, MaxWidth = 54 });
        tree.ValueColumns.Add(new TableColumn("State") { Priority = 9, MaxWidth = 36 });
        TreeNode node = tree.Add("CORP-DC01"); node.Values["Roles"] = "GC PDC RID infrastructure schema naming administrator";
        node.Values["State"] = "1 failing partnership";
        string text = TestTerminal.RenderText(new ConsoleViewFrame(new ViewHeader("Forest"), tree), 80);
        Assert.Contains("CORP-DC01", text); Assert.Contains("1 failing partnership", text); Assert.Contains("administrator", text);
        Assert.All(text.Split('\n'), line => Assert.InRange(ConsoleMonster.Text.DisplayWidth.Measure(line), 0, 80));
    }

    [Fact]
    public void Matrix_NumberedRectangularAxes_KeysBothAxesAndKeepsLiteralMarkup() {
        Matrix matrix = new Matrix(new[] { new MatrixLabel("HQ [bold]West[/]"), new MatrixLabel("Branch") },
            new[] { new MatrixLabel("_ldap"), new MatrixLabel("_kerberos"), new MatrixLabel("_gc"), new MatrixLabel("_kpasswd") }) { InlineAxes = true, MinCellWidth = 22, ShowLegend = false };
        matrix.Cell(0, 0, StatusKind.Pass, "registered");
        string text = TestTerminal.RenderText(matrix, 60);
        Assert.Contains("1 HQ [bold]West[/]", text); Assert.Contains("2 Branch", text);
        foreach (string service in new[] { "1 _ldap", "2 _kerberos", "3 _gc", "4 _kpasswd" }) Assert.Contains(service, text);
        Assert.Contains("Rows", text); Assert.Contains("Columns", text);
        Assert.All(text.Split('\n'), line => Assert.InRange(ConsoleMonster.Text.DisplayWidth.Measure(line), 0, 60));
    }

    [Fact]
    public void FactFlow_OverlongEvidence_WrapsWithoutDiscardingTheTail() {
        string evidence = "query unavailable; missing/stale conclusions withheld; observed 2026-01-15 12:00";
        string text = TestTerminal.RenderText(new FactFlow(evidence), 39);
        Assert.Equal(evidence.Replace(" ", ""), string.Concat(text.Where(character => !char.IsWhiteSpace(character))));
        Assert.All(text.Split('\n'), line => Assert.InRange(ConsoleMonster.Text.DisplayWidth.Measure(line), 0, 39));
    }

    [Theory]
    [InlineData(GlyphTier.Full, " · ")]
    [InlineData(GlyphTier.Basic, " · ")]
    [InlineData(GlyphTier.Ascii, " | ")]
    public void FactsAndFrameLegendsShareTierSeparatorsWithoutConfusingLiteralMarkers(GlyphTier tier, string separator) {
        var profile = TestTerminal.Profile(100, glyphs: tier);
        var context = Terminal.CreateContext(profile, Theme.Dark);
        string facts = Terminal.RenderText(new FactFlow("current", "failing"), profile);
        Assert.Equal("current" + separator + "failing", facts.TrimEnd());
        string separated = Terminal.RenderText(new TextBlock("current [muted]·[/] failing") { IsMarkup = true, WrapSeparator = " · " }, profile);
        Assert.Equal("current" + separator + "failing", separated.TrimEnd());
        var frame = new ConsoleMonster.Frames.DashboardFrame("Replication");
        frame.Legend.Add(ConsoleMonster.Frames.HealthState.Healthy, "current");
        frame.Legend.Add("·", "no partnership");
        string legend = Terminal.RenderText(frame, profile);
        Assert.Contains(tier == GlyphTier.Ascii ? "| (-) no partnership" : "· (·) no partnership", legend);
    }

    [Fact]
    public void Tree_NaturalWidthBelowTierBoundary_KeepsWideProfileValueColumns() {
        Tree tree = new Tree { ValuePlacement = TreeValuePlacement.AfterLabel, ShowValueHeaders = false };
        tree.ValueColumns.Add(new TableColumn("Type") { Priority = 1 });
        tree.ValueColumns.Add(new TableColumn("State") { Priority = 8 });
        TreeNode node = tree.Add("Domain Administrators"); node.Values["Type"] = "group"; node.Values["State"] = "cycle";
        string text = TestTerminal.RenderText(new ConsoleViewFrame(new ViewHeader("Root"), tree), 120);
        Assert.Contains("Domain Administrators", text); Assert.Contains("group", text); Assert.Contains("cycle", text);
    }

    [Fact]
    public void GroupedStream_NarrowBelowColumn_KeepsEveryRowsEvidenceAndOneHeader() {
        TableColumn[] columns = {
            new TableColumn("Name") { IsKey = true, MinWidth = 16 },
            new TableColumn("State") { MinWidth = 10 },
            new TableColumn("Evidence") { Placement = ColumnPlacement.Below }
        };
        GroupedStreamingTable<string, int> stream = new GroupedStreamingTable<string, int>(columns, _ => "",
            name => new TableCell[] { name, "failed", "evidence for " + name }, _ => 0, (count, _) => count + 1,
            (_, count, _) => TextBlock.Plain(count + " complete")) { Border = TableBorder.Rule, RepeatHeaderPerGroup = false };
        var context = Terminal.CreateContext(TerminalProfile.Fixed(60, 24, ColorDepth.None, GlyphTier.Full));
        string text = string.Join("\n", stream.RenderChunks(new[] { "first", "second" }, 58, context).Select(block => block.ToPlainText()));
        Assert.Contains("evidence for first", text);
        Assert.Contains("evidence for second", text);
        Assert.Contains("2 complete", text);
        Assert.Equal(1, text.Split('\n').Count(line => line.Contains("Name")));
        Assert.DoesNotContain("+1 column", text);
    }

    [Fact]
    public void NaturalFrame_AtSixtyColumns_KeepsTheGridTier() {
        Table table = new Table { Border = TableBorder.Rule, RecordViewRows = 0, CardsBelow = 60 };
        table.Column(new TableColumn("Name") { IsKey = true, MinWidth = 20 });
        table.Column(new TableColumn("State") { MinWidth = 20 });
        table.Column(new TableColumn("Detail") { MinWidth = 30, Priority = -1 });
        table.Row("CORP-DC01", "failed", "extra evidence");
        string text = TestTerminal.RenderText(new ConsoleViewFrame(new ViewHeader("Services"), table), 60);
        Assert.Contains("Name", text.Split('\n')[2]);
        Assert.Contains("State", text.Split('\n')[2]);
        Assert.Contains("CORP-DC01", text);
        Assert.DoesNotContain("Name:", text);
    }

    [Theory]
    [InlineData(80, "ComputerName  Pending  LastPatchedDays")]
    [InlineData(34, "ComputerName  Pending  Las…")]
    [InlineData(20, "Compute…  P…  Las…")]
    public void RuleTable_HeadersWiderThanTheirValues_UseSpareWidthOnly(int width, string expected) {
        Table table = new Table { Border = TableBorder.Rule, RecordViewRows = 0, CardsBelow = 0 };
        table.Column(new TableColumn("ComputerName") { IsKey = true });
        table.Column(new TableColumn("PendingRebootCount") { ShortHeader = "Pending" });
        table.Column(new TableColumn("LastPatchedDays"));
        table.Row("WEB-0001", "12", "2026");
        string[] lines = TestTerminal.RenderText(table, width).Split('\n');
        Assert.Equal(expected, lines[0].TrimEnd());
        Assert.Contains("2026", lines[2]);
    }

    [Fact]
    public void RuleTable_FixedWidthUnderAMaximum_IsNotWidenedForItsHeader() {
        Table table = new Table { Border = TableBorder.Rule, RecordViewRows = 0, CardsBelow = 0 };
        table.Column(new TableColumn("Name") { IsKey = true });
        table.Column(new TableColumn("Pending") { Width = 5, MaxWidth = 3 });
        table.Column(new TableColumn("Zone"));
        table.Row("WEB-01", "2", "A");
        Assert.Equal("Name    Pe…  Zone", TestTerminal.RenderText(table, 80).Split('\n')[0].TrimEnd());
    }

    // Values that fit their three lines at the width they have must still show whole after a header borrows from them:
    // a value under a MaxWidth, explicit line breaks and words longer than the usual ones.
    [Theory]
    [InlineData("capped")]
    [InlineData("breaks")]
    [InlineData("words")]
    public void RuleTable_WrappedValuesThatJustFit_AreNotCutForAHeader(string shape) {
        int width = shape == "words" ? 200 : 120;
        string notes = shape == "capped" ? string.Join(" ", Enumerable.Repeat("restart", 38)) + " the end"
            : shape == "breaks" ? string.Join("\n", Enumerable.Repeat(string.Join(" ", Enumerable.Repeat("restart", 10)) + " the end", 3))
            : string.Join(" ", Enumerable.Repeat(new string('w', 50), 7)) + " the end";
        Table table = new Table { Border = TableBorder.Rule, RecordViewRows = 0, CardsBelow = 0 };
        table.Column(new TableColumn("ComputerName") { IsKey = true });
        table.Column(new TableColumn(new string('H', shape == "words" ? 45 : 35)) { Overflow = ColumnOverflow.Truncate });
        table.Column(new TableColumn("Notes") { Priority = 1, MaxWidth = shape == "capped" ? 110 : (int?)null });
        table.Row("WEB-01", shape == "breaks" ? new string('d', 200) : "2", notes);
        string text = TestTerminal.RenderText(table, width);
        Assert.Contains("the end", text.Split('\n').Last(line => line.Trim().Length > 0));
    }

    [Theory]
    [InlineData(200, true)]
    [InlineData(120, false)]
    public void RuleTable_LongWrappedText_GivesHeadersRoomOnlyWhileAllOfItStillShows(int width, bool whole) {
        Table table = new Table { Border = TableBorder.Rule, RecordViewRows = 0, CardsBelow = 0 };
        table.Column(new TableColumn("ComputerName") { IsKey = true });
        table.Column(new TableColumn("PendingRebootCount"));
        table.Column(new TableColumn("Notes"));
        table.Row("WEB-01", "2", string.Join(" ", Enumerable.Repeat("restart", 36)) + " end");
        string[] lines = TestTerminal.RenderText(table, width).Split('\n');
        Assert.Equal(whole, lines[0].StartsWith("ComputerName  PendingRebootCount  Notes", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.TrimEnd().EndsWith("restart end", StringComparison.Ordinal));
        Assert.All(lines, line => Assert.True(line.Length <= width, line));
    }

    [Fact]
    public void RuleTable_MarkerGapAndGroups_RuleMatchesBodyAndOneBlankSeparatesGroups() {
        Table table = new Table { Border = TableBorder.Rule, RecordViewRows = 0, CardsBelow = 0, GroupHeadersAsRows = true, ShowGroupCounts = false, GroupGap = 1 };
        table.Column(new TableColumn("") { Width = 1 });
        table.Column(new TableColumn("Name") { Gap = 1, IsKey = true });
        table.Column("State");
        table.Group("CORP-DC01"); table.Row("!", "W32Time", "stopped");
        table.Group("CORP-DC02"); table.Row("", "W32Time", "running");
        string text = TestTerminal.RenderText(table, 60);
        Assert.Contains("! W32Time  stopped", text);
        Assert.Contains("stopped\n\nCORP-DC02", text);
        Assert.StartsWith("  ", text.Split('\n')[1]);
        Assert.DoesNotContain("CORP-DC01 · 1", text);
    }

    [Theory]
    [InlineData(120, GlyphTier.Full)]
    [InlineData(60, GlyphTier.Full)]
    [InlineData(60, GlyphTier.Ascii)]
    public void InlineMatrix_DirectionalCells_PreserveMissingSelfAndQueryGapsWithinWidth(int width, GlyphTier tier) {
        MatrixLabel[] labels = Enumerable.Range(1, 6).Select(i => new MatrixLabel("CORP-DC0" + i + ".corp.contoso.com", i <= 2 ? "LON-HQ" : i <= 4 ? "AMS-DC" : "NYC-BR") { ShortText = "CORP-DC0" + i }).ToArray();
        Matrix matrix = new Matrix(labels, labels) { InlineAxes = true, MinCellWidth = 11, RowAxisCaption = "destination", ColumnAxisCaption = "source", ShortRowAxisCaption = "dest", ShortColumnAxisCaption = "src" };
        for (int i = 0; i < labels.Length; i++) matrix.Cell(i, i, null, diagonal: true);
        matrix.Cell(0, 1, StatusKind.Pass, "3m"); matrix.Cell(2, 4, StatusKind.Fail, "2d 4h");
        matrix.Cell(5, 2, StatusKind.Info, "query failed", marker: "?");
        matrix.GetCell(5, 2)!.Tone = ThemeToken.Gap.ToTone();
        matrix.LegendLabels[StatusKind.Info] = "query failed"; matrix.LegendMarkers[StatusKind.Info] = "?";
        string text = TestTerminal.RenderText(ConsoleViewStyle.Wrap(matrix), width, glyphs: tier);
        Assert.Contains("query failed", text);
        Assert.All(text.Split('\n'), line => Assert.True(line.Length <= width, line));
        Assert.Contains(tier == GlyphTier.Ascii ? "\\" : "—", text);
        Assert.Contains(tier == GlyphTier.Ascii ? "." : "·", text);
        string self = tier == GlyphTier.Ascii ? "\\" : "—";
        string destination = text.Split('\n').Single(line => line.Contains("CORP-DC03") && line.Contains(self) && (line.StartsWith("AMS-DC") || line.StartsWith("3 ")));
        Assert.Contains(tier == GlyphTier.Ascii ? "x" : "×", destination);
        Assert.DoesNotContain(tier == GlyphTier.Ascii ? "x" : "×", text.Split('\n').Single(line => line.Contains("CORP-DC05") && line.Contains(self) && (line.StartsWith("NYC-BR") || line.StartsWith("5 "))));
    }

    [Theory]
    [InlineData(GlyphTier.Full)]
    [InlineData(GlyphTier.Ascii)]
    public void CompactPaths_CommonOriginAppearsOnce_AndLongChainsHangUnderTheBranch(GlyphTier tier) {
        PathSet paths = new PathSet(new PathHop("u", "adm.mkowalski")) { CompactBranches = true };
        paths.Add(new PathHop("a", "T0-Admins-London"), new PathHop("b", "Tier 0 Operators"), new PathHop("c", "Domain Admins") { Role = ThemeToken.Fail, Bold = true });
        paths.Add(new PathHop("d", "Helpdesk-Escalation"), new PathHop("b", "Tier 0 Operators"), new PathHop("c", "Domain Admins"));
        string text = TestTerminal.RenderText(paths, 50, glyphs: tier);
        Assert.Equal(1, text.Split('\n').Count(line => line.Contains("adm.mkowalski")));
        Assert.Contains(tier == GlyphTier.Ascii ? "|-> " : "├─→ ", text);
        Assert.Contains(tier == GlyphTier.Ascii ? "`-> " : "└─→ ", text);
        Assert.Contains("\n    ", text);
        Assert.All(text.Split('\n'), line => Assert.True(line.Length <= 50));
    }
}
