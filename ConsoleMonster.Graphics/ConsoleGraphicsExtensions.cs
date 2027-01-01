using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using ChartForgeX.Raster;
using ConsoleMonster.Canvas;
using ConsoleMonster.Export;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Sessions;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Graphics {
    /// <summary>Image and animation extensions alongside ConsoleExporter. External engines stay in this add-on.</summary>
    public static class ConsoleGraphicsExtensions {
        /// <summary>Rasterises a frame with the core's geometric glyphs and ChartForgeX typography.</summary>
        public static RgbaImage ToRaster(this CellBuffer frame, GraphicsExportOptions? options = null) => GraphicsRenderer.Render(frame, options ?? new GraphicsExportOptions());
        /// <summary>Encodes a rendered frame as PNG.</summary>
        public static byte[] ToPng(this CellBuffer frame, GraphicsExportOptions? options = null) => GraphicsRenderer.Png(frame, options ?? new GraphicsExportOptions());
        /// <summary>Renders a widget and encodes PNG.</summary>
        public static byte[] ToPng(this IWidget widget, GraphicsExportOptions? options = null) {
            GraphicsExportOptions settings = options ?? new GraphicsExportOptions();
            return Render(widget, settings).ToPng(settings);
        }
        /// <summary>Encodes the latest live-session snapshot as PNG.</summary>
        public static byte[] ToPng(this LiveSession session, GraphicsExportOptions? options = null) =>
            (session.Snapshot() ?? throw new InvalidOperationException("The live session has not drawn a frame.")).ToPng(options);
        /// <summary>Saves a frame as PNG.</summary><param name="frame">The frame.</param><param name="path">The file.</param><param name="options">Canvas, fonts and background.</param>
        public static void Save(this CellBuffer frame, string path, GraphicsExportOptions? options = null) => GraphicsOutput.Bytes(path, frame.ToPng(options));
        /// <summary>Renders a widget and saves PNG.</summary>
        public static void Save(this IWidget widget, string path, GraphicsExportOptions options) => GraphicsOutput.Bytes(path, widget.ToPng(options));
        /// <summary>Saves a recording's final frame, or the frame at a source time.</summary>
        public static void Save(this SessionRecording recording, string path, GraphicsExportOptions options, TimeSpan? at = null) {
            GraphicsExportOptions settings = (options ?? new GraphicsExportOptions()).ForRecording(recording);
            CellBuffer frame = at.HasValue ? recording.FrameAt(at.Value)
                : (settings.Playback == null ? recording : recording.Trim(settings.Playback)).FinalFrame();
            frame.Save(path, settings);
        }
        /// <summary>Saves one numbered PNG per chapter. Destination is a directory; chapter labels never become paths.</summary>
        public static IReadOnlyList<string> SaveChapters(this SessionRecording recording, string directory, GraphicsExportOptions? options = null, CancellationToken cancellationToken = default) {
            options = (options ?? new GraphicsExportOptions()).ForRecording(recording);
            if (recording.Chapters.Count == 0) { throw new InvalidOperationException("The recording has no chapters. Add # demo: chapter directives."); }
            Directory.CreateDirectory(directory);
            List<string> paths = new List<string>();
            for (int i = 0; i < recording.Chapters.Count; i++) {
                cancellationToken.ThrowIfCancellationRequested();
                string path = Path.Combine(directory, "slide-" + (i + 1).ToString("D3", System.Globalization.CultureInfo.InvariantCulture) + ".png");
                recording.ChapterFrame(i).Save(path, options); paths.Add(path);
            }
            return paths.AsReadOnly();
        }
        /// <summary>Encodes a terminal recording to GIF or APNG. PNG selects the final frame.</summary>
        public static void Save(this SessionRecording recording, string path, GraphicsFormat format, GraphicsExportOptions? options = null, CancellationToken cancellationToken = default) {
            cancellationToken.ThrowIfCancellationRequested();
            GraphicsOutput.ValidatePath(path);
            GraphicsExportOptions settings = (options ?? new GraphicsExportOptions()).ForRecording(recording);
            if (format == GraphicsFormat.Png) { recording.Save(path, settings); return; }
            SaveFrames(recording.CaptureFrames(Playback(settings), trimEmptyRows: settings.Preset == GraphicsPreset.Docs), path, format, settings, cancellationToken);
        }
        /// <summary>Encodes recorded dashboard events through the existing widget replay engine.</summary>
        public static void Save(this IWidget dashboard, IEnumerable<LiveEvent> events, string path, GraphicsFormat format,
            GraphicsExportOptions? options = null, CancellationToken cancellationToken = default) {
            GraphicsExportOptions settings = options ?? new GraphicsExportOptions();
            SaveFrames(Recording.CaptureFrames(dashboard, events, Playback(settings)), path, format, settings, cancellationToken);
        }
        /// <summary>
        /// Encodes already composed, timed screens (from <c>ScreenCapture.ToRecordedFrames</c>, a headless terminal or
        /// <c>Recording.CaptureFrames</c>) to GIF or APNG; PNG writes the last frame. Each frame keeps its own duration.
        /// </summary>
        /// <param name="frames">The screens in playback order, each with its start and duration in milliseconds.</param>
        /// <param name="path">The file to write; an existing file is replaced only after encoding succeeds.</param>
        /// <param name="format">Gif, Apng or Png.</param>
        /// <param name="options">Canvas, fonts, background and loop count.</param>
        /// <param name="cancellationToken">Cancels encoding.</param>
        public static void Save(this IReadOnlyList<RecordedFrame> frames, string path, GraphicsFormat format, GraphicsExportOptions? options = null, CancellationToken cancellationToken = default) {
            if (frames == null) { throw new ArgumentNullException(nameof(frames)); }
            SaveFrames(frames, path, format, options ?? new GraphicsExportOptions(), cancellationToken);
        }
        private static RecordingExportOptions Playback(GraphicsExportOptions settings) {
            settings.Validate();
            RecordingExportOptions source = settings.Playback;
            RecordingExportOptions playback = source.Clone();
            playback.IdleLimit = settings.IdleLimit;
            playback.Theme = settings.Frame.Theme;
            playback.CustomTheme = settings.Frame.Theme == ExportTheme.Light ? settings.Frame.LightTheme : settings.Frame.Theme == ExportTheme.Current ? null : settings.Frame.DarkTheme;
            // Speed-up must not turn a ten-fps export into a sixty-fps animation.
            playback.FramesPerSecond = source.FramesPerSecond / Math.Max(1, source.Speed);
            return playback;
        }
        private static CellBuffer Render(IWidget widget, GraphicsExportOptions settings) {
            ExportOptions frame = settings.Frame.ResolveCurrent();
            bool fitCode = settings.Fit == GraphicsFit.Content
                && (settings.Preset == GraphicsPreset.Slide16x9 || settings.Preset == GraphicsPreset.Slide4x3);
            return ConsoleExporter.Render(widget, frame,
                frame.Theme == ExportTheme.Light ? frame.LightTheme ?? Theme.Light : frame.DarkTheme ?? (frame.Theme == ExportTheme.HighContrast ? Theme.HighContrast : Theme.Dark),
                fitCode);
        }
        private static bool IsEmpty(CellBuffer frame) {
            for (int y = 0; y < frame.Height; y++) {
                for (int x = 0; x < frame.Width; x++) {
                    Style style = frame[x, y].Style;
                    if (!string.IsNullOrWhiteSpace(frame[x, y].Glyph) || !style.BackgroundColor.IsDefault
                        || (style.Decoration & (TextDecoration.Underline | TextDecoration.Strikethrough | TextDecoration.Reverse)) != 0) { return false; }
                }
            }
            return true;
        }
        private static void SaveFrames(IReadOnlyList<RecordedFrame> frames, string path, GraphicsFormat format, GraphicsExportOptions settings, CancellationToken token) {
            settings.Validate(); token.ThrowIfCancellationRequested();
            GraphicsOutput.ValidatePath(path);
            if (format == GraphicsFormat.Gif) {
                int start = 0;
                while (start < frames.Count - 1 && IsEmpty(frames[start].Frame)) { start++; }
                if (start > 0) {
                    TimeSpan openingHold = TimeSpan.Zero;
                    for (int i = 0; i < start; i++) { openingHold += frames[i].ExplicitHold; }
                    List<RecordedFrame> visible = new List<RecordedFrame>();
                    for (int i = start; i < frames.Count; i++) { visible.Add(frames[i]); }
                    if (openingHold > TimeSpan.Zero) {
                        RecordedFrame poster = visible[0];
                        visible[0] = new RecordedFrame(poster.Frame, poster.Start) {
                            Duration = checked(poster.Duration + (long)openingHold.TotalMilliseconds), ExplicitHold = poster.ExplicitHold + openingHold
                        };
                    }
                    frames = visible;
                }
            }
            if (frames.Count == 0) { throw new ArgumentException("The recording has no frames."); }
            if (format == GraphicsFormat.Png) { frames[frames.Count - 1].Frame.Save(path, settings); return; }
            // Render on demand: GIF's palette and encoding passes retain only bounded RGBA working buffers.
            int columns = 1, rows = 1;
            foreach (RecordedFrame frame in frames) {
                columns = Math.Max(columns, GraphicsRenderer.ContentColumns(frame.Frame, settings));
                rows = Math.Max(rows, settings.Preset != GraphicsPreset.Docs && settings.Fit == GraphicsFit.Content ? ConsoleExporter.MeasureContentRows(frame.Frame) : frame.Frame.Height);
            }
            GraphicsLayout layout = GraphicsRenderer.Layout(frames[0].Frame, settings, columns, rows);
            RgbaImage first = GraphicsRenderer.Render(frames[0].Frame, settings, layout);
            RasterAnimationSource source = new RasterAnimationSource(first.Width, first.Height, frames.Count, (index, cancellation) => {
                cancellation.ThrowIfCancellationRequested();
                return new RasterAnimationFrame(index == 0 ? first : GraphicsRenderer.Render(frames[index].Frame, settings, layout),
                    TimeSpan.FromMilliseconds(Math.Max(10, frames[index].Duration)));
            });
            if (format != GraphicsFormat.Gif && format != GraphicsFormat.Apng) { throw new ArgumentOutOfRangeException(nameof(format)); }
            GraphicsOutput.Write(path, stream => RasterAnimationEncoder.WriteTo(stream, source,
                format == GraphicsFormat.Gif ? RasterAnimationFormat.Gif : RasterAnimationFormat.Apng,
                new RasterAnimationOptions { PlayCount = settings.LoopCount }, token));
        }
    }
}
