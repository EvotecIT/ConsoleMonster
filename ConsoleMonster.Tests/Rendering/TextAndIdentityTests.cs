using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Interactive;
using ConsoleMonster.Live;
using ConsoleMonster.Live.Tails;
using ConsoleMonster.Logging;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.TestRuns;
using ConsoleMonster.Text;
using ConsoleMonster.Tests.Interactive;
using ConsoleMonster.Values;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Rendering {
    /// <summary>
    /// Three rules of the behaviour contract: only what ConsoleMonster writes itself follows the glyph tier, no plain path
    /// lets data control the terminal, and groups and order follow the value and never its text.
    /// </summary>
    public sealed class TextAndIdentityTests {
        private static string Ascii(Layout.IWidget widget, string culture = "en-US") =>
            Terminal.RenderText(widget, TerminalProfile.Fixed(100, 30, ColorDepth.None, GlyphTier.Ascii).WithCulture(CultureInfo.GetCultureInfo(culture)), Theme.Dark);

        private static string Tree(string marker) {
            Tree tree = new Tree("Root");
            tree.Add("Node").Marker = marker;
            return Ascii(tree);
        }

        private static string Roles(string marker) {
            RoleTable rows = new RoleTable(new[] { new TableColumn("Name") });
            rows.Row(new TableRowRole { Marker = marker }, "first");
            return Ascii(rows);
        }

        private static string Shortcode(string text) {
            Shortcodes.Register("text-and-identity", text);
            return Shortcodes.Replace(":text-and-identity:", GlyphTier.Ascii);
        }

        private static string Label(string text) =>
            new InteractiveOptions { Labels = new PromptLabels { NotANumber = text }, Profile = TerminalProfile.Fixed(80, 20, ColorDepth.None, GlyphTier.Ascii).WithLanguage(CultureInfo.GetCultureInfo("es")) }.ResolveLabels().NotANumber;

        [Fact]
        public void TextOfTheCaller_StaysAsWrittenOnTheAsciiTier() {
            Assert.Contains("東 Node", Tree("東"));
            Assert.Contains("é", Roles("é"));
            Assert.Equal("é→", Shortcode("é→"));
            // A built-in name registered again with its own text is the caller's from then on.
            Assert.True(Shortcodes.TryGet("sparkles", out string sparkles));
            Assert.NotEqual(sparkles, Shortcodes.Replace(":sparkles:", GlyphTier.Ascii));
            Shortcodes.Register("sparkles", sparkles);
            Assert.Equal(sparkles, Shortcodes.Replace(":sparkles:", GlyphTier.Ascii));
            // The same words as the Spanish translation, but given by the caller.
            string spanish = new string(PromptLabels.For(CultureInfo.GetCultureInfo("es")).NotANumber.ToCharArray());
            Assert.Contains(spanish, letter => letter > 127);
            Assert.Equal(spanish, Label(spanish));
        }

        [Fact]
        public void CalendarNames_OfTheCultureStayAndBuiltInOnesFollowTheTier() {
            string[] Days(string culture) => Ascii(new global::ConsoleMonster.Widgets.Calendar(2026, 11), culture).Split('\n').First(line => line.StartsWith("Week", StringComparison.Ordinal))
                .Split(new[] { ' ', '\r' }, StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();
            Assert.Equal(7, Days("ja-JP").Distinct().Count());
            Assert.Contains("Sr", Days("pl-PL"));
        }

        [Fact]
        public void MarksOfConsoleMonster_AreAsciiOnTheAsciiTier() {
            string[] shown = {
                Ascii(new Table().Column("Value").Values(BudgetExceeded.Instance)),
                Ascii(new Table().Column("Value").Values(ValueShaper.Cell(new object?[] { 1, null, 2 }))),
                Ascii(InspectorTree.Build(global::ConsoleMonster.Data.ObjectInspector.Inspect(null)))
            };
            Assert.All(shown, text => Assert.DoesNotContain(text, letter => letter > 126));
            Assert.Contains("...", shown[0]);
        }

        [Fact]
        public void ExplorerSummary_OfALongText_EndsWithAnEllipsisToReadAndToSearch() {
            ExplorerNode node = new ObjectExplorer(new { Text = new string('x', 300) }).Root;
            ExplorerNode text = Assert.Single(node.Children);
            Assert.EndsWith("x…", text.Summary);
            Assert.DoesNotContain(text.Summary, letter => char.GetUnicodeCategory(letter) == UnicodeCategory.OtherNotAssigned);
        }

        [Theory]
        [InlineData(null, "界界界")]
        [InlineData("界", "abc")]
        public void TextInput_WithHiddenText_ShowsAWideCharacterBesideTheMark(string? mask, string text) {
            TextInput input = new TextInput(new LineEditor(text), null) { Mask = mask };
            Assert.Equal("<界", Terminal.RenderText(input, TerminalProfile.Fixed(4, 1, ColorDepth.None, GlyphTier.Ascii), Theme.Dark).Trim());
        }

        private const string Hostile = "\u001b]52;c;ZXZpbA==\u0007Łódź\u001b[2J\t東京\u009b31m\b";

        [Fact]
        public void PlainOutput_KeepsTheCharactersButNoControlOfTheTerminal() {
            List<string> written = new List<string>();
            ConsoleLogTail.Run(() => new[] { new TailedLogEntry(Hostile) }, new LogTailOptions { Live = false, Count = 1, WriteLine = written.Add, HandleCancelKey = false });
            PromptModeTests.FakeLines lines = new PromptModeTests.FakeLines("1");
            new SelectPrompt<object?>(Hostile, new List<Choice> { new Choice("a", Hostile) { Group = Hostile } }) { Description = Hostile }
                .Show(new InteractiveOptions { Mode = InteractionMode.Accessible, LineConsole = lines, Labels = new PromptLabels() });
            written.AddRange(lines.Output);
            written.Add(TestRunText.FailureLine(new TestRecord("Group", Hostile, StatusKind.Fail) { Message = Hostile }, GlyphSet.Full));
            Assert.All(written, text => Assert.DoesNotContain(text, letter => char.IsControl(letter) && letter != '\t' && letter != '\n' && letter != '\r'));
            Assert.Equal("Łódź\t東京31m", written[0]);
            Assert.True(written.Count(text => text.Contains("Łódź\t東京")) >= 4);
            Assert.DoesNotContain(written, text => text.Contains("ZXZpbA"));
        }

        // Text that ends inside an escape sequence, so everything after it would belong to the sequence.
        private const string Open = "Łódź\u001b]0;ZXZpbA==";

        [Fact]
        public void PlainLines_KeepWhatFollowsTextWithAnUnfinishedEscapeSequence() {
            string failure = TestRunText.FailureLine(new TestRecord("Group", "test " + Open, StatusKind.Fail) { Blocks = new[] { Open }, ErrorType = Open, Message = "reason " + Open, File = "orders.ps1", Line = 12 }, GlyphSet.Full);
            Assert.All(new[] { "test Łódź", "reason Łódź", "orders.ps1:12" }, part => Assert.Contains(part, failure));

            List<string> run = new List<string>();
            using (ContinuousIntegration.UseProvider(ContinuousIntegrationProvider.None))
            using (RunMonitor view = new RunMonitor(1, new RunOptions { Live = false, RetryCount = 1, Print = run.Add })) {
                view.Retrying(0, Open, 2, "first reason");
                view.Finished(0, StatusKind.Fail, Open, TimeSpan.FromSeconds(1), "second reason");
            }
            Assert.EndsWith(": first reason", run[0]);
            Assert.EndsWith(": second reason", run[1]);

            PromptModeTests.FakeLines lines = new PromptModeTests.FakeLines("1", "y", "name", "3", "2026-10-19", Open);
            InteractiveOptions options = new InteractiveOptions { Mode = InteractionMode.Accessible, LineConsole = lines, Labels = new PromptLabels() };
            new SelectPrompt<object?>("Pick", new List<Choice> { new Choice("a", Open) { Badge = RichText.Plain("new") } }).Show(options);
            new ConfirmPrompt(Open).Show(options);
            new TextPrompt(Open) { Default = Open }.Show(options);
            new NumberPrompt(Open) { Minimum = 1, Maximum = 5 }.Show(options);
            new DatePrompt(Open).Show(options);
            Assert.All(new[] { "1) Łódź (new)", "Łódź (y/n): ", "Łódź): ", "Łódź [", "Łódź [yyyy-MM-dd]" }, part => Assert.Contains(part, lines.Text));
            Assert.DoesNotContain("ZXZpbA", failure + string.Concat(run) + lines.Text);
        }

        [Fact]
        public void Dates_AtTheLimits_SortWithoutAnError() {
            DateTime now = new DateTime(2026, 10, 19, 14, 5, 33);
            object[] dates = { DateTime.MaxValue, now, DateTime.MinValue.AddTicks(1), now.ToUniversalTime().AddTicks(1), DateTime.MinValue };
            LiveTable table = new LiveTable(new Table().Column("When").Column("Order")) { SortColumn = 0 };
            int[] order = { 5, 3, 2, 4, 1 };
            for (int i = 0; i < dates.Length; i++) { table.Set("row" + i, dates[i], "#" + order[i]); }
            Assert.Equal(new[] { "#1", "#2", "#3", "#4", "#5" }, System.Text.RegularExpressions.Regex.Matches(Ascii(table), "#[1-5]").Cast<System.Text.RegularExpressions.Match>().Select(match => match.Value));
            Assert.Equal(string.Empty, DatePresenter.Mark(DateTime.MinValue, "d"));
        }

        [Fact]
        public void GroupKey_IsTheValueAndNotItsText() {
            string Key(object value) => ValueShaper.KeyText(value, new ShapeOptions());
            DateTime local = new DateTime(2026, 10, 19, 14, 5, 33, DateTimeKind.Local);
            Assert.Equal(Key(local), Key(local.ToUniversalTime()));
            Assert.Equal(Key(local), Key(new DateTimeOffset(local).ToOffset(TimeSpan.FromHours(9))));
            Assert.NotEqual(Key(DateTime.MinValue), Key(DateTime.MaxValue));
            Assert.NotEqual(Key(local), Key(local.AddTicks(1)));
            Assert.NotEqual(Key(0.3), Key(0.1 + 0.2));
            Assert.NotEqual(Key(new object[] { 1, 2, 3, 4, 5, 6 }), Key(new object[] { 1, 2, 3, 4, 5, 7 }));
            Assert.NotEqual(Key(new object[] { local }), Key(new object[] { local.AddSeconds(1) }));
            Assert.NotEqual(Key(new byte[] { 1, 2 }), Key(new byte[] { 1, 3 }));
            Guid id = new Guid("6a1f0b7e-3c2d-4e5f-8a9b-0c1d2e3f4a5b");
            Assert.NotEqual(Key(new object[] { id }), Key(new object[] { id.ToString() }));
            Assert.NotEqual(Key(new object[] { 1 }), Key(new object[] { "1" }));
            Assert.NotEqual(Key(new object[] { "a", "b" }), Key(new object[] { "a, b" }));
            Assert.Equal(Key(new object[] { 1, 2L }), Key(new object[] { 1.0, 2m }));
        }

        [Fact]
        public void GroupHeading_OfItemsThatAreReadOnce_ShowsThoseOfTheKey() {
            Queue<int> source = new Queue<int>(new[] { 1, 2, 3 });
            IEnumerable<int> Once() { while (source.Count > 0) { yield return source.Dequeue(); } }
            (string key, string text) = ValueShaper.KeyAndText(Once(), new ShapeOptions());
            Assert.Equal(ValueShaper.KeyText(new[] { 1, 2, 3 }, new ShapeOptions()), key);
            Assert.Equal("1, 2, 3", text);
        }

        [Fact]
        public void GroupHeadings_ThatWouldLookTheSame_ShowTheWholeTimeInTheirOwnZone() {
            DateTime local = new DateTime(2026, 10, 19, 14, 5, 33);
            object[] dates = { local, local.AddTicks(10), local.AddSeconds(1), local.AddHours(1), new DateTimeOffset(2026, 10, 19, 14, 5, 0, TimeSpan.FromMinutes(345)), new DateTimeOffset(2026, 10, 19, 14, 5, 7, TimeSpan.FromMinutes(345)) };
            string[] keys = dates.Select(date => DatePresenter.KeyText(date)!).ToArray();
            string[] headings = GroupTitles.Headings(keys, dates.ToDictionary(date => DatePresenter.KeyText(date)!, date => DatePresenter.Text(date)!));
            Assert.Equal(new[] { "2026-10-19 14:05:33", "2026-10-19 14:05:33.000001", "2026-10-19 14:05:34", "2026-10-19 15:05", "2026-10-19 14:05:00 +05:45", "2026-10-19 14:05:07 +05:45" }, headings);
        }
    }
}
