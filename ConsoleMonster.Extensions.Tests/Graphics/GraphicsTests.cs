using ConsoleMonster.Styling;
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ChartForgeX.Raster;
using ConsoleMonster.Canvas;
using ConsoleMonster.Export;
using ConsoleMonster.Graphics;
using ConsoleMonster.Sessions;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Extensions.Tests.Graphics {
    public sealed class GraphicsTests {
        [Fact]
        public void SessionPngUsesItsRecordedPaletteUnlessAnExplicitThemeOverridesIt() {
            string[] colors = Enumerable.Repeat("#445566", 16).ToArray();
            colors[2] = "#12ab34";
            string cast = "{\"version\":2,\"width\":4,\"height\":3,\"theme\":{\"fg\":\"#ffffff\",\"bg\":\"#112233\",\"palette\":\"" + string.Join(":", colors) + "\"}}\n[0,\"o\",\"\\u001b[32m██\"]\n";
            SessionRecording recording = SessionRecording.Read(new StringReader(cast));
            string path = Path.Combine(Path.GetTempPath(), "cm-palette-" + Guid.NewGuid().ToString("N") + ".png");
            try {
                var options = new GraphicsExportOptions();
                Assert.Equal(ExportTheme.Auto, options.Frame.Theme);
                options.Frame = new RecordingExportOptions { Width = 4, Height = 3 }.ToFrameOptions();
                Assert.Equal(ExportTheme.Auto, options.Frame.Theme);
                options.Frame.FontSize = 10; options.Frame.LineHeight = 1; options.Frame.Padding = 0;
                recording.Save(path, options);
                RgbaImage image = RasterImageDecoder.Decode(File.ReadAllBytes(path));
                Assert.Equal((18, 171, 52), (image.Pixels[(3 * image.Width + 3) * 4], image.Pixels[(3 * image.Width + 3) * 4 + 1], image.Pixels[(3 * image.Width + 3) * 4 + 2]));
                Assert.Equal(ExportTheme.Auto, options.Frame.Theme);
                options.Frame.Theme = ExportTheme.Dark;
                recording.Save(path, options);
                image = RasterImageDecoder.Decode(File.ReadAllBytes(path));
                Assert.Equal((19, 161, 14), (image.Pixels[(3 * image.Width + 3) * 4], image.Pixels[(3 * image.Width + 3) * 4 + 1], image.Pixels[(3 * image.Width + 3) * 4 + 2]));
            } finally { File.Delete(path); }
        }

        [Fact]
        public void PngOfContentTallerThanTheExportLimitKeepsTheFirstLinesAndEndsWithAMarker() {
            // 1,200 table rows used to fail with "Height must be between 0 and 1000 cells".
            var table = new Table { Border = TableBorder.Rule };
            table.Column("Line");
            for (int row = 1; row <= 1200; row++) { table.Values("line " + row.ToString("D4", System.Globalization.CultureInfo.InvariantCulture)); }
            var options = new GraphicsExportOptions();
            options.Frame.Width = 80; options.Frame.FontSize = 4; options.Frame.LineHeight = 1; options.Frame.Padding = 0;
            RgbaImage image = RasterImageDecoder.Decode(table.ToPng(options));
            Assert.True(image.Height <= 1000 * 5, "The image holds at most 1,000 lines.");

            CellBuffer frame = ConsoleExporter.Render(table, new ExportOptions { Width = 80 }, ConsoleMonster.Styling.Theme.Dark);
            CellBuffer bounded = GraphicsRenderer.Bounded(frame);
            Assert.Equal(1000, bounded.Height);
            Assert.Equal(frame.GetRowText(998), bounded.GetRowText(998));
            Assert.Contains("+" + (frame.Height - 999).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " more lines", bounded.GetRowText(999));
        }

        [Fact]
        public void DashboardRecordingKeepsLongVtRepaintsInEveryChapterAndAnimation() {
            string folder = Path.Combine(Path.GetTempPath(), "cm-dashboard-recording-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try {
                string path = Path.Combine(folder, "dashboard.cast");
                var sourceFrames = new List<CellBuffer>();
                var sink = new ConsoleMonster.Output.StringTerminalWriter();
                int characters = 0;
                using (var terminal = new ConsoleMonster.Rendering.VtOutput(sink, ConsoleMonster.Capabilities.TerminalProfile.Fixed(120, 40))) {
                    terminal.BeginLive();
                    using (var recorder = SessionRecorder.Start(new SessionRecordingOptions { RecordingPath = path, Width = 120, Height = 40, InProcess = true })) {
                        for (int index = 0; index < 16; index++) {
                            string title = "Capture " + index.ToString("D2");
                            var dashboard = Ui.Dashboard().Title(title).Content(Ui.Text().Markup().Content(string.Join("\n", Enumerable.Range(0, 34)
                                .Select(row => "[accent]" + title + " row " + row.ToString("D2") + " " + new string('x', 90) + "[/]"))));
                            dashboard.ShowElapsed = false;
                            CellBuffer frame = ConsoleExporter.Render(dashboard, new ExportOptions { Width = 120, Height = 40 }, ConsoleMonster.Styling.Theme.Dark);
                            recorder.AddMarker(title);
                            terminal.Invalidate(); terminal.RenderFrame(frame);
                            string repaint = sink.ToString(); sink.Clear(); characters += repaint.Length;
                            recorder.CapturePowerShellOutput(repaint);
                            // VT deliberately leaves the physical terminal's bottom-right cell unwritten.
                            frame.Set(119, 39, " ", ConsoleMonster.Styling.Style.Plain);
                            sourceFrames.Add(frame);
                            System.Threading.Thread.Sleep(30); // The recorded program's frame cadence.
                        }
                    }
                }
                Assert.True(characters > 65536, "The real dashboard fixture must cross the former record limit.");
                SessionRecording recording = SessionRecording.Read(path);
                Assert.Equal(sourceFrames.Count, recording.Chapters.Count);
                for (int index = 0; index < sourceFrames.Count; index++) {
                    Assert.Equal(ConsoleExporter.ToText(sourceFrames[index]), ConsoleExporter.ToText(recording.ChapterFrame(index)));
                }
                var playback = new RecordingExportOptions { Width = 120, Height = 40, FramesPerSecond = 60, MaxFrames = 4096, HoldLastFrame = TimeSpan.Zero };
                string html = recording.Render(OutputFormat.Html, playback).ToText();
                foreach (var chapter in recording.Chapters) { Assert.Contains(chapter.Label, html); }
                string gif = Path.Combine(folder, "dashboard.gif");
                var settings = new GraphicsExportOptions { Frame = new ExportOptions { FontSize = 6, Padding = 0 }, Playback = playback, IdleLimit = TimeSpan.Zero };
                recording.Save(gif, GraphicsFormat.Gif, settings);
                // Slide GIFs start on the first content poster rather than an empty opening screen.
                int contentFrames = recording.CaptureFrames(playback).Count(frame => !string.IsNullOrWhiteSpace(ConsoleExporter.ToText(frame.Frame)));
                Assert.Equal(contentFrames, GifDelays(File.ReadAllBytes(gif), out _).Count);
                Assert.True(GifDelays(File.ReadAllBytes(gif), out _).Count >= sourceFrames.Count);
            } finally { Directory.Delete(folder, true); }
        }

        [Fact]
        public void TextKeepsItsCellPositionsAndSpacesWhenRasterised() {
            var frame = new CellBuffer(7, 1);
            frame.Write(0, 0, "M  M  M", ConsoleMonster.Styling.Style.Plain);
            var image = frame.ToRaster(new GraphicsExportOptions { Frame = new ExportOptions {
                FontSize = 20, LineHeight = 1, Padding = 0, Theme = ExportTheme.Dark
            } });
            foreach (int column in new[] { 0, 3, 6 }) {
                int ink = 0;
                for (int y = 0; y < image.Height; y++) {
                    for (int x = column * 12; x < (column + 1) * 12; x++) { if (Ink(image, x, y)) { ink++; } }
                }
                Assert.True(ink > 10, "Missing text at cell " + column);
            }
            foreach (int column in new[] { 1, 2, 4, 5 }) {
                for (int y = 0; y < image.Height; y++) { Assert.False(Ink(image, column * 12 + 6, y)); }
            }
        }
        [Fact]
        public void BoxAndBlockCellsMeetAcrossEveryPixelAtTheirEdges() {
            var frame = new CellBuffer(4, 3);
            frame.Set(0, 0, "┌", ConsoleMonster.Styling.Style.Plain); frame.Set(1, 0, "─", ConsoleMonster.Styling.Style.Plain); frame.Set(2, 0, "─", ConsoleMonster.Styling.Style.Plain); frame.Set(3, 0, "┐", ConsoleMonster.Styling.Style.Plain);
            frame.Set(0, 1, "│", ConsoleMonster.Styling.Style.Plain); frame.Set(3, 1, "│", ConsoleMonster.Styling.Style.Plain); frame.Set(0, 2, "└", ConsoleMonster.Styling.Style.Plain); frame.Set(1, 2, "─", ConsoleMonster.Styling.Style.Plain); frame.Set(2, 2, "─", ConsoleMonster.Styling.Style.Plain); frame.Set(3, 2, "┘", ConsoleMonster.Styling.Style.Plain);
            var settings = new GraphicsExportOptions { Frame = new ExportOptions { FontSize = 20, LineHeight = 1, Padding = 0, Theme = ExportTheme.Dark } };
            var image = frame.ToRaster(settings);
            Assert.Equal(48, image.Width); Assert.Equal(60, image.Height);
            for (int x = 6; x < 42; x++) { Assert.True(Ink(image, x, 10), "Top border gap at " + x); }
            for (int y = 10; y < 50; y++) { Assert.True(Ink(image, 6, y), "Side border gap at " + y); }
            var blocks = new CellBuffer(2, 2);
            for (int y = 0; y < 2; y++) { for (int x = 0; x < 2; x++) { blocks.Set(x, y, "█", ConsoleMonster.Styling.Style.Plain); } }
            var solid = blocks.ToRaster(settings);
            for (int i = 0; i < solid.Pixels.Length; i += 4) { Assert.True(solid.Pixels[i] > 180); Assert.Equal(255, solid.Pixels[i + 3]); }
        }
        [Theory]
        [InlineData(GraphicsPreset.Slide16x9, 1920, 1080)]
        [InlineData(GraphicsPreset.Slide4x3, 1440, 1080)]
        [InlineData(GraphicsPreset.Social, 1200, 630)]
        public void PresetsProduceSlideDimensionsAndStableEmbeddedText(GraphicsPreset preset, int width, int height) {
            var frame = new CellBuffer(20, 2); frame.Write(0, 0, "A demo: 42 ✓", ConsoleMonster.Styling.Style.Plain);
            var options = new GraphicsExportOptions { Preset = preset };
            byte[] first = frame.ToPng(options), second = frame.ToPng(options);
            Assert.Equal(first, second);
            Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, first.Take(8).ToArray());
            Assert.Equal(width, BigEndian(first, 16)); Assert.Equal(height, BigEndian(first, 20));
        }
        [Fact]
        public void GifAndApngContainTimedAnimationAndChapterPngUsesCompletedView() {
            var recording = SessionRecording.Read(new StringReader("{\"version\":2,\"width\":20,\"height\":3}\n[0,\"m\",\"First\"]\n[0.1,\"o\",\"one\"]\n[1,\"o\",\"\\r\\nfinished\"]\n[5,\"m\",\"Second\"]\n[5.1,\"o\",\"\\r\\ntwo\"]\n"));
            string folder = Path.Combine(Path.GetTempPath(), "cm-graphics-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            try {
                var settings = new GraphicsExportOptions { LoopCount = 2, IdleLimit = TimeSpan.FromSeconds(0.5), Playback = new RecordingExportOptions { Pace = RecordingPace.Source } };
                string gif = Path.Combine(folder, "demo.gif"), apng = Path.Combine(folder, "demo.apng");
                recording.Save(gif, GraphicsFormat.Gif, settings); recording.Save(apng, GraphicsFormat.Apng, settings);
                byte[] bytes = File.ReadAllBytes(gif);
                Assert.Equal("GIF89a", Encoding.ASCII.GetString(bytes, 0, 6)); Assert.Equal(0x3b, bytes[bytes.Length - 1]);
                var delays = GifDelays(bytes, out int repetitions);
                Assert.Equal(1, repetitions); // two total plays in the public API
                Assert.InRange(delays.Count, 3, 4);
                Assert.All(delays.Take(delays.Count - 1), delay => Assert.InRange(delay, 1, 50));
                Assert.True(delays[delays.Count - 1] >= 200);
                byte[] png = File.ReadAllBytes(apng);
                Assert.Contains("acTL", Encoding.ASCII.GetString(png)); Assert.Contains("fcTL", Encoding.ASCII.GetString(png)); Assert.Contains("fdAT", Encoding.ASCII.GetString(png));
                Assert.Contains("finished", ConsoleExporter.ToText(recording.ChapterFrame(0)));
                var slides = recording.SaveChapters(folder, settings); Assert.Equal(2, slides.Count); Assert.All(slides, path => Assert.True(new FileInfo(path).Length > 100));
            } finally { Directory.Delete(folder, true); }
        }
        [Fact]
        public void ChapterSnapshotsKeepEventOrderWhenTimestampsAreEqual() {
            var recording = SessionRecording.Read(new StringReader("{\"version\":2,\"width\":20,\"height\":3}\n[0,\"m\",\"First\"]\n[1,\"o\",\"one\"]\n[1,\"m\",\"Second\"]\n[1,\"o\",\"two\"]\n[1,\"m\",\"Third\"]\n[1,\"o\",\"three\"]\n"));
            Assert.Equal("one", ConsoleExporter.ToText(recording.ChapterFrame(0)).Trim());
            Assert.Equal("onetwo", ConsoleExporter.ToText(recording.ChapterFrame(1)).Trim());
            Assert.Equal("onetwothree", ConsoleExporter.ToText(recording.ChapterFrame(2)).Trim());
            Assert.Throws<ArgumentOutOfRangeException>(() => recording.ChapterFrame(3));
        }
        [Theory]
        [InlineData(2, 2, 400)]
        [InlineData(2, 0, 200)]
        [InlineData(0, 2, 0)]
        public void FinalSourceIdleIsCappedSeparatelyFromTheRequestedHold(int idle, int hold, int expectedDelay) {
            var recording = SessionRecording.Read(new StringReader("{\"version\":2,\"width\":20,\"height\":3}\n[1,\"o\",\"done\"]\n[61,\"m\",\"End\"]\n"));
            string path = Path.Combine(Path.GetTempPath(), "cm-idle-" + Guid.NewGuid().ToString("N") + ".gif");
            try {
                recording.Save(path, GraphicsFormat.Gif, new GraphicsExportOptions {
                    IdleLimit = TimeSpan.FromSeconds(idle), Playback = new RecordingExportOptions { Pace = RecordingPace.Source, HoldLastFrame = TimeSpan.FromSeconds(hold) }
                });
                int last = GifDelays(File.ReadAllBytes(path), out _).Last();
                if (idle == 0) { Assert.InRange(last, 6100, 6200); }
                else { Assert.Equal(expectedDelay, last); }
            } finally { File.Delete(path); }
        }
        [Fact]
        public void ResizedTerminalExportsUseOneCanvasWithoutCropping() {
            var recording = SessionRecording.Read(new StringReader("{\"version\":2,\"width\":10,\"height\":3}\n[0.1,\"o\",\"small\"]\n[0.5,\"r\",\"20x5\"]\n[0.6,\"o\",\"\\r\\nlarge\\u001b[5;20HZ\"]\n"));
            string folder = Path.Combine(Path.GetTempPath(), "cm-resize-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try {
                string gif = Path.Combine(folder, "resize.gif"), apng = Path.Combine(folder, "resize.apng");
                recording.Save(gif, GraphicsFormat.Gif);
                recording.Save(apng, GraphicsFormat.Apng);
                byte[] bytes = File.ReadAllBytes(gif), png = File.ReadAllBytes(apng);
                int width = bytes[6] | (bytes[7] << 8), height = bytes[8] | (bytes[9] << 8);
                Assert.Equal(BigEndian(png, 16), width); Assert.Equal(BigEndian(png, 20), height);
                Assert.True(width >= 20 * 8); Assert.True(height >= 5 * 16);
                Assert.True(GifDelays(bytes, out _).Count >= 2);
            } finally { Directory.Delete(folder, true); }
        }
        [Fact]
        public void GifStartsOnContentAndLoopsByDefaultWithItsFinalHold() {
            var recording = SessionRecording.Read(new StringReader("{\"version\":2,\"width\":16,\"height\":3}\n[0,\"o\",\"\"]\n[1,\"o\",\"Ready\"]\n[2,\"o\",\"\\r\\nDone\"]\n"));
            string folder = Path.Combine(Path.GetTempPath(), "cm-poster-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try {
                var settings = new GraphicsExportOptions { Preset = GraphicsPreset.Slide16x9, Playback = new RecordingExportOptions { Pace = RecordingPace.Source } };
                string gif = Path.Combine(folder, "slides.gif");
                recording.Save(gif, GraphicsFormat.Gif, settings);
                var bytes = File.ReadAllBytes(gif);
                var delays = GifDelays(bytes, out int repetitions);
                Assert.Equal(0, repetitions);
                Assert.Equal(new[] { 100, 200 }, delays);
                var poster = RasterImageDecoder.Decode(bytes);
                Assert.Equal(1920, poster.Width); Assert.Equal(1080, poster.Height);
                settings.LoopCount = 1;
                recording.Save(gif, GraphicsFormat.Gif, settings);
                Assert.Equal(delays, GifDelays(File.ReadAllBytes(gif), out repetitions));
                Assert.Equal(-1, repetitions);
            } finally { Directory.Delete(folder, true); }
        }

        [Fact]
        public void GifApngAndPlayerKeepTheSameExplicitHoldTimeline() {
            var recording = SessionRecording.Read(new StringReader("{\"version\":2,\"width\":20,\"height\":3}\n"
                + "[0,\"o\",\"Read\"]\n[1,\"cm\",\"{\\\"label\\\":\\\"\\\",\\\"hold\\\":3,\\\"pace\\\":null,\\\"chapter\\\":false}\"]\n[1,\"o\",\"\\rNext\"]\n"));
            string folder = Path.Combine(Path.GetTempPath(), "cm-hold-formats-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try {
                var settings = new GraphicsExportOptions { Playback = new RecordingExportOptions { Pace = RecordingPace.Source } };
                string gif = Path.Combine(folder, "hold.gif"), apng = Path.Combine(folder, "hold.apng");
                recording.Save(gif, GraphicsFormat.Gif, settings);
                recording.Save(apng, GraphicsFormat.Apng, settings);
                Assert.Equal(new[] { 400, 200 }, GifDelays(File.ReadAllBytes(gif), out _));
                var delays = new List<int>();
                byte[] png = File.ReadAllBytes(apng);
                for (int p = 8; p < png.Length; p += BigEndian(png, p) + 12) {
                    if (Encoding.ASCII.GetString(png, p + 4, 4) != "fcTL") { continue; }
                    int numerator = (png[p + 28] << 8) | png[p + 29], denominator = (png[p + 30] << 8) | png[p + 31];
                    delays.Add(1000 * numerator / (denominator == 0 ? 100 : denominator));
                }
                Assert.Equal(new[] { 4000, 2000 }, delays);
                Assert.Contains("\"duration\":6000", recording.ToPlayerData(settings.Playback));
            } finally { Directory.Delete(folder, true); }
        }

        [Fact]
        public void ExplicitOpeningHoldStaysOnTheFirstContentPoster() {
            var recording = SessionRecording.Read(new StringReader("{\"version\":2,\"width\":20,\"height\":3}\n"
                + "[0,\"cm\",\"{\\\"label\\\":\\\"Start\\\",\\\"hold\\\":3,\\\"pace\\\":null,\\\"chapter\\\":true}\"]\n[1,\"o\",\"Ready\"]\n[2,\"o\",\"\\rDone \"]\n"));
            string path = Path.Combine(Path.GetTempPath(), "cm-poster-hold-" + Guid.NewGuid().ToString("N") + ".gif");
            try {
                recording.Save(path, GraphicsFormat.Gif, new GraphicsExportOptions {
                    IdleLimit = TimeSpan.Zero, Playback = new RecordingExportOptions { Pace = RecordingPace.Source }
                });
                Assert.Equal(new[] { 400, 200 }, GifDelays(File.ReadAllBytes(path), out _));
            } finally { File.Delete(path); }
        }

        /// <summary>Composed, timed screens (an app's captured frames) encode to GIF and APNG with one frame per screen and its own delay.</summary>
        [Fact]
        public void TimedFrames_SaveAsGifAndApngWithTheirDurations() {
            string folder = Path.Combine(Path.GetTempPath(), "cm-frames-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try {
                var frames = new List<RecordedFrame>();
                long start = 0;
                foreach (int step in new[] { 1, 2, 3 }) {
                    CellBuffer screen = ConsoleExporter.Render(Ui.Text().Content("Step " + step + " of 3"), new ExportOptions { Width = 30, Height = 3 }, ConsoleMonster.Styling.Theme.Dark);
                    frames.Add(new RecordedFrame(screen, start) { Duration = step * 300 });
                    start += step * 300;
                }
                var settings = new GraphicsExportOptions { Frame = new ExportOptions { FontSize = 8 } };
                string gif = Path.Combine(folder, "app.gif"), apng = Path.Combine(folder, "app.png");
                frames.Save(gif, GraphicsFormat.Gif, settings);
                frames.Save(apng, GraphicsFormat.Apng, settings);

                byte[] gifBytes = File.ReadAllBytes(gif);
                Assert.Equal("GIF89a", Encoding.ASCII.GetString(gifBytes, 0, 6));
                Assert.Equal(new[] { 30, 60, 90 }, GifDelays(gifBytes, out _));
                byte[] png = File.ReadAllBytes(apng);
                Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png.Take(8).ToArray());
                int actl = Encoding.ASCII.GetString(png).IndexOf("acTL", StringComparison.Ordinal);
                Assert.True(actl > 0);
                Assert.Equal(3, BigEndian(png, actl + 4));
            } finally { Directory.Delete(folder, true); }
        }

        private static List<int> GifDelays(byte[] bytes, out int repetitions) {
            int position = 13;
            if ((bytes[10] & 0x80) != 0) { position += 3 * (1 << ((bytes[10] & 7) + 1)); }
            List<int> delays = new List<int>(); int delay = 0; repetitions = -1;
            while (bytes[position] != 0x3b) {
                byte marker = bytes[position++];
                if (marker == 0x21) {
                    byte label = bytes[position++];
                    if (label == 0xf9) {
                        Assert.Equal(4, bytes[position++]); position++;
                        delay = bytes[position] | (bytes[position + 1] << 8); position += 2;
                        position++; Assert.Equal(0, bytes[position++]);
                    } else {
                        int length;
                        bool app = label == 0xff;
                        while ((length = bytes[position++]) != 0) {
                            if (app && length == 3 && bytes[position] == 1) { repetitions = bytes[position + 1] | (bytes[position + 2] << 8); }
                            position += length;
                        }
                    }
                } else {
                    Assert.Equal(0x2c, marker);
                    byte packed = bytes[position + 8]; position += 9;
                    if ((packed & 0x80) != 0) { position += 3 * (1 << ((packed & 7) + 1)); }
                    position++; // LZW code size
                    int length; while ((length = bytes[position++]) != 0) { position += length; }
                    delays.Add(delay);
                }
            }
            Assert.Equal(bytes.Length - 1, position);
            return delays;
        }
        private static bool Ink(RgbaImage image, int x, int y) => image.Pixels[(y * image.Width + x) * 4] > 100;
        private static int BigEndian(byte[] bytes, int offset) => (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];

        [Fact]
        public void GifKeepsAnOpeningScreenThatOnlyHasColouredCells() {
            CellBuffer coloured = new CellBuffer(10, 2), text = new CellBuffer(10, 2);
            new Region(coloured).HorizontalLine(0, 0, 10, " ", Style.Plain.WithBackgroundColor(Color.FromRgb(200, 0, 0)));
            new Region(text).Write(0, 0, "done", Style.Plain);
            string path = Path.Combine(Path.GetTempPath(), "cm-opening-" + Guid.NewGuid().ToString("N") + ".gif");
            try {
                new[] { new RecordedFrame(new CellBuffer(10, 2), 0) { Duration = 300 }, new RecordedFrame(coloured, 300) { Duration = 300 }, new RecordedFrame(text, 600) { Duration = 300 } }
                    .Save(path, GraphicsFormat.Gif);
                Assert.Equal(2, GifDelays(File.ReadAllBytes(path), out _).Count);
            } finally { File.Delete(path); }
        }
    }
}
