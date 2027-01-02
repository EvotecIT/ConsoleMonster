using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Data;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using Xunit;
using Stack = ConsoleMonster.Layout.Rows;

namespace ConsoleMonster.Tests.Interactive.App {
    /// <summary>The source pane, variable tree and question dialog the PowerShell debugger is built from.</summary>
    public sealed class SourceViewTests {
        private static readonly RenderContext Context = Terminal.CreateContext(TerminalProfile.Fixed(40, 8));

        [Fact]
        public void TheCurrentLineAndItsMarksComeIntoViewWithTheirNumbers() {
            var source = new SourceView("Source");
            using var app = new AppController(source, new AppState(), Context, 60, new ConsoleAppOptions());
            source.SetSource(string.Join("\r\n", Enumerable.Range(1, 200).Select(line => "step " + line)), null);
            source.SetMarks(new[] { new KeyValuePair<int, SourceMark>(119, SourceMark.Breakpoint), new KeyValuePair<int, SourceMark>(121, SourceMark.Conditional) });
            source.SetCurrent(120);

            string[] rows = Rows(app);
            string current = Assert.Single(rows, row => row.Contains("step 120"));
            Assert.Matches(@"120 ▶ step 120", current);
            Assert.Contains(SourceView.MarkGlyph(SourceMark.Breakpoint, GlyphTier.Full), Assert.Single(rows, row => row.Contains("step 119")));
            Assert.Contains(SourceView.MarkGlyph(SourceMark.Conditional, GlyphTier.Full), Assert.Single(rows, row => row.Contains("step 121")));

            source.SetCurrent(0);
            Assert.DoesNotContain(Rows(app), row => row.Contains("▶"));
            Assert.Equal(120, source.SelectedLine);
        }

        [Fact]
        public void KeysFindAndTheMarginWorkOnTheLinesShown() {
            var source = new SourceView("Source");
            using var app = new AppController(source, new AppState(), Context, 60, new ConsoleAppOptions());
            source.SetSource("one\ntwo\nthree\nfour\ntwo again", null);
            Rows(app);
            app.Handle(InputEvent.Press(ConsoleKey.DownArrow), true);
            Assert.Equal(2, source.SelectedLine);
            app.Handle(InputEvent.Character('/'), true);
            app.Handle(InputEvent.Paste("again"), true);
            Rows(app);
            Assert.Equal(5, source.SelectedLine);
            app.Handle(InputEvent.Press(ConsoleKey.Escape), true);

            var clicked = new List<int>();
            source.MarginClicked += clicked.Add;
            string[] rows = Rows(app);
            int row = Array.FindIndex(rows, text => text.Contains("three"));
            app.Handle(InputEvent.Pointer(1, row, MouseAction.Down, 1), true);
            app.Handle(InputEvent.Pointer(12, row, MouseAction.Down, 1), true);
            Assert.Equal(new[] { 3 }, clicked);
            Assert.Equal(3, source.SelectedLine);
        }

        [Fact]
        public void AMaskedTreeHidesSecretsAtEveryLevelUntilOneIsRevealed() {
            var values = new Dictionary<string, object> { ["$apiKey"] = "k-12345", ["$name"] = "web01", ["$config"] = new Dictionary<string, object> { ["Password"] = "hunter2" }, ["$tokens"] = new[] { "t-98765" }, ["$pinSecret"] = 4711, ["$maxTokens"] = 4096 };
            var explorer = new ObjectExplorer(values, new InspectorOptions { MaskSecrets = true });
            ExplorerNode[] nodes = explorer.Root.Children.ToArray();
            ExplorerNode password = Assert.Single(nodes.Single(node => node.Name == "$config").Children);
            ExplorerNode token = nodes.Single(node => node.Name == "$tokens").Children.First();
            string shown = string.Join(" ", nodes.Concat(new[] { password, token }).Select(node => node.DisplayValue().Text));
            Assert.Contains("web01", shown);
            Assert.Contains("4096", shown);
            foreach (string secret in new[] { "k-12345", "hunter2", "t-98765", "4711" }) { Assert.DoesNotContain(secret, shown); }

            password.Revealed = true;
            Assert.Contains("hunter2", password.DisplayValue().Text);
            ExplorerNode pin = nodes.Single(node => node.Name == "$pinSecret");
            pin.Revealed = true;
            Assert.Equal("4711", pin.DisplayValue().Text);
            Assert.DoesNotContain("k-12345", nodes.Single(node => node.Name == "$apiKey").DisplayValue().Text);
        }

        [Fact]
        public void ReplacingTheTreeKeepsTheSelectionAndIgnoresMembersReadForTheOldOne() {
            static Dictionary<string, object> Values(int count) => new Dictionary<string, object> { ["$a"] = new Dictionary<string, object> { ["Inner"] = count }, ["$count"] = count };
            ExplorerNode first = new ObjectExplorer(Values(1)).Root;
            var tree = new TreeSelect("Variables", new ObjectExplorer(Values(1))) { TypeToFilter = false, Border = BoxStyle.None };
            using var app = new AppController(tree, new AppState(), Context, 60, new ConsoleAppOptions());
            tree.SetRoot(first, Array.Empty<ExplorerNode>());
            Action opened = () => { };
            tree.Loader = (node, open) => opened = open;
            Rows(app);
            tree.Toggle();
            Assert.DoesNotContain(Rows(app), row => row.Contains("Inner"));
            Action late = opened;

            ExplorerNode second = new ObjectExplorer(Values(2)).Root;
            tree.SetRoot(second, Array.Empty<ExplorerNode>());
            late();
            Assert.DoesNotContain(Rows(app), row => row.Contains("Inner"));
            app.Handle(InputEvent.Press(ConsoleKey.DownArrow), true);
            tree.SetRoot(new ObjectExplorer(Values(3)).Root, Array.Empty<ExplorerNode>());
            Assert.Equal("$count", tree.Selected.Name);
            Assert.Contains(Rows(app), row => row.Contains("$count") && row.Contains("3"));
        }

        [Fact]
        public void ScrollingRightReachesTheEndOfALineIndentedWithTabs() {
            var source = new SourceView("Source");
            using var app = new AppController(source, new AppState(), Context, 60, new ConsoleAppOptions());
            source.SetSource(new string('\t', 12) + "12345678", null);
            Assert.DoesNotContain(Rows(app), row => row.Contains("12345678"));
            for (int i = 0; i < 20; i++) { app.Handle(InputEvent.Press(ConsoleKey.RightArrow), true); }
            Assert.Contains(Rows(app), row => row.Contains("12345678"));
        }

        [Fact]
        public void ANarrowPaneScrollsToTheEndOfItsLines() {
            var source = new SourceView("Source");
            using var app = new AppController(source, new AppState(), Context, 60, new ConsoleAppOptions());
            source.SetSource("abcdefghijklmnop", null);
            string[] Narrow() { app.Refresh(null); return app.PrepareFrame(10, 6).ToPlainText().Split('\n'); }
            Narrow();
            for (int i = 0; i < 8; i++) { app.Handle(InputEvent.Press(ConsoleKey.RightArrow), true); }
            Assert.Contains(Narrow(), row => row.Contains("klmnop"));
        }

        [Fact]
        public void ClosingANodeWhileItsMembersAreReadKeepsItClosed() {
            var values = new Dictionary<string, object> { ["$a"] = new Dictionary<string, object> { ["Inner"] = 1 } };
            var tree = new TreeSelect("Variables", new ObjectExplorer(values)) { TypeToFilter = false, Border = BoxStyle.None };
            using var app = new AppController(tree, new AppState(), Context, 60, new ConsoleAppOptions());
            Action read = () => { };
            tree.Loader = (node, open) => read = open;
            Rows(app);
            foreach (ConsoleKey key in new[] { ConsoleKey.RightArrow, ConsoleKey.LeftArrow }) { app.Handle(InputEvent.Press(key), true); }
            read();
            Assert.DoesNotContain(Rows(app), row => row.Contains("Inner"));
            app.Handle(InputEvent.Press(ConsoleKey.RightArrow), true);
            read();
            Assert.Contains(Rows(app), row => row.Contains("Inner"));
        }

        [Fact]
        public void FramelessControlsShowFocusAndTheCaretWithoutColour() {
            var plain = Terminal.CreateContext(TerminalProfile.Fixed(40, 8, ColorDepth.None));
            var tree = new TreeSelect("Variables", new ObjectExplorer(new Dictionary<string, object>())) { TypeToFilter = false, Border = BoxStyle.None, EmptyText = "None in this scope", MarksFocus = false };
            using (var app = new AppController(tree, new AppState(), plain, 60, new ConsoleAppOptions())) {
                Assert.Contains(Rows(app), row => row.Contains("> None in this scope"));
            }
            var input = new TextInput("Expression") { Border = BoxStyle.None };
            using (var app = new AppController(input, new AppState(), plain, 60, new ConsoleAppOptions())) {
                foreach (InputEvent key in new[] { InputEvent.Paste("abc"), InputEvent.Press(ConsoleKey.LeftArrow) }) { app.Handle(key, true); }
                Assert.Contains(Rows(app), row => row.Contains("ab|c"));
            }
        }

        [Fact]
        public void EnterAnswersAQuestionFromItsLastField() {
            var dialogs = new AppDialogs();
            using var app = new AppController(new TextInput("Main"), new AppState(), Context, 60, new ConsoleAppOptions { Dialogs = dialogs });
            string? answer = null;
            var fields = new Stack().Add(new TextInput("User")).Add(new Select("Region", new[] { new Choice(0, "West"), new Choice(1, "East") }));
            dialogs.Show(new FormDialog<string>("Sign in", fields, values => values.Get("User", "") + "@" + values["Region"]) { InitialFocus = "User", EnterAccepts = true }, result => answer = result.Value);
            Rows(app);
            foreach (InputEvent input in new[] { InputEvent.Paste("ada"), InputEvent.Press(ConsoleKey.Enter) }) { app.Handle(input, true); Rows(app); }
            Assert.Null(answer);
            foreach (InputEvent input in new[] { InputEvent.Press(ConsoleKey.DownArrow), InputEvent.Press(ConsoleKey.Enter) }) { app.Handle(input, true); Rows(app); }
            Assert.Equal("ada@1", answer);
        }

        private static string[] Rows(AppController app) { app.Refresh(null); return app.PrepareFrame(40, 16).ToPlainText().Replace("\r\n", "\n").Split('\n'); }
    }
}
