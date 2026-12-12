using System;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.CLI.Reader;
using ConsoleMonster.Input;
using ConsoleMonster.Live;
using ConsoleMonster.Markdown;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Tests.FileSystem;
using Xunit;

namespace ConsoleMonster.CLI.Tests {
    [Collection("Live sessions")]
    public sealed class ReaderFormatTests {
        [Fact]
        public void WatchConstrainsTheDocumentOnALargerSurfaceAndReflowsOnShrink() {
            using var temp = new TempFolder();
            string path = temp.File("guide.md", new string('w', 75));
            var reader = new Document(path, "auto", new MarkdownRenderOptions());
            var context = new RenderContext(TerminalProfile.Fixed(100, 12), Theme.Dark);
            string At(int width) {
                string result = "";
                reader.Watch(new WatchOptions {
                    Live = false, Count = 1,
                    Print = widget => result = FrameComposer.Compose(widget, width, 12, context).ToPlainText()
                }, 40, CancellationToken.None);
                return result;
            }
            string wide = At(100);
            Assert.Contains(new string('w', 40), wide);
            Assert.DoesNotContain(new string('w', 41), wide);
            Assert.Contains(new string('w', 35), wide);
            Assert.Contains(new string('w', 20), At(20));
        }

        [Theory]
        [InlineData("data.csv", "Name,Notes\nBeta,second\nAlpha,\"one,two\"")]
        [InlineData("data.tsv", "Name\tNotes\nBeta\tsecond\nAlpha\t\"one,two\"")]
        public void CommanderOpensASortableTableAndQReturnsToTheCaller(string name, string content) {
            using var temp = new TempFolder();
            var target = new RecordingTarget(TerminalProfile.Fixed(90, 12), "F3 'q' F4");
            using (Terminal.Use(target)) { ViewCommand.Open(temp.File(name, content), CancellationToken.None); }
            string shown = target.Screens.LastFrame!.ToPlainText();
            Assert.Contains("one,two", shown);
            Assert.Contains("Alpha", shown);
            Assert.Contains("Beta", shown);
            Assert.True(shown.IndexOf("Alpha", StringComparison.Ordinal) < shown.IndexOf("Beta", StringComparison.Ordinal), shown);
            Assert.Equal(1, Assert.IsType<ScriptedInput>(target.Input).Remaining);
        }

        [Theory]
        [InlineData("settings.json", "{\"site\":{\"city\":\"Warsaw\"}}")]
        [InlineData("settings.xml", "<root><site><city>Warsaw</city></site></root>")]
        [InlineData("records.ndjson", "{\"city\":\"Warsaw\"}\n{\"city\":\"Berlin\"}")]
        public void ExplorerOpensStructuredChildren(string name, string content) {
            using var temp = new TempFolder();
            var target = new RecordingTarget(TerminalProfile.Fixed(90, 12), "Right 'q'");
            using (Terminal.Use(target)) { ViewCommand.Explore(temp.File(name, content), CancellationToken.None); }
            string shown = target.Screens.LastFrame!.ToPlainText();
            Assert.Contains("city", shown);
            Assert.Contains("Warsaw", shown);
        }

        [Fact]
        public void CommanderKeepsAShortDocumentOpenUntilQuit() {
            using var temp = new TempFolder();
            var target = new RecordingTarget(TerminalProfile.Fixed(90, 12), "'q' Down");
            using (Terminal.Use(target)) { ViewCommand.Open(temp.File("guide.md", "# Welcome"), CancellationToken.None); }
            Assert.Contains(target.Screens.Frames, frame => frame.ToPlainText().Contains("Welcome"));
            Assert.Equal(1, Assert.IsType<ScriptedInput>(target.Input).Remaining);
        }

        [Fact]
        public async Task CastPlaybackUsesSourceTimeAndRedirectionWritesOnlyTheFinalScreen() {
            const string cast = """
                {"version":2,"width":20,"height":3}
                [0,"o","First"]
                [1,"r","25x4"]
                [2,"o","\r\u001b[32mFinal"]
                """;
            using var temp = new TempFolder();
            string path = temp.File("demo.cast", cast);
            var reader = new Document(path, "auto", new MarkdownRenderOptions());
            var body = await reader.ReadAsync(CancellationToken.None, true);
            string At(int seconds) => FrameComposer.Compose(body, 30, 8, new RenderContext(
                TerminalProfile.Fixed(30, 8), Theme.Dark, elapsed: TimeSpan.FromSeconds(seconds))).ToPlainText();
            Assert.Contains("First", At(0));
            Assert.Contains("Final", At(2));
            var result = await CmonProcess.Run("", "view", path);
            Assert.Equal(0, result.Code);
            Assert.Contains("Final", result.Output);
            Assert.DoesNotContain("First", result.Output);
            Assert.DoesNotContain('\u001b', result.Output);
        }

        [Fact]
        public async Task BinaryPreviewPreservesBytesInHexAndPrintsOnlyAsciiInTheGutter() {
            using var temp = new TempFolder();
            string binary = temp.Combine("blob.bin");
            System.IO.File.WriteAllBytes(binary, new byte[] { 0, 27, 65, 255 });
            var hex = await CmonProcess.Run("", "view", binary);
            Assert.Equal(0, hex.Code);
            Assert.Contains("00 1B 41 FF", hex.Output);
            Assert.Contains("|..A.|", hex.Output);
        }

        [Fact]
        public async Task QuotedTableFieldsKeepMarkupLiteralAndStripTerminalInstructions() {
            var csv = await CmonProcess.Run("id,notes\n1,\"[fail]abc[/] \u001b[31mred, \"\"quoted\"\"\"\n", "view", "-", "--format", "csv");
            Assert.Equal(0, csv.Code);
            Assert.Contains("[fail]abc[/]", csv.Output);
            Assert.Contains("red, \"quoted\"", csv.Output);
            Assert.DoesNotContain('\u001b', csv.Output);
        }

        [Fact]
        public async Task MermaidInputUsesDiagramRenderingWhileUnsupportedFencesStayReadable() {
            var diagram = await CmonProcess.Run("flowchart LR\n  A[Laptop] --> B[Router]", "view", "-", "--format", "mermaid");
            Assert.Equal(0, diagram.Code);
            Assert.Contains("Router", diagram.Output);
            Assert.DoesNotContain("flowchart LR", diagram.Output);
            var fallback = await CmonProcess.Run("pie\n  \"One\" : 1", "view", "-", "--format", "mermaid");
            Assert.Equal(0, fallback.Code);
            Assert.Contains("\"One\" : 1", fallback.Output);
        }

        [Fact]
        public async Task ImageRedirectionShowsTheDecodedFileDimensionsInsteadOfSendingPixels() {
            using var temp = new TempFolder();
            string path = temp.Combine("preview.ppm");
            System.IO.File.WriteAllBytes(path, "P6\n2 1\n255\nABCDEF"u8.ToArray());
            var image = await CmonProcess.Run("", "view", path);
            Assert.Equal(0, image.Code);
            Assert.Contains("[image: preview.ppm 2x1]", image.Output);
            Assert.DoesNotContain('\u001b', image.Output);
        }
    }
}
