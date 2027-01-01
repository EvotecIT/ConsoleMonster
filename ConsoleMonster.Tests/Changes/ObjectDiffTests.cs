using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Changes;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Styling;
using ConsoleMonster.Testing;
using ConsoleMonster.Tests.Rendering;
using Xunit;

namespace ConsoleMonster.Tests.Changes {
    public sealed class ObjectDiffTests {
        [Fact]
        public void CompareObjects_PreservesNumericPrecision() {
            Assert.Single(ObjectDiff.CompareObjects(9007199254740992L, 9007199254740993L));
            Assert.Single(ObjectDiff.CompareObjects(1.0000000000000000000000000000m, 1.0000000000000000000000000001m));
            Assert.Empty(ObjectDiff.CompareObjects(42, 42L));
            Assert.Empty(ObjectDiff.CompareObjects(42m, 42UL));
            Assert.Single(ObjectDiff.CompareObjects(9007199254740993L, 9007199254740992d));
        }

        [Fact]
        public void CompareObjects_CollectionIdentityIncludesBoundariesAndObjectValues() {
            Assert.Single(ObjectDiff.CompareObjects(new { Values = new[] { "a, b" } }, new { Values = new[] { "a", "b" } }));
            Assert.Single(ObjectDiff.CompareObjects(new { Values = new[] { new Address { City = "Warsaw" } } }, new { Values = new[] { new Address { City = "Berlin" } } }));
            Assert.Empty(ObjectDiff.CompareObjects(new { Values = new[] { new Address { City = "Warsaw" } } }, new { Values = new[] { new Address { City = "Warsaw" } } }, new DiffOptions { Depth = 4 }));
            Assert.Single(ObjectDiff.CompareObjects(new[] { "a, b" }, new[] { "a", "b" }, new DiffOptions { Depth = 0 }));
        }

        private sealed class Address {
            public string City { get; set; } = string.Empty;
            public string Street { get; set; } = string.Empty;
        }

        private sealed class User {
            public string SamAccountName { get; set; } = string.Empty;
            public string Title { get; set; } = string.Empty;
            public bool Enabled { get; set; }
            public Address Address { get; set; } = new Address();
            public string LastLogon { get; set; } = string.Empty;
        }

        private static List<object?> Before() => new List<object?> {
            new User { SamAccountName = "anna", Title = "Engineer", Enabled = true, Address = new Address { City = "Warsaw", Street = "Main 1" }, LastLogon = "mon" },
            new User { SamAccountName = "bob", Title = "Admin", Enabled = true, Address = new Address { City = "Berlin" }, LastLogon = "mon" },
            new User { SamAccountName = "carl", Title = "Intern", Enabled = false, LastLogon = "mon" }
        };

        private static List<object?> After() => new List<object?> {
            new User { SamAccountName = "anna", Title = "Lead engineer", Enabled = true, Address = new Address { City = "Krakow", Street = "Main 1" }, LastLogon = "tue" },
            new User { SamAccountName = "carl", Title = "Intern", Enabled = false, LastLogon = "tue" },
            new User { SamAccountName = "dora", Title = "Analyst", Enabled = true, LastLogon = "tue" }
        };

        private static ChangeSet Diff() {
            DiffOptions options = new DiffOptions();
            options.Key.Add("SamAccountName");
            options.Ignore.Add("Last*");
            return ObjectDiff.Compare(Before(), After(), options);
        }

        [Fact]
        public void Compare_MatchesByKey_AndFindsPropertyChangesIncludingNested() {
            ChangeSet changes = Diff();
            Assert.Equal(1, changes.Added);
            Assert.Equal(1, changes.Removed);
            Assert.Equal(1, changes.Changed);
            Assert.True(changes.IsDestructive);
            ObjectChange anna = changes.Changes.Single(c => c.Kind == ChangeKind.Changed);
            Assert.Equal("anna", anna.Key);
            Assert.Equal(new[] { "Address.City", "Title" }, anna.Properties.Select(p => p.Path).OrderBy(p => p).ToArray());
            Assert.Equal("bob", changes.Changes.Single(c => c.Kind == ChangeKind.Removed).Key);
            Assert.Equal("dora", changes.Changes.Single(c => c.Kind == ChangeKind.Added).Key);
        }

        [Theory]
        [InlineData("*Id", true)]
        [InlineData("P*d*r?d", true)]
        [InlineData("*Name", false)]
        public void Compare_IgnorePatternMatchesTheWholeName(string pattern, bool ignored) {
            DiffOptions options = new DiffOptions();
            options.Key.Add("Name");
            options.Ignore.Add(pattern);
            ChangeSet changes = ObjectDiff.Compare(
                new object[] { new Dictionary<string, object?> { ["Name"] = "a", ["ProviderId"] = 1 } },
                new object[] { new Dictionary<string, object?> { ["Name"] = "a", ["ProviderId"] = 2 } }, options);
            Assert.Equal(ignored ? 0 : 1, changes.Changed);
        }

        [Fact]
        public void Compare_DefaultKeysAndIgnoredProperties_LeaveUnchangedObjectsOut() {
            DiffOptions options = new DiffOptions { IncludeUnchanged = true };
            options.Ignore.Add("LastLogon");
            options.Key.Add("SamAccountName");
            ChangeSet changes = ObjectDiff.Compare(Before(), After(), options);
            Assert.Equal(1, changes.Unchanged);
            Assert.Contains(changes.Changes, c => c.Kind == ChangeKind.Unchanged && c.Key == "carl");
        }

        [Fact]
        public void Compare_Scalars_AreMatchedByValue() {
            ChangeSet changes = ObjectDiff.Compare(new object?[] { "a", "b" }, new object?[] { "b", "c" });
            Assert.Equal(1, changes.Added);
            Assert.Equal(1, changes.Removed);
            Assert.False(Diff().HasChanges == false);
        }

        [Fact]
        public void TextDiff_ShowsLineLevelChanges() {
            IReadOnlyList<DiffLine> lines = ChangeView.TextDiff("one\ntwo\nthree", "one\n2\nthree\nfour");
            Assert.Equal(new[] { ChangeKind.Unchanged, ChangeKind.Removed, ChangeKind.Added, ChangeKind.Unchanged, ChangeKind.Added }, lines.Select(l => l.Kind).ToArray());
        }

        [Theory]
        [InlineData(ChangeViewMode.Full, GlyphTier.Full)]
        [InlineData(ChangeViewMode.Full, GlyphTier.Ascii)]
        [InlineData(ChangeViewMode.Summary, GlyphTier.Full)]
        [InlineData(ChangeViewMode.SideBySide, GlyphTier.Full)]
        [InlineData(ChangeViewMode.Unified, GlyphTier.Ascii)]
        public void ChangeView_MatchesGolden(ChangeViewMode mode, GlyphTier glyphs) {
            string text = TestTerminal.RenderText(new ChangeView(Diff(), mode) { Title = "Domain users" }, 90, 0, glyphs);
            Golden.Match("changes/view." + mode.ToString().ToLowerInvariant() + "." + glyphs.ToString().ToLowerInvariant() + ".txt", text);
        }

        private static ChangeSet WideDiff() {
            Dictionary<string, object?> Person(string name, string title) => new Dictionary<string, object?> {
                ["SamAccountName"] = name, ["DisplayName"] = name + " Miller", ["Title"] = title, ["Office"] = "Berlin", ["Enabled"] = true,
                ["Department"] = "IT", ["Manager"] = "anna", ["Phone"] = "555-0100", ["Mail"] = name + "@contoso.com"
            };
            DiffOptions options = new DiffOptions();
            options.Key.Add("SamAccountName");
            return ObjectDiff.Compare(new object?[] { Person("bob", "Admin") }, new object?[] { Person("dora", "Analyst") }, options);
        }

        [Fact]
        public void Compare_AddedAndRemovedObjects_CarryTheirComparedValues() {
            ChangeSet changes = WideDiff();
            ObjectChange bob = changes.Changes.Single(c => c.Kind == ChangeKind.Removed);
            Assert.Equal(8, bob.Values.Count);
            Assert.Equal("DisplayName", bob.Values[0].Path);
            Assert.Equal("bob Miller", bob.Values[0].Before);
            Assert.Null(bob.Values[0].After);
            ObjectChange dora = changes.Changes.Single(c => c.Kind == ChangeKind.Added);
            Assert.Equal("Analyst", dora.Values.Single(v => v.Path == "Title").After);
            Assert.DoesNotContain(dora.Values, v => v.Path == "SamAccountName");
        }

        [Fact]
        public void ChangeView_AddedAndRemovedRows_ListPropertiesOnTheirOwnLinesWithMore() {
            string text = TestTerminal.RenderText(new ChangeView(WideDiff(), ChangeViewMode.Table) { MoreHint = "-PassThru or -View SideBySide" }, 100, 0, GlyphTier.Ascii);
            string[] lines = text.Split('\n');
            Assert.DoesNotContain(";", text);
            Assert.Contains(lines, l => l.Contains("bob") && l.Contains("DisplayName") && l.Contains("bob Miller"));
            Assert.Contains(lines, l => l.Contains("Office") && l.Contains("Berlin"));
            // Six lines per object at most: five properties, then "+3 more" with the hint.
            Assert.Equal(2, lines.Count(l => l.Contains("+3 more") && l.Contains("-PassThru or -View SideBySide")));
            Assert.DoesNotContain(lines, l => l.Contains("Mail"));
            Golden.Match("changes/view.table.wide.ascii.txt", text);
        }

        [Fact]
        public void ChangeView_MaxPropertiesOne_KeepsEachObjectToOneLine() {
            string text = TestTerminal.RenderText(new ChangeView(WideDiff(), ChangeViewMode.Table) { MaxProperties = 1 }, 100, 0, GlyphTier.Ascii);
            string[] lines = text.Split('\n');
            Assert.Contains(lines, l => l.Contains("bob") && l.Contains("+8 more"));
            Assert.Contains(lines, l => l.Contains("dora") && l.Contains("+8 more"));
            Assert.DoesNotContain("DisplayName", text);
        }

        [Fact]
        public void ChangeView_SideBySide_ListsEveryValueOfAddedAndRemovedObjects() {
            string text = TestTerminal.RenderText(new ChangeView(WideDiff(), ChangeViewMode.SideBySide), 100, 0, GlyphTier.Ascii);
            Assert.Contains("dora@contoso.com", text);
            Assert.Contains("bob@contoso.com", text);
            Assert.DoesNotContain("more", text);
        }

        [Fact]
        public void Ask_NoChanges_ReturnsFalseWithoutAsking() {
            ChangeSet none = ObjectDiff.Compare(new object?[] { "a" }, new object?[] { "a" });
            Assert.False(none.HasChanges);
            Assert.False(ChangePreview.Ask(none, new ChangePreviewOptions { Interactive = new InteractiveOptions { Mode = InteractionMode.Rich, Input = new ScriptedInput(string.Empty) } }));
        }

        [Fact]
        public void Ask_Destructive_NeedsTheRemovalCountTyped() {
            ScreenCapture capture = new ScreenCapture(70, 12, inline: true);
            bool approved = ChangePreview.Ask(Diff(), new ChangePreviewOptions { Interactive = TestTerminal.Interactive("\"1\" Enter", capture) });
            Assert.True(approved);
            Assert.NotNull(capture.FindFrame("Type 1 to confirm"));
            ScreenCapture wrong = new ScreenCapture(70, 12, inline: true);
            Assert.False(ChangePreview.Ask(Diff(), new ChangePreviewOptions { Interactive = TestTerminal.Interactive("\"3\" Enter Escape", wrong) }));
        }

        [Fact]
        public void Ask_NonDestructive_IsAYesNoQuestion() {
            DiffOptions options = new DiffOptions();
            options.Key.Add("SamAccountName");
            ChangeSet onlyAdded = ObjectDiff.Compare(Before(), Before().Concat(new object?[] { new User { SamAccountName = "eve" } }), options);
            Assert.False(onlyAdded.IsDestructive);
            ScreenCapture capture = new ScreenCapture(70, 12, inline: true);
            Assert.True(ChangePreview.Ask(onlyAdded, new ChangePreviewOptions { Interactive = TestTerminal.Interactive("y", capture) }));
            Assert.NotNull(capture.FindFrame("Apply these changes?"));
        }

        private sealed class Node {
            public string Name { get; set; } = string.Empty;
            public Node? Next { get; set; }
        }

        private static Node Chain(int length, string last) => length == 1 ? new Node { Name = last } : new Node { Name = "same", Next = Chain(length - 1, last) };

        [Fact]
        public void ObjectsNestedBelowTheDepthAreAChangeOnlyWhenTheirValuesDiffer() {
            Assert.Empty(ObjectDiff.CompareObjects(Chain(8, "a"), Chain(8, "a")));

            PropertyChange change = Assert.Single(ObjectDiff.CompareObjects(Chain(8, "a"), Chain(8, "b")));
            Assert.Equal("Next.Next.Next", change.Path);

            Node before = Chain(4, "a"), after = Chain(4, "a");
            before.Next!.Next!.Next!.Next = before;
            after.Next!.Next!.Next!.Next = after;
            ChangeSet cycle = ObjectDiff.Compare(before, after);
            Assert.Equal(0, cycle.Changed);
            Assert.Equal(new[] { "Next.Next.Next" }, cycle.NotCompared);
        }

        private sealed class Opaque { }

        [Fact]
        public void ValuesWithoutMembersAreComparedByTheirOwnEquality() {
            Assert.Single(ObjectDiff.CompareObjects(new { Value = (1, "a") }, new { Value = (1, "b") }));
            Assert.Empty(ObjectDiff.CompareObjects(new { Value = (1, "a") }, new { Value = (1, "a") }));
            Assert.Single(ObjectDiff.CompareObjects(new { Value = new System.Text.RegularExpressions.Regex("a") }, new { Value = new System.Text.RegularExpressions.Regex("b") }));
            Assert.Empty(ObjectDiff.CompareObjects(new { Value = new System.Text.RegularExpressions.Regex("a") }, new { Value = new System.Text.RegularExpressions.Regex("a") }));

            ChangeSet opaque = ObjectDiff.Compare(new { Value = new Opaque() }, new { Value = new Opaque() });
            Assert.Equal(new[] { "Value" }, opaque.NotCompared);
        }

        [Fact]
        public void ValuesLeftOutStayListedBesideACaseOnlyDifference() {
            ChangeSet items = ObjectDiff.Compare(new { Values = new object[] { "a", new Opaque() } }, new { Values = new object[] { "A", new Opaque() } });
            Assert.Equal(new[] { "Values" }, items.NotCompared);

            Node before = Chain(4, "a"), after = Chain(4, "A");
            before.Next!.Next!.Next!.Next = before;
            after.Next!.Next!.Next!.Next = after;
            Assert.Equal(new[] { "Next.Next.Next" }, ObjectDiff.Compare(before, after).NotCompared);
        }

        [Fact]
        public void Compare_KeyPartsWithTheSeparator_StayDifferentItems() {
            DiffOptions options = new DiffOptions();
            options.Key.Add("A");
            options.Key.Add("B");
            ChangeSet changes = ObjectDiff.Compare(new object[] { new { A = "a|b", B = "c", Value = 42 } }, new object[] { new { A = "a", B = "b|c", Value = 42 } }, options);
            Assert.Equal(new[] { ChangeKind.Removed, ChangeKind.Added }, changes.Changes.Select(change => change.Kind).ToArray());
            Assert.Equal("\"a|b\"|c", changes.Changes[0].Key);
        }
    }
}
