using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Headless;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Interactive.App {
    /// <summary>Apps that run below the cursor, drawn through the VT writer onto an emulated screen.</summary>
    [Collection("Live sessions")]
    public sealed class InlineAppTests {
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

        private static ConsoleAppOptions Options(HeadlessTerminal terminal) => new ConsoleAppOptions {
            Inline = true,
            Interactive = new InteractiveOptions { Target = terminal, Mode = InteractionMode.Rich },
            Live = new LiveSessionOptions { CaptureConsole = false, TaskbarProgress = false, HandleCancelKey = false, FramesPerSecond = 60 }
        };

        private static string[] Rows(HeadlessTerminal terminal) =>
            terminal.Snapshot().ToPlainText().Replace("\r", string.Empty).Split('\n').Select(row => row.TrimEnd()).ToArray();

        private static HeadlessTerminal Shell(int height = 20) {
            var terminal = new HeadlessTerminal(60, height);
            terminal.Writer!.Write("PS> earlier\r\n");
            terminal.Writer.Flush();
            return terminal;
        }

        [Theory]
        [InlineData(20, true)]
        [InlineData(11, false)]
        public async Task TheMinimumHeightIsAboutTheWindowNotTheRowsAnInlineAppMayUse(int window, bool fits) {
            using HeadlessTerminal terminal = Shell(window);
            ConsoleAppOptions options = Options(terminal);
            options.HeightPercent = 40;
            options.MinimumHeight = 12;
            var query = new TextInput("Query");
            Task<AppState> run = ConsoleApp.RunAsync(query, new AppState(), options);
            terminal.WaitForText(fits ? "Query" : "Make the window larger", Wait);
            // The first row still shows what was there before, so neither view takes more rows than it needs.
            Assert.Equal("PS> earlier", Rows(terminal)[0]);
            terminal.Send("a b");
            if (fits) { terminal.WaitForText("ab", Wait); }
            terminal.Send("Escape");
            await run;
            Assert.Equal(fits ? "ab" : string.Empty, query.Value);
        }

        [Fact]
        public async Task TheAreaSitsBelowEarlierOutputAndGrowsAndShrinksWithTheContent() {
            using HeadlessTerminal terminal = Shell();
            var state = new AppState();
            var query = new TextInput("Query");
            var list = new AppBinding(values => new Rows(Enumerable.Range(1, ((string?)values["Query"] ?? string.Empty).Length).Select(i => (IWidget)new TextBlock("match " + i)).ToArray()));
            ConsoleAppOptions options = Options(terminal);
            options.KeepView = true;
            Task<AppState> run = ConsoleApp.RunAsync(new Rows(query, list), state, options);
            terminal.Send("a b c");
            terminal.WaitForText("match 3", Wait);
            string[] open = Rows(terminal);
            Assert.Equal("PS> earlier", open[0]);
            int last = Array.FindLastIndex(open, row => row.Length > 0);
            Assert.InRange(last, 4, 10);
            terminal.Send("Backspace Backspace");
            Assert.True(terminal.TryWaitFor(frame => !frame.ToPlainText().Contains("match 2"), Wait, CancellationToken.None));
            Assert.True(Array.FindLastIndex(Rows(terminal), row => row.Length > 0) < last);
            terminal.Send("Escape");
            await run;
            string[] left = Rows(terminal);
            Assert.Equal("PS> earlier", left[0]);
            Assert.Equal(open[1].Length, left[1].Length);
            Assert.Contains(left, row => row.Contains("match 1"));
            // The hints belong to the running app.
            Assert.DoesNotContain(left, row => row.IndexOf("esc", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [Fact]
        public async Task WrittenLinesGoAboveTheAreaAndTheAppLeavesNothingElseBehind() {
            using HeadlessTerminal terminal = Shell();
            ConsoleAppOptions options = Options(terminal);
            options.Live!.CaptureConsole = true;
            Task<AppState> run = ConsoleApp.RunAsync(new TextBlock("AREA"), null, options);
            terminal.WaitForText("AREA", Wait);
            Console.WriteLine("from a worker");
            terminal.WaitForText("from a worker", Wait);
            string[] rows = Rows(terminal);
            Assert.True(Array.IndexOf(rows, "from a worker") < Array.IndexOf(rows, "AREA"), string.Join("|", rows));
            terminal.Send("Escape");
            await run;
            Assert.Equal(new[] { "PS> earlier", "from a worker" }, Rows(terminal).Where(row => row.Length > 0));
        }

        [Fact]
        public async Task AShortAppMakesRoomForItsListAndTheMouseFindsItsRows() {
            using HeadlessTerminal terminal = Shell();
            var colour = new Select("Colour", new[] { "red", "green", "blue", "white" }.Select(name => new Choice(name))) { Dropdown = true };
            Task<AppState> run = ConsoleApp.RunAsync(colour, null, Options(terminal));
            terminal.WaitForText("Colour", Wait);
            terminal.Send("Enter");
            Assert.True(terminal.TryWaitFor(frame => frame.ToPlainText().Contains("white"), Wait, CancellationToken.None), terminal.Snapshot().ToPlainText());
            string[] rows = Rows(terminal);
            int row = Array.FindIndex(rows, text => text.Contains("blue"));
            int column = rows[row].IndexOf("blue", StringComparison.Ordinal);
            terminal.Send(InputEvent.Mouse(column, row));
            terminal.Send(InputEvent.Mouse(column, row, pressed: false));
            Assert.True(terminal.TryWaitFor(frame => !frame.ToPlainText().Contains("white"), Wait, CancellationToken.None), terminal.Snapshot().ToPlainText());
            terminal.Send("Escape");
            Assert.Equal("blue", (await run)["Colour"]);
        }

        [Fact]
        public async Task ADialogOverAOneLineAppIsShownWholeAndTheAreaShrinksBack() {
            using HeadlessTerminal terminal = Shell();
            ConsoleAppOptions options = Options(terminal);
            options.Command.Add(new AppCommand("deploy", "Deploy now", (_, _) => Task.CompletedTask));
            Task<AppState> run = ConsoleApp.RunAsync(new TextBlock("AREA"), null, options);
            terminal.WaitForText("AREA", Wait);
            int before = Array.FindLastIndex(Rows(terminal), row => row.Length > 0);
            terminal.Send("Ctrl+K");
            Assert.True(terminal.TryWaitFor(frame => frame.ToPlainText().Contains("Deploy now") && frame.ToPlainText().Contains("╰"), Wait, CancellationToken.None), terminal.Snapshot().ToPlainText());
            Assert.Equal("PS> earlier", Rows(terminal)[0]);
            terminal.Send("Escape");
            Assert.True(terminal.TryWaitFor(frame => !frame.ToPlainText().Contains("╰"), TimeSpan.FromSeconds(3), CancellationToken.None), terminal.Snapshot().ToPlainText());
            Assert.Equal(before, Array.FindLastIndex(Rows(terminal), row => row.Length > 0));
            terminal.Send("Escape");
            await run;
        }

        [Fact]
        public async Task HeightPercentLimitsTallContentAndTheFooterStays() {
            using HeadlessTerminal terminal = Shell();
            ConsoleAppOptions options = Options(terminal);
            options.HeightPercent = 40;
            Task<AppState> run = ConsoleApp.RunAsync(new Rows(Enumerable.Range(1, 50).Select(i => (IWidget)new TextBlock("line " + i)).ToArray()), null, options);
            terminal.WaitForText("line 1", Wait);
            string[] rows = Rows(terminal);
            Assert.Equal(8, Array.FindLastIndex(rows, row => row.Length > 0));
            Assert.Contains("esc", rows[8], StringComparison.OrdinalIgnoreCase);
            terminal.Send("Escape");
            await run;
        }

        [Fact]
        public async Task TheViewLeftBehindHasTheRowsAndTheActionOutputThatWereOnScreen() {
            using HeadlessTerminal terminal = Shell();
            ConsoleAppOptions options = Options(terminal);
            options.HeightPercent = 50;
            options.KeepView = true;
            options.Command.Add(new AppCommand("deploy", "Deploy now", (context, _) => { context.Write("copied 3 files"); return Task.CompletedTask; }) { Shortcut = new KeyChord(ConsoleKey.F5) });
            Task<AppState> run = ConsoleApp.RunAsync(new Rows(Enumerable.Range(1, 50).Select(i => (IWidget)new TextBlock("line " + i)).ToArray()), null, options);
            terminal.WaitForText("line 1", Wait);
            terminal.Send("F5");
            Assert.True(terminal.TryWaitFor(frame => frame.ToPlainText().Contains("completed"), Wait, CancellationToken.None), terminal.Snapshot().ToPlainText());
            string[] Lines() => Rows(terminal).Where(row => row.StartsWith("line ", StringComparison.Ordinal)).ToArray();
            string[] shown = Lines();
            terminal.Send("Escape");
            await run;
            Assert.Equal(shown, Lines());
            Assert.Contains(Rows(terminal), row => row.Contains("copied 3 files"));
        }

        [Fact]
        public async Task ActionOutputDoesNotMakeTheViewLeftBehindTallerThanTheApp() {
            using HeadlessTerminal terminal = Shell();
            ConsoleAppOptions options = Options(terminal);
            options.HeightPercent = 25;
            options.KeepView = true;
            options.Command.Add(new AppCommand("deploy", "Deploy now", (context, _) => { context.Write("copied 3 files"); return Task.CompletedTask; }) { Shortcut = new KeyChord(ConsoleKey.F5) });
            Task<AppState> run = ConsoleApp.RunAsync(new Rows(Enumerable.Range(1, 50).Select(i => (IWidget)new TextBlock("line " + i)).ToArray()), null, options);
            terminal.WaitForText("line 1", Wait);
            terminal.Send("F5");
            Assert.True(terminal.TryWaitFor(frame => frame.ToPlainText().Contains("completed"), Wait, CancellationToken.None), terminal.Snapshot().ToPlainText());
            terminal.Send("Escape");
            await run;
            // A row of earlier output, then at most the five rows the app had, of which one was its footer.
            string[] rows = Rows(terminal);
            Assert.InRange(Array.FindLastIndex(rows, row => row.Length > 0), 1, 4);
            Assert.Equal("line 1", rows[1]);
            Assert.Contains(rows, row => row.Contains("completed"));
        }

        [Fact]
        public async Task ALiveSessionChosenInlineLeavesTheOptionsForTheNextAppAsTheyWere() {
            using HeadlessTerminal terminal = Shell();
            ConsoleAppOptions options = Options(terminal);
            options.Inline = false;
            options.Live!.Mode = LiveMode.Inline;
            options.Live.InlineHeightFraction = 0.5;
            Task<AppState> run = ConsoleApp.RunAsync(new TextBlock("FIRST"), null, options);
            terminal.WaitForText("FIRST", Wait);
            Assert.Contains("PS> earlier", Rows(terminal));
            terminal.Send("Escape");
            await run;
            Assert.False(options.Inline);
            Assert.Equal(100, options.HeightPercent);
        }

        [Fact]
        public async Task OptionsUsedAgainDoNotBringBackTheViewOfTheAppBefore() {
            using HeadlessTerminal terminal = Shell();
            LiveSessionOptions live = Options(terminal).Live!;
            foreach (bool keep in new[] { true, false }) {
                ConsoleAppOptions options = Options(terminal);
                options.Live = live;
                options.KeepView = keep;
                string text = keep ? "FIRST" : "SECOND";
                Task<AppState> run = ConsoleApp.RunAsync(new TextBlock(text), null, options);
                terminal.WaitForText(text, Wait);
                terminal.Send("Escape");
                await run;
            }
            Assert.Equal(new[] { "PS> earlier", "FIRST" }, Rows(terminal).Where(row => row.Length > 0));
        }

        // An inline frame is one column narrower than the window; that is not a resize.
        [Fact]
        public void AnUnchangedWindowIsNeverTakenForAResize() {
            using HeadlessTerminal terminal = Shell();
            using var session = new LiveSession(new TextBlock("AREA"), new LiveSessionOptions {
                Target = terminal, Mode = LiveMode.Inline, CaptureConsole = false, TaskbarProgress = false, HandleCancelKey = false, FramesPerSecond = 60
            });
            session.Start();
            Assert.True(SpinWait.SpinUntil(() => session.FramesRendered > 5, Wait));
            Assert.Equal(0, session.Resizes);
        }
    }
}
