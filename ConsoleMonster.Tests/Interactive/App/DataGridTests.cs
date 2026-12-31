using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Rendering;
using ConsoleMonster.Widgets;
using Xunit;
using Grid = ConsoleMonster.Interactive.Grid;

namespace ConsoleMonster.Tests.Interactive.App {
    public sealed class DataGridTests {
        private static readonly Canvas.RenderContext Context = Terminal.CreateContext(TerminalProfile.Fixed(100, 30));
        private static Grid Listing(params string[] names) {
            var grid = new Grid("Files"); grid.Column("Name");
            foreach (string name in names) { grid.Row(new GridRow(name, name) { Id = name }); }
            return grid;
        }

        [Fact]
        public void TwoGridsKeepIndependentCursorMarksAndOriginalObjectResults() {
            using var left = new DataGrid("Left", Listing("one", "two"));
            using var right = new DataGrid("Right", Listing("other", "last"));
            ConsoleAppOptions options = AppTestHarness.Options("Down Space Tab Space Escape", out _);
            AppState result = ConsoleApp.Run(new Columns(left, right), options: options);
            Assert.Equal("two", left.CurrentRow!.Item);
            Assert.Equal("other", right.CurrentRow!.Item);
            Assert.Equal(new object?[] { "two" }, result.Get<object?[]>("Left"));
            Assert.Equal(new object?[] { "other" }, result.Get<object?[]>("Right"));
            Assert.False(left.Focused); Assert.True(right.Focused);
        }

        [Fact]
        public void StableIdentitiesRetainMarksAndFocusAcrossReplacementAndSorting() {
            using var grid = new DataGrid("Rows", Listing("a", "b", "c"));
            grid.Move(1); grid.ToggleMark();
            object replacement = new object();
            grid.SetRows(new[] { new GridRow("C", "c") { Id = "c" }, new GridRow(replacement, "b") { Id = "b" } });
            Assert.Same(replacement, grid.CurrentRow!.Item);
            Assert.Same(replacement, Assert.Single(grid.Selection));
            grid.Sort(0); Assert.Same(replacement, grid.CurrentRow.Item);
            grid.SetRows(new[] { new GridRow("C", "c") { Id = "c" } });
            Assert.Empty(grid.Marks); Assert.Equal("C", Assert.Single(grid.Selection));
        }

        [Fact]
        public void NumericSortOrdersIntegersBeyondDoublePrecision() {
            long[] ids = { 9007199254740993L, 9007199254740992L, 9007199254740991L };
            Grid listing = new Grid("Ids"); listing.Column("Id");
            foreach (long id in ids) { listing.Row(new GridRow(id, id)); }
            using var grid = new DataGrid("Rows", listing);
            grid.Sort(0); grid.Move(-10);
            Assert.Equal(ids[2], grid.CurrentRow!.Item);
            grid.Move(1);
            Assert.Equal(ids[1], grid.CurrentRow!.Item);
        }

        [Theory]
        [InlineData("100000000000000000001", 1e20, "99999999999999999999")]
        [InlineData("100000000000000016385", 100000000000000020000d, "100000000000000010000")]
        [InlineData("0.30000000000000005", 0.30000000000000004, "0.3000000000000000399")]
        public void NumericSortOrdersMixedTypesThatShareADouble(string largest, double middle, string smallest) {
            object[] values = { decimal.Parse(largest, CultureInfo.InvariantCulture), middle, decimal.Parse(smallest, CultureInfo.InvariantCulture) };
            Grid listing = new Grid("Ids"); listing.Column("Id");
            foreach (object value in values) { listing.Row(new GridRow(value, value)); }
            using var grid = new DataGrid("Rows", listing);
            grid.Sort(0); grid.Move(10);
            Assert.Equal(values[0], grid.CurrentRow!.Item);
            grid.Move(-1);
            Assert.Equal(values[1], grid.CurrentRow!.Item);
        }

        [Fact]
        public void PrefixSearchPatternMarksAndHiddenMarksUseDisplayOrder() {
            using var grid = new DataGrid("Rows", Listing("beta.txt", "alpha.log", "alpine.txt"));
            Assert.True(grid.SearchPrefix("alp")); Assert.Equal("alpha.log", grid.CurrentRow!.Item);
            grid.MarkPattern("*.txt"); grid.UnmarkPattern("b?ta.*");
            Assert.Equal("alpine.txt", Assert.Single(grid.Marks));
            grid.InvertMarks(); grid.Sort(0); grid.Filter = "beta";
            Assert.Equal(new object?[] { "alpha.log", "beta.txt" }, grid.Selection);
            grid.ClearSearch(); Assert.Empty(grid.Search);
        }

        [Fact]
        public void AnEmptyFilterKeepsTheFocusedKeyAcrossRefresh() {
            using var grid = new DataGrid("Rows", Listing("a", "b", "c"));
            grid.Move(1);
            grid.Filter = "missing";
            Assert.Null(grid.CurrentRow);
            grid.SetRows(new[] { new GridRow("new c", "c") { Id = "c" }, new GridRow("new b", "b") { Id = "b" } });
            FrameComposer.RenderBlock(grid, 30, Context);
            grid.Filter = "";
            Assert.Equal("new b", grid.CurrentRow!.Item);
        }

        [Theory]
        [InlineData(3)]
        [InlineData(40)]
        public void TheHiddenColumnsNoteCoversNoRow(int rows) {
            var model = new Grid("Files").Column(new TableColumn("File") { IsKey = true, Width = 12 }).Column(new TableColumn("Location") { Width = 24 });
            for (int i = 0; i < rows; i++) { model.Row(i, "file" + i.ToString("D2") + ".txt", "archive"); }
            using var grid = new DataGrid("files", model) { Focused = true };
            grid.Move(rows - 1);

            // Three rows fill the height without a note, and forty need the position as well.
            string[] lines = FrameComposer.Compose(grid, 24, 7, Context).ToPlainText().Split('\n');

            string note = Assert.Single(lines, line => line.Contains("+1 column") || line.Contains(" of 40"));
            Assert.DoesNotContain(".txt", note);
            Assert.Contains(lines, line => line.Contains("file" + (rows - 1).ToString("D2") + ".txt"));
        }

        [Fact]
        public void AWidenedGridShowsEveryRowAgain() {
            var model = new Grid("Files").Column(new TableColumn("File") { IsKey = true, Width = 12 }).Column(new TableColumn("Location") { Width = 24 });
            for (int i = 0; i < 5; i++) { model.Row(i, "file" + i + ".txt", "archive"); }
            using var grid = new DataGrid("files", model) { Focused = true, ShowPosition = true };
            grid.Move(4);
            Assert.DoesNotContain("file0.txt", FrameComposer.Compose(grid, 24, 9, Context).ToPlainText());

            string wide = FrameComposer.Compose(grid, 60, 9, Context).ToPlainText();

            Assert.Contains("file0.txt", wide);
            Assert.DoesNotContain(" of 5", wide);
        }

        [Fact]
        public void RowsThatDecideAboutTheHiddenColumnsDontMakeTheGridFlicker() {
            var model = new Grid("Files").Column(new TableColumn("A") { IsKey = true, Width = 3 }).Column("B");
            for (int i = 0; i < 200; i++) { model.Row(i, i, i == 132 ? "twelve chars" : "x"); }
            using var grid = new DataGrid("files", model) { Focused = true, ShowPosition = false };
            grid.Move(135);
            FrameComposer.Compose(grid, 20, 9, Context);
            grid.Move(-7);

            string first = FrameComposer.Compose(grid, 20, 9, Context).ToPlainText();

            Assert.Equal(first, FrameComposer.Compose(grid, 20, 9, Context).ToPlainText());
        }

        [Fact]
        public async Task LargeListingOnlyStartsVisibleCellsAndRepaintsCompletedValues() {
            int started = 0;
            var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var listing = new Grid("Large"); listing.Column("Name"); listing.Column("Size");
            for (int i = 0; i < 10000; i++) {
                listing.Row(new GridRow(i, "row" + i.ToString("D5"), new DataGridCell(_ => { Interlocked.Increment(ref started); firstStarted.TrySetResult(true); return completion.Task; }, "pending")) { Id = i });
            }
            using var grid = new DataGrid("Rows", listing) { Focused = true };
            var repainted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            grid.Invalidated += () => repainted.TrySetResult(true);
            string loading = FrameComposer.Compose(grid, 80, 12, Context).ToPlainText();
            Assert.Contains("pending", loading);
            Assert.Same(firstStarted.Task, await Task.WhenAny(firstStarted.Task, Task.Delay(TimeSpan.FromSeconds(5))));
            Assert.InRange(started, 1, 12);
            completion.SetResult("ready");
            Assert.Same(repainted.Task, await Task.WhenAny(repainted.Task, Task.Delay(TimeSpan.FromSeconds(5))));
            Assert.Contains("ready", FrameComposer.Compose(grid, 80, 12, Context).ToPlainText());
            grid.Move(9999);
            Assert.Contains("row09999", FrameComposer.Compose(grid, 80, 12, Context).ToPlainText());
            Assert.InRange(started, 1, 24);
        }

        [Fact]
        public void PointerHitTestingKeepsTwoGridSelectionsSeparate() {
            using var left = new DataGrid("Left", Listing("one", "two"));
            using var right = new DataGrid("Right", Listing("other", "last"));
            var layout = new Columns(left, right);
            using var focus = new FocusManager(layout);
            var frame = FrameComposer.Compose(layout, 100, 15, Context);
            int row = Enumerable.Range(0, frame.Height).First(y => frame.GetRowText(y).Contains("last"));
            Assert.True(focus.FocusAt(65, row));
            Assert.True(right.HandleInput(InputEvent.Mouse(65, row), Context));
            Assert.Equal("last", right.CurrentRow!.Item); Assert.Equal("one", left.CurrentRow!.Item);
        }

        [Fact]
        public void RegistryCanClaimTabF6AndF8WithoutLosingControlCCancellation() {
            using var grid = new DataGrid("Rows", Listing("one", "two"));
            ConsoleAppOptions options = AppTestHarness.Options("Tab F6 F8 Ctrl+C", out _);
            options.Keys.NextFocus = null; options.Keys.CancelAction = null; options.Keys.Actions = null;
            int calls = 0;
            options.HandleInput = (_, input) => { if (input.Is(ConsoleKey.Tab) || input.Is(ConsoleKey.F6) || input.Is(ConsoleKey.F8)) { calls++; return true; } return false; };
            ConsoleApp.Run(grid, options: options);
            Assert.Equal(3, calls);
        }

        [Fact]
        public async Task ValuesThatArriveLaterTakeTheirPlaceInTheSortOrder() {
            var listing = new Grid("Sizes"); listing.Column("Name"); listing.Column("Size");
            var small = new DataGridCell(() => 1); var large = new DataGridCell(() => 20);
            listing.Row(new GridRow("large", "large", large) { Id = 1 });
            listing.Row(new GridRow("small", "small", small) { Id = 2 });
            using var grid = new DataGrid("Rows", listing);
            grid.Sort(1);
            FrameComposer.Compose(grid, 40, 8, Context);
            await Task.WhenAll(small.Start(CancellationToken.None), large.Start(CancellationToken.None));
            string text = string.Empty;
            Assert.True(SpinWait.SpinUntil(() => {
                text = FrameComposer.Compose(grid, 40, 8, Context).ToPlainText();
                return text.IndexOf("small", StringComparison.Ordinal) < text.IndexOf("large", StringComparison.Ordinal);
            }, TimeSpan.FromSeconds(5)), text);
        }

        [Fact]
        public async Task ALateValueThatRemovesTheHighlightedRowPublishesTheNewSelection() {
            var listing = new Grid("Files"); listing.Column("Name"); listing.Column("State");
            var late = new DataGridCell(() => "gone", "keep");
            listing.Row(new GridRow("a", "a", late) { Id = 1 });
            listing.Row(new GridRow("b", "b", "keep") { Id = 2 });
            using var grid = new DataGrid("Rows", listing) { Filter = "keep" };
            var state = new AppState();
            using var app = new AppController(grid, state, Context, 60);
            Assert.Equal(new object?[] { "a" }, state.Get<object?[]>("Rows"));
            app.PrepareFrame(60, 12);
            await late.Start(CancellationToken.None);
            Assert.True(SpinWait.SpinUntil(() => {
                app.PrepareFrame(60, 12);
                return Equals(grid.CurrentRow!.Item, "b");
            }, TimeSpan.FromSeconds(5)));
            app.Refresh(null);
            Assert.Equal(new object?[] { "b" }, state.Get<object?[]>("Rows"));
        }

        [Theory]
        [InlineData(false, 1)]
        [InlineData(true, 7)]
        public async Task ALateValueThatMovesTheHighlightMovesLinkedControlsUnlessACallbackWroteTheKey(bool callback, int expected) {
            // Both rows hold the same item, so only the source row tells them apart.
            var listing = new Grid("Files"); listing.Column("Name"); listing.Column("State");
            var late = new DataGridCell(() => "gone", "keep");
            listing.Row(new GridRow("same", "a", late) { Id = 1 });
            listing.Row(new GridRow("same", "b", "keep") { Id = 2 });
            using var grid = new DataGrid("Rows", listing) { Filter = "keep", LinkKey = "row" };
            var state = new AppState();
            using var app = new AppController(grid, state, Context, 60);
            Assert.Equal(0, state["row"]);
            app.PrepareFrame(60, 12);
            await late.Start(CancellationToken.None);
            Assert.True(SpinWait.SpinUntil(() => {
                app.PrepareFrame(60, 12);
                return Equals(grid.CurrentRow!.Id, 2);
            }, TimeSpan.FromSeconds(5)));
            if (callback) { state["row"] = 7; }
            app.Refresh(null);
            Assert.Equal(expected, state["row"]);
        }

        [Fact]
        public async Task ADialogPublishesASelectionLateValuesMovedBeforeAKeyMovesItAgain() {
            var listing = new Grid("Files"); listing.Column("Name"); listing.Column("State");
            var late = new DataGridCell(() => "gone", "keep");
            listing.Row(new GridRow("a", "a", late) { Id = 1 });
            listing.Row(new GridRow("b", "b", "keep") { Id = 2 });
            listing.Row(new GridRow("c", "c", "keep") { Id = 3 });
            using var grid = new DataGrid("Rows", listing) { Filter = "keep" };
            var published = new List<object?>();
            grid.ValueCommitted += _ => published.Add(grid.CurrentRow!.Item);
            var dialogs = new AppDialogs();
            var options = new ConsoleAppOptions { Dialogs = dialogs };
            options.KeyBindings.Add(new KeyBinding("Pick", () => dialogs.Show(new FormDialog<bool>("Pick", grid, _ => true) { InitialFocus = "Rows" }, _ => { }), new KeyChord(ConsoleKey.F2)));
            using var app = new AppController(new TextInput("Name"), new AppState(), Context, 60, options);
            app.PrepareFrame(60, 16);
            app.Handle(InputEvent.Press(ConsoleKey.F2), true);
            app.PrepareFrame(60, 16);
            await late.Start(CancellationToken.None);
            Assert.True(SpinWait.SpinUntil(() => {
                app.PrepareFrame(60, 16);
                return Equals(grid.CurrentRow!.Item, "b");
            }, TimeSpan.FromSeconds(5)));
            app.Handle(InputEvent.Press(ConsoleKey.DownArrow), true);
            Assert.Equal(new object?[] { "b", "c" }, published);
        }
    }
}
