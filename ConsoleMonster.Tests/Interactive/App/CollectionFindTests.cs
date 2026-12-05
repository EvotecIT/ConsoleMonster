using System;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Presenters;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;
using Xunit;
using Grid = ConsoleMonster.Interactive.Grid;

namespace ConsoleMonster.Tests.Interactive.App {
    public sealed class CollectionFindTests {
        private static readonly RenderContext Context = Terminal.CreateContext(TerminalProfile.Fixed(100, 20));

        [Fact]
        public void GridFindUsesPresentedTextAndSkipsHiddenColumns() {
            var model = new Grid("Files")
                .Column(new TableColumn("Size") { Presenter = new BytesPresenter() })
                .Column("Hidden")
                .Row("first", 16, "KB")
                .Row("second", 2048, "none")
                .Row("third", 4096, "none");
            using var grid = new DataGrid("files", model) { Find = true, QuickSearch = false };
            grid.SetHidden(1, true);
            int opened = 0, refreshed = 0;
            grid.Bindings.Add(new KeyBinding("Open row", () => opened++, new KeyChord(ConsoleKey.Enter)));
            grid.Bindings.Add(new KeyBinding("Archive row", () => opened++, new KeyChord(ConsoleKey.A)));
            var options = new ConsoleAppOptions();
            options.KeyBindings.Add(new KeyBinding("Refresh grid", () => refreshed++, new KeyChord(ConsoleKey.F5)));
            using var app = new AppController(grid, new AppState(), Context, 60, options);
            app.PrepareFrame(100, 20);
            Send(app, InputEvent.Press(ConsoleKey.F, KeyModifiers.Control));
            Assert.Contains("1 of 2", Send(app, InputEvent.Paste("KB")));
            Assert.Equal(1, grid.SelectedIndex);
            grid.Move(1);
            app.Refresh(null);
            Assert.Contains("2 of 2", app.PrepareFrame(100, 20).ToPlainText());
            grid.Move(-1);
            string find = Send(app, InputEvent.Press(ConsoleKey.F5));
            Assert.DoesNotContain("Open row", find, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Archive row", find, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Archive row", Send(app, InputEvent.Press(ConsoleKey.Escape)), StringComparison.OrdinalIgnoreCase);
            Send(app, InputEvent.Press(ConsoleKey.F, KeyModifiers.Control));
            Assert.Equal(1, refreshed);
            Send(app, InputEvent.Press(ConsoleKey.Enter));
            Assert.Equal(0, opened);
            Assert.Equal(2, grid.SelectedIndex);
            Send(app, InputEvent.Press(ConsoleKey.Escape));
            Send(app, InputEvent.Character('n'));
            Assert.Equal(1, grid.SelectedIndex);
            Send(app, InputEvent.Character('N'));
            Assert.Equal(2, grid.SelectedIndex);
            Send(app, InputEvent.Press(ConsoleKey.Enter));
            Assert.Equal(1, opened);
        }

        [Fact]
        public void GridFindUsesColumnPrecisionAndRefreshesTheCountWithoutMovingTheCursor() {
            var model = new Grid("Files").Column("Seconds").Row("first", 7).Row("second", 11.7);
            using var grid = new DataGrid("files", model) { Find = true, SelectedIndex = 1 };
            var context = Terminal.CreateContext(TerminalProfile.Fixed(100, 20)
                .WithCulture(System.Globalization.CultureInfo.GetCultureInfo("en-US")));
            using var app = new AppController(grid, new AppState(), context, 60);
            app.PrepareFrame(100, 20);
            Send(app, InputEvent.Character('/'));
            Assert.Contains("1 of 1", Send(app, InputEvent.Paste("7.0")));
            Assert.Equal(0, grid.SelectedIndex);

            grid.SetRows(new[] { new GridRow("first", new object?[] { 8 }), new GridRow("third", new object?[] { 9.01 }) });
            app.Refresh(null);
            Assert.DoesNotContain("1 of 1", app.PrepareFrame(100, 20).ToPlainText());
            Assert.Equal(0, grid.SelectedIndex);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void ChoiceFindMovesHighlightWithoutChangingCommittedValue(bool multiple, bool dropdown) {
            var items = new[] {
                new Choice(0, "Primary"),
                new Choice(1, "Backup") { Description = "Cold storage" },
                new Choice(2, "Unavailable storage") { DisabledReason = "Offline" }
            };
            SelectionInputBase select = multiple
                ? new MultiSelect("pick", items) { Value = new object?[] { 0 } }
                : new Select("pick", items) { Value = 0 };
            select.Find = true;
            select.Dropdown = dropdown;
            select.LinkKey = "cursor";
            var state = new AppState();
            using var app = new AppController(new Rows(select, TextBlock.Plain("Details")), state, Context, 60);
            app.PrepareFrame(100, 20);
            Send(app, InputEvent.Character('/'));
            Assert.Contains("1 of 1", Send(app, InputEvent.Paste("storage")));
            Assert.Equal(1, state["cursor"]);
            Send(app, InputEvent.Press(ConsoleKey.Escape));
            if (multiple) { Assert.Equal(new object?[] { 0 }, Assert.IsAssignableFrom<System.Collections.Generic.IReadOnlyList<object?>>(state["pick"])); }
            else { Assert.Equal(0, state["pick"]); }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ClosingADropdownForgetsItsFindQuery(bool multiple) {
            var items = new[] { new Choice(0, "Primary"), new Choice(1, "Backup storage"), new Choice(2, "Archive storage") };
            SelectionInputBase select = multiple ? new MultiSelect("pick", items) : new Select("pick", items);
            select.Find = true;
            select.Dropdown = true;
            using var app = new AppController(new Rows(select, TextBlock.Plain("Details")), new AppState(), Context, 60);
            app.PrepareFrame(100, 20);
            Send(app, InputEvent.Character('/'));
            Assert.Contains("1 of 2", Send(app, InputEvent.Paste("storage")));
            Send(app, InputEvent.Press(ConsoleKey.Escape));
            Send(app, InputEvent.Press(ConsoleKey.Enter));
            Assert.DoesNotContain("of 2", Send(app, InputEvent.Character('/')));

            // A click outside closes the dropdown the same way.
            Assert.Contains("1 of 2", Send(app, InputEvent.Paste("storage")));
            Send(app, InputEvent.Press(ConsoleKey.Escape));
            Send(app, InputEvent.Mouse(99, 19));
            Assert.True(select.Focused);
            Assert.DoesNotContain("of 2", Send(app, InputEvent.Character('/')));
        }

        [Fact]
        public void GridFindSearchesColumnsClippedByTheWindow() {
            var model = new Grid("Files")
                .Column(new TableColumn("File") { IsKey = true, Width = 12 })
                .Column(new TableColumn("Location") { Width = 24 })
                .Row("first", "one.txt", "local")
                .Row("second", "two.txt", "archive");
            using var grid = new DataGrid("files", model) { Find = true };
            using var app = new AppController(grid, new AppState(), Context, 60);
            string narrow = app.PrepareFrame(24, 20).ToPlainText();
            Assert.Contains("two.txt", narrow);
            Assert.Contains("+1 column", narrow);
            Assert.DoesNotContain("archive", narrow);
            Send(app, InputEvent.Character('/'), 24);
            Assert.Contains("1 of 1", Send(app, InputEvent.Paste("archive"), 24));
            Assert.Equal(1, grid.SelectedIndex);
        }

        [Theory]
        [InlineData('n')]
        [InlineData('N')]
        public void PreviouslySearchedGridAndTreeSendNToTypeAhead(char key) {
            var model = new Grid("Files").Column("File").Row("cache", "Cache").Row("cold", "Cold cache").Row("north", "North");
            using var grid = new DataGrid("files", model) { Find = true };
            var tree = new TreeSelect("tree", new ObjectExplorer(new { Cache = "cache", Cold = "cold cache", North = "north" })) { Find = true };
            using var app = new AppController(new Rows(grid, tree), new AppState(), Context, 60);
            app.PrepareFrame(100, 20);
            foreach (InputControl control in new InputControl[] { grid, tree }) {
                control.Focus();
                Send(app, InputEvent.Character('/'));
                Send(app, InputEvent.Paste("cache"));
                Send(app, InputEvent.Press(ConsoleKey.Escape));
                Send(app, InputEvent.Character(key));
                Assert.DoesNotContain("of 2", Send(app, InputEvent.Character('/')));
                Send(app, InputEvent.Press(ConsoleKey.Escape));
            }
            Assert.Equal(key.ToString(), grid.Search);
            Assert.Equal(2, grid.SelectedIndex);
            Assert.Equal(key.ToString(), tree.Filter);
            Assert.Equal("North", tree.Selected.Name);
        }

        [Theory]
        [InlineData('n')]
        [InlineData('N')]
        public void PreviouslySearchedChoicesSendNToFiltersAndHotkeys(char key) {
            var choices = new[] { new Choice(0, "Cache"), new Choice(1, "Cold cache"), new Choice(2, "North") };
            var multi = new MultiSelect("filter", choices) { Find = true, LinkKey = "cursor" };
            var select = new Select("hotkeys", new[] {
                new Choice(0, "Cache"), new Choice(1, "Cold cache"), new Choice(2, "North") { Hotkey = 'n' }
            }) { Find = true };
            var state = new AppState();
            using var app = new AppController(new Rows(multi, select), state, Context, 60);
            app.PrepareFrame(100, 20);
            Send(app, InputEvent.Character('/'));
            Send(app, InputEvent.Paste("cache"));
            Send(app, InputEvent.Press(ConsoleKey.Escape));
            Send(app, InputEvent.Character(key));
            Assert.Equal(2, state["cursor"]);
            Send(app, InputEvent.Press(ConsoleKey.Tab));
            Send(app, InputEvent.Character('/'));
            Send(app, InputEvent.Paste("cache"));
            Send(app, InputEvent.Press(ConsoleKey.Escape));
            Send(app, InputEvent.Character(key));
            Assert.Equal(2, select.Value);
        }

        [Fact]
        public void TreeFindFollowsChangesToTheExpandedSubtree() {
            var tree = new TreeSelect("tree", new ObjectExplorer(new { Services = new { Backend = "cache" } })) { Find = true };
            using var app = new AppController(tree, new AppState(), Context, 60);
            app.PrepareFrame(100, 20);
            Send(app, InputEvent.Character('/'));
            Assert.Contains("no matches", Send(app, InputEvent.Paste("cache")), StringComparison.OrdinalIgnoreCase);
            tree.Expand();
            app.Refresh(null);
            Assert.Contains("1 of 1", app.PrepareFrame(100, 20).ToPlainText());
            Send(app, InputEvent.Press(ConsoleKey.Enter));
            Assert.Equal("Backend", tree.Selected.Name);
            tree.Collapse();
            app.Refresh(null);
            Assert.Contains("no matches", app.PrepareFrame(100, 20).ToPlainText(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal("Services", tree.Selected.Name);
        }

        [Fact]
        public void TabClosesEachCollectionEditorBeforeReturningToThatControl() {
            using var grid = new DataGrid("grid", new Grid("Files").Column("Name").Row("north", "North")) { Find = true, Height = 6 };
            var select = new Select("choices", new[] { new Choice(0, "North") }) { Find = true };
            var tree = new TreeSelect("tree", new ObjectExplorer(new { North = "north" })) { Find = true, Height = 6 };
            using var app = new AppController(new Rows(grid, select, tree), new AppState(), Context, 60);
            app.PrepareFrame(100, 20);
            foreach (InputControl control in new InputControl[] { grid, select, tree }) {
                control.Focus();
                Send(app, InputEvent.Character('/'));
                Assert.Contains("1 of 1", Send(app, InputEvent.Paste("North")));
                Send(app, InputEvent.Press(ConsoleKey.Tab));
                Assert.NotSame(control, app.Focus.Current);
                string returned = Send(app, InputEvent.Press(ConsoleKey.Tab, KeyModifiers.Shift));
                Assert.Same(control, app.Focus.Current);
                Assert.DoesNotContain("1 of 1", returned);
            }
        }

        [Fact]
        public void TreeFindAndOutlineShareThePreFilterPositionWithoutOpeningTheOutline() {
            var tree = new TreeSelect("tree", new ObjectExplorer(new { First = "other", Backup = "warm cache", Last = "cold cache" })) {
                Find = true, LinkKey = "position", Filter = "cache", Height = 7
            };
            var target = new Collapsible("Ports", new TextInput("Name"));
            var outline = new Outline("sections") {
                LinkKey = "position",
                Items = { new OutlineItem("First"), new OutlineItem("Backup"), new OutlineItem("Last") { Target = target } },
                SelectedIndex = 0
            };
            var state = new AppState();
            using var app = new AppController(new Rows(tree, outline, target), state, Context, 60);
            app.PrepareFrame(100, 20);
            Send(app, InputEvent.Character('/'));
            Send(app, InputEvent.Paste("cold"));
            Assert.Equal("Last", tree.Selected.Name);
            Assert.Equal(2, state["position"]);
            Assert.Equal("First", state["sections"]);
            Assert.False(target.Expanded);
            state["position"] = 1;
            app.Refresh(null);
            Assert.Equal("Backup", tree.Selected.Name);
            state["position"] = 2;
            app.Refresh(null);
            Send(app, InputEvent.Press(ConsoleKey.Tab));
            Send(app, InputEvent.Press(ConsoleKey.Enter));
            Assert.Equal("Last", state["sections"]);
            Assert.True(target.Expanded);
            string marked = app.PrepareFrame(100, 20).ToPlainText();
            Assert.Contains("▌•Last", marked);
        }

        private static string Send(AppController app, InputEvent input, int width = 100) {
            app.Handle(input, true);
            app.Refresh(null);
            return app.PrepareFrame(width, 20).ToPlainText();
        }
    }
}
