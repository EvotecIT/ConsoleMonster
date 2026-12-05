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
            using var grid = new DataGrid("files", model) { Find = true };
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
            var items = new[] { new Choice(0, "Primary"), new Choice(1, "Backup") { Description = "Cold storage" } };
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
        }

        private static string Send(AppController app, InputEvent input) {
            app.Handle(input, true);
            app.Refresh(null);
            return app.PrepareFrame(100, 20).ToPlainText();
        }
    }
}
