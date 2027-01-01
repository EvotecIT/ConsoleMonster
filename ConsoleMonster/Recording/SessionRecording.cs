using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Export;
using ConsoleMonster.Serialization;

namespace ConsoleMonster.Sessions {
    /// <summary>Reads asciicast v2 and v3 sessions and replays their VT output through ConsoleMonster's cell renderer.</summary>
    public sealed class SessionRecording {
        private readonly List<CastEvent> _events = new List<CastEvent>();
        private string _header = string.Empty;
        private Styling.Theme? _recordedTheme;
        /// <summary>Initial terminal columns.</summary>
        public int Width { get; private set; }
        /// <summary>Initial terminal rows.</summary>
        public int Height { get; private set; }
        /// <summary>Recording title.</summary>
        public string Title { get; private set; } = "Console session";
        /// <summary>Capture mode stated in the file, or external for third-party casts.</summary>
        public string Mode { get; private set; } = "external asciicast";

        /// <summary>Reads a local cast. No companion file or remote resource is needed for playback.</summary>
        public static SessionRecording Read(string path) {
            using (StreamReader reader = new StreamReader(path, Encoding.UTF8)) { return Read(reader); }
        }
        /// <summary>Reads a v2 or v3 cast, rejecting invalid headers, dimensions and event times that go backwards.</summary>
        public static SessionRecording Read(TextReader reader) {
            if (reader == null) { throw new ArgumentNullException(nameof(reader)); }
            SessionRecording recording = new SessionRecording();
            long size = 0;
            recording._header = ReadBoundedLine(reader, ref size) ?? throw new FormatException("Missing asciicast header.");
            Dictionary<string, object?> header = MiniJson.Read(recording._header) as Dictionary<string, object?> ?? throw new FormatException("Invalid asciicast header.");
            int version = Number(header, "version");
            if (version == 3) {
                recording._header = SessionCastWriter.Json(ToVersion2Header(header));
                header = (Dictionary<string, object?>)MiniJson.Read(recording._header)!;
            } else if (version != 2) { throw new FormatException("Session recordings require asciicast v2 or v3."); }
            recording._recordedTheme = SessionPalette.Read(header);
            recording.Width = Number(header, "width"); recording.Height = Number(header, "height");
            Dimensions(recording.Width, recording.Height);
            if (header.TryGetValue("title", out object? title)) { recording.Title = title as string ?? recording.Title; }
            if (header.TryGetValue("consolemonster", out object? metadata) && metadata is Dictionary<string, object?> map && map.TryGetValue("mode", out object? mode)) { recording.Mode = mode as string ?? recording.Mode; }
            string? line;
            double previous = 0;
            while ((line = ReadBoundedLine(reader, ref size)) != null) {
                if (recording._events.Count >= 1000000) { throw new FormatException("The recording exceeds the playback input limit."); }
                if (string.IsNullOrWhiteSpace(line) || (version == 3 && line[0] == '#')) { continue; }
                List<object?> item = MiniJson.Read(line) as List<object?> ?? throw new FormatException("Invalid asciicast event.");
                if (item.Count != 3 || !(item[1] is string kind) || !(item[2] is string data) || !double.TryParse(item[0] as string, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
                    || double.IsNaN(seconds) || double.IsInfinity(seconds) || (version == 3 ? (seconds < 0 || (seconds += previous) < previous) : seconds < previous) || seconds > 86400 * 365) { throw new FormatException("Invalid asciicast event time or payload."); }
                previous = seconds;
                if (kind == "cm") { SessionMarkerData.Read(TimeSpan.FromSeconds(seconds), data); }
                if (kind == "r") { ParseSize(data, out int w, out int h); Dimensions(w, h); }
                if (kind == "o" || kind == "r" || kind == "m" || kind == "cm") { recording._events.Add(new CastEvent(seconds, kind, data)); }
                // The exit status isn't shown, but the time until it is part of the recording.
                else if (version == 3 && kind == "x") { recording._events.Add(new CastEvent(seconds, "o", "")); }
            }
            return recording;
        }
        // Version 3 keeps the size and theme under "term" and stores each event's delay instead of its time.
        private static Dictionary<string, object?> ToVersion2Header(Dictionary<string, object?> header) {
            if (!header.TryGetValue("term", out object? value) || !(value is Dictionary<string, object?> term)) { throw new FormatException("Missing or invalid term."); }
            Dictionary<string, object?> result = new Dictionary<string, object?> { ["version"] = 2, ["width"] = Number(term, "cols"), ["height"] = Number(term, "rows") };
            if (header.TryGetValue("title", out object? title) && title is string) { result["title"] = title; }
            if (header.TryGetValue("timestamp", out object? timestamp) && long.TryParse(timestamp as string, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long seconds)) { result["timestamp"] = seconds; }
            if (header.TryGetValue("idle_time_limit", out object? idle) && decimal.TryParse(idle as string, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal limit)) { result["idle_time_limit"] = limit; }
            if (term.TryGetValue("theme", out object? theme) && theme is Dictionary<string, object?>) { result["theme"] = theme; }
            return result;
        }
        private static string? ReadBoundedLine(TextReader reader, ref long size) {
            StringBuilder line = new StringBuilder();
            int character;
            while ((character = reader.Read()) >= 0) {
                if (++size > 128 * 1024 * 1024) { throw new FormatException("The recording exceeds the playback input limit."); }
                if (character == '\n') { return line.ToString(); }
                if (character == '\r') {
                    if (reader.Peek() == '\n') {
                        reader.Read();
                        if (++size > 128 * 1024 * 1024) { throw new FormatException("The recording exceeds the playback input limit."); }
                    }
                    return line.ToString();
                }
                if (line.Length >= 1024 * 1024) { throw new FormatException("The recording exceeds the playback input limit."); }
                line.Append((char)character);
            }
            return line.Length == 0 ? null : line.ToString();
        }
        private static int Number(Dictionary<string, object?> map, string key) {
            if (!map.TryGetValue(key, out object? value) || !int.TryParse(value as string, NumberStyles.None, CultureInfo.InvariantCulture, out int number)) { throw new FormatException("Missing or invalid " + key + "."); }
            return number;
        }
        private static void Dimensions(int width, int height) {
            if (width < 1 || height < 1 || width > 1000 || height > 1000 || (long)width * height > 250000) { throw new FormatException("Invalid terminal dimensions."); }
        }
        private static void ParseSize(string data, out int width, out int height) {
            string[] parts = data.Split('x');
            if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out width) || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out height)) { throw new FormatException("Invalid resize event."); }
        }
        /// <summary>Reconstructs the last visible frame, including cursor movement, colour and resizes.</summary>
        public CellBuffer FinalFrame() => Replay().Snapshot();

        // A terminal player advances in source time. Hold only the current screen and apply each
        // event once, including resizes. Recording.FrameAt remains available for random access.
        internal sealed class PlaybackCursor {
            private readonly SessionRecording _recording;
            private readonly VtScreen _screen;
            private int _next;
            private CellBuffer? _frame;

            internal PlaybackCursor(SessionRecording recording) {
                _recording = recording;
                _screen = new VtScreen(recording.Width, recording.Height, false);
            }

            internal CellBuffer Advance(TimeSpan elapsed) {
                int previous = _next;
                while (_next < _recording._events.Count && _recording._events[_next].At <= elapsed) {
                    Apply(_screen, _recording._events[_next++]);
                }
                if (_frame == null || previous != _next) { _frame = _screen.Snapshot(); }
                return _frame;
            }
        }
        /// <summary>Reconstructs the screen at a source recording time, before playback speed or idle compression.</summary>
        public CellBuffer FrameAt(TimeSpan time) {
            if (time < TimeSpan.Zero) { throw new ArgumentOutOfRangeException(nameof(time)); }
            VtScreen screen = new VtScreen(Width, Height, false);
            foreach (CastEvent item in _events) { if (item.At > time) { break; } Apply(screen, item); }
            return screen.Snapshot();
        }
        /// <summary>Reconstructs a completed chapter, stopping before the next marker in source event order.</summary>
        public CellBuffer ChapterFrame(int index) {
            if (index < 0) { throw new ArgumentOutOfRangeException(nameof(index)); }
            VtScreen screen = new VtScreen(Width, Height, false);
            int chapter = -1;
            foreach (CastEvent item in _events) {
                if (Marker(item)?.IsChapter == true && ++chapter > index) { return screen.Snapshot(); }
                Apply(screen, item);
            }
            if (chapter < index) { throw new ArgumentOutOfRangeException(nameof(index)); }
            return screen.Snapshot();
        }
        /// <summary>Chapter times in the source recording.</summary>
        public IReadOnlyList<RecordingMarker> Chapters {
            get {
                List<RecordingMarker> result = new List<RecordingMarker>();
                foreach (RecordingMarker marker in Markers) { if (marker.IsChapter) { result.Add(marker); } }
                return result.AsReadOnly();
            }
        }
        /// <summary>Chapters and export instructions in original event order and source time.</summary>
        public IReadOnlyList<RecordingMarker> Markers {
            get {
                List<RecordingMarker> result = new List<RecordingMarker>();
                foreach (CastEvent item in _events) { RecordingMarker? marker = Marker(item); if (marker != null) { result.Add(marker); } }
                return result.AsReadOnly();
            }
        }
        private static RecordingMarker? Marker(CastEvent item) => item.Kind == "m" ? new RecordingMarker(item.At, item.Data)
            : item.Kind == "cm" ? SessionMarkerData.Read(item.At, item.Data) : null;
        /// <summary>
        /// Reconstructs print-once terminal scrollback and the final main screen. When the recording ends while a full-screen
        /// program is open, its last screen follows.
        /// </summary>
        public CellBuffer Transcript() => Replay(true).TranscriptWithOpenScreen();
        private VtScreen Replay(bool keepScrollback = false) {
            VtScreen screen = new VtScreen(Width, Height, keepScrollback);
            foreach (CastEvent item in _events) { Apply(screen, item); }
            return screen;
        }
        private static void Apply(VtScreen screen, CastEvent item) {
            if (item.Kind == "o") { screen.Feed(item.Data); }
            else if (item.Kind == "r") { ParseSize(item.Data, out int width, out int height); screen.ResizeAroundCursor(width, height); }
        }
        /// <summary>
        /// The part of the recording selected by the trim options, as a recording of its own that starts at zero. It opens with
        /// the screen as it was at the start of the selection; output that had scrolled away by then is left out. Without trim
        /// options this recording is returned. Speed, pace and holds are not applied.
        /// </summary>
        /// <param name="options">TrimStart or TrimStartChapter, and TrimEnd or TrimEndChapter.</param>
        /// <returns>The selected part.</returns>
        public SessionRecording Trim(RecordingExportOptions options) {
            if (options == null) { throw new ArgumentNullException(nameof(options)); }
            bool ends = options.TrimEnd.HasValue || options.TrimEndChapter != null;
            if (!ends && !options.TrimStart.HasValue && options.TrimStartChapter == null) { return this; }
            Ready(options);
            List<RecordingMarker> markers = new List<RecordingMarker>(options.Markers);
            for (int i = 0; i < _events.Count; i++) {
                if (Marker(_events[i]) is RecordingMarker marker) { marker.SourceSequence = i; markers.Add(marker); }
            }
            RecordingRange range = RecordingTimeline.Range(options, markers, EndTime.TotalMilliseconds);
            TimeSpan from = RecordingTimeline.FromMilliseconds(range.From), until = RecordingTimeline.FromMilliseconds(range.Until);
            SessionRecording result = new SessionRecording { _header = _header, _recordedTheme = _recordedTheme, Width = Width, Height = Height, Title = Title, Mode = Mode };
            VtScreen screen = new VtScreen(Width, Height, false);
            int first = 0;
            while (first < _events.Count && (range.FromSequence.HasValue ? first < range.FromSequence.Value : _events[first].At < from)) { Apply(screen, _events[first++]); }
            if (first > 0) {
                if (screen.Width != Width || screen.Height != Height) {
                    result._events.Add(new CastEvent(0, "r", screen.Width.ToString(CultureInfo.InvariantCulture) + "x" + screen.Height.ToString(CultureInfo.InvariantCulture)));
                }
                AddOutput(result._events, screen.RestoreSequence());
            }
            for (int i = first; i < _events.Count; i++) {
                CastEvent item = _events[i];
                if (ends && (range.UntilSequence.HasValue ? i >= range.UntilSequence.Value : item.At >= until)) { break; }
                result._events.Add(new CastEvent((item.At - from).TotalSeconds, item.Kind, item.Data));
            }
            // Playback stays on the last screen until the selected end.
            if (ends) { result._events.Add(new CastEvent((until - from).TotalSeconds, "o", string.Empty)); }
            return result;
        }
        // A large colourful screen needs more output than one event may hold when the clip is read again.
        private static void AddOutput(List<CastEvent> events, string output) {
            const int limit = 64 * 1024;
            for (int start = 0; start < output.Length;) {
                int length = Math.Min(limit, output.Length - start);
                if (start + length < output.Length && char.IsHighSurrogate(output[start + length - 1])) { length--; }
                events.Add(new CastEvent(0, "o", output.Substring(start, length)));
                start += length;
            }
        }
        private TimeSpan EndTime => _events.Count > 0 ? _events[_events.Count - 1].At : TimeSpan.Zero;

        /// <summary>Renders an HTML player, animated SVG, v2 asciicast, or scrollback as plain text. Trim options apply to every format; pacing applies to the player and SVG.</summary>
        /// <param name="format">Html, Svg, Asciicast or Text.</param>
        /// <param name="options">Pacing, theme and player settings.</param>
        /// <returns>The rendered output.</returns>
        public RenderedOutput Render(OutputFormat format, RecordingExportOptions? options = null) => RenderedOutput.FromText(format, Text(format, options));

        /// <summary>Writes the recording to a file in the given format or the one its extension implies.</summary>
        /// <param name="path">The file.</param>
        /// <param name="format">The format, or null to infer it from the extension.</param>
        /// <param name="options">Pacing, theme and player settings.</param>
        public void Save(string path, OutputFormat? format = null, RecordingExportOptions? options = null) =>
            System.IO.File.WriteAllBytes(path ?? throw new ArgumentNullException(nameof(path)), Render(format ?? ConsoleExporter.FormatFor(path), options).ToBytes());

        /// <summary>The HTML player.</summary>
        /// <param name="options">Pacing, theme and player settings.</param>
        /// <returns>The HTML page.</returns>
        public string ToHtml(RecordingExportOptions? options = null) => Text(OutputFormat.Html, options);

        /// <summary>The animated SVG.</summary>
        /// <param name="options">Pacing, theme and player settings.</param>
        /// <returns>The SVG.</returns>
        public string ToSvg(RecordingExportOptions? options = null) => Text(OutputFormat.Svg, options);

        /// <summary>The terminal scrollback as plain text.</summary>
        /// <returns>The text.</returns>
        public string ToText() => Text(OutputFormat.Text, null);

        internal string Text(OutputFormat format, RecordingExportOptions? options = null) {
            if (format == OutputFormat.Asciicast || format == OutputFormat.Text) {
                SessionRecording selected = options == null ? this : Trim(options);
                return format == OutputFormat.Asciicast ? selected.ToAsciicast() : ConsoleExporter.ToText(selected.Transcript());
            }
            RecordingExportOptions effective = Ready(options);
            List<RecordedFrame> frames = Frames(effective);
            if (format == OutputFormat.Html) { return HtmlPlayerWriter.Write(frames, effective); }
            if (format == OutputFormat.Svg) { return AnimatedSvgWriter.Write(frames, effective); }
            throw new ArgumentOutOfRangeException(nameof(format));
        }
        /// <summary>The native player's data format, including chapter markers.</summary>
        /// <param name="options">Pacing, theme and player settings.</param>
        /// <returns>The player data (JSON).</returns>
        public string ToPlayerData(RecordingExportOptions? options = null) {
            RecordingExportOptions effective = Ready(options);
            return HtmlPlayerWriter.WriteData(Frames(effective), effective);
        }
        /// <summary>A static final-frame SVG with the same theme and cell geometry as the player.</summary>
        /// <param name="options">Theme, font and window frame.</param>
        /// <returns>The SVG.</returns>
        public string ToFinalSvg(ExportOptions? options = null) {
            CellBuffer frame = FinalFrame();
            ExportOptions effective = ResolveFrameOptions(options);
            effective.Title = effective.Title ?? Title;
            return ConsoleExporter.ToSvg(TrimRows(frame, UsedHeight(frame)), effective);
        }
        internal ExportOptions ResolveFrameOptions(ExportOptions? options) {
            ExportOptions effective = options?.Clone() ?? new ExportOptions();
            if (_recordedTheme != null && effective.Theme == ExportTheme.Auto && effective.DarkTheme == null && effective.LightTheme == null) {
                effective.Theme = _recordedTheme.Appearance.Background == Styling.ThemeBackground.Light ? ExportTheme.Light : ExportTheme.Dark;
                effective.DarkTheme = effective.LightTheme = _recordedTheme;
            }
            if (effective.Theme == ExportTheme.Auto && effective.DarkTheme == null && effective.LightTheme == null) { effective.Theme = ExportTheme.Dark; }
            return effective;
        }

        /// <summary>Returns an interoperable v2 cast without input events.</summary>
        public string ToAsciicast() {
            StringBuilder output = new StringBuilder(_header).Append('\n');
            foreach (CastEvent item in _events) { output.Append('[').Append(SessionCastWriter.Seconds(item.Time)).Append(',').Append(SessionCastWriter.Json(item.Kind)).Append(',').Append(SessionCastWriter.Json(item.Data)).Append("]\n"); }
            return output.ToString();
        }
        private RecordingExportOptions Ready(RecordingExportOptions? options) {
            RecordingExportOptions source = options ?? new RecordingExportOptions();
            RecordingExportOptions result = source.Clone();
            result.Title = source.Title ?? Title;
            if (_recordedTheme != null && result.CustomTheme == null && result.Theme == ExportTheme.Auto) {
                result.CustomTheme = _recordedTheme;
                result.Theme = _recordedTheme.Appearance.Background == Styling.ThemeBackground.Light ? ExportTheme.Light : ExportTheme.Dark;
            }
            if (result.MaxFrames < 2) { throw new ArgumentOutOfRangeException(nameof(options), "Session playback needs at least two frames."); }
            int width = Width, height = Height;
            foreach (CastEvent item in _events) { if (item.Kind == "r") { ParseSize(item.Data, out int w, out int h); width = Math.Max(width, w); height = Math.Max(height, h); } }
            Dimensions(width, height);
            result.Width = width; result.Height = height;
            result.ToFrameOptions();
            foreach (RecordingMarker marker in Markers) { result.Markers.Add(marker); }
            return result;
        }
        private List<RecordedFrame> Frames(RecordingExportOptions options, bool trimEmptyRows = true) {
            VtScreen screen = new VtScreen(Width, Height, false);
            List<RecordingSourceFrame> samples = new List<RecordingSourceFrame>();
            List<RecordingMarker> capturedMarkers = new List<RecordingMarker>();
            TimeSpan eventTime = TimeSpan.Zero;
            long sequence = 0;
            // The chapters' arrival order is enough to validate the range; exact replay positions replace it below.
            int castMarkerCount = Markers.Count;
            for (int i = 0; i < castMarkerCount; i++) { options.Markers[options.Markers.Count - castMarkerCount + i].SourceSequence = i; }
            RecordingRange range = RecordingTimeline.Range(options, new List<RecordingMarker>(options.Markers), EndTime.TotalMilliseconds);
            TimeSpan from = RecordingTimeline.FromMilliseconds(range.From), until = RecordingTimeline.FromMilliseconds(range.Until);
            // Only the selected time is sampled. Earlier output is replayed to reach the first screen, later output is not needed.
            void ApplyEvent(CastEvent item) {
                eventTime = item.At;
                RecordingMarker? marker = Marker(item);
                if (marker != null) {
                    marker.SourceSequence = ++sequence;
                    capturedMarkers.Add(marker);
                    if (item.At >= from && item.At <= until) {
                        marker.Snapshot = Pad(screen.Snapshot(), options.Width, options.Height);
                        AddFrame(samples, marker.Snapshot, item.At, sequence);
                    }
                }
                if (item.At <= until) { Apply(screen, item); }
            }
            int completedCount = CountSynchronizedFrames(from, until, out int startedCount);
            int completedBudget = Math.Min(completedCount, options.MaxFrames - 2);
            int regularBudget = options.MaxFrames - completedBudget;
            double interval = Math.Max(1.0 / options.FramesPerSecond, (range.Until - range.From) / 1000 / (regularBudget - 1));
            int eventIndex = 0, completedIndex = 0, startedIndex = 0;
            CellBuffer? opening = null;
            screen.SynchronizedFrameStarted = () => {
                if (++startedIndex == startedCount) { opening = Pad(screen.Snapshot(), options.Width, options.Height); }
            };
            screen.SynchronizedFrameCompleted = () => {
                if (eventTime < from) { return; }
                int previous = completedIndex++;
                // Retain an evenly distributed, bounded set of completed logical redraws.
                if (completedBudget > 0 && (long)completedIndex * completedBudget / completedCount > (long)previous * completedBudget / completedCount) {
                    AddFrame(samples, Pad(screen.Snapshot(), options.Width, options.Height), eventTime, ++sequence, completed: true);
                }
            };
            while (eventIndex < _events.Count && _events[eventIndex].At < from) { ApplyEvent(_events[eventIndex++]); }
            double? lastChange = null;
            foreach (CastEvent item in _events) { if (item.At < until && Marker(item) == null) { lastChange = item.At.TotalMilliseconds; } }
            foreach (double milliseconds in RecordingTimeline.SampleTimes(range, interval * 1000, regularBudget, options, lastChange)) {
                TimeSpan at = RecordingTimeline.FromMilliseconds(milliseconds);
                while (eventIndex < _events.Count && _events[eventIndex].At <= at) { ApplyEvent(_events[eventIndex++]); }
                if (!screen.SynchronizedOutput) { AddFrame(samples, Pad(screen.Snapshot(), options.Width, options.Height), at, ++sequence); }
                // A clip that starts while a redraw is being painted opens with the screen that is still visible.
                else if (at == from && samples.Count == 0 && opening != null) { AddFrame(samples, opening, at, ++sequence); }
            }
            while (eventIndex < _events.Count) { ApplyEvent(_events[eventIndex++]); }
            AddFrame(samples, Pad(screen.Snapshot(), options.Width, options.Height), until, ++sequence);
            for (int i = 0; i < samples.Count - 1; i++) { samples[i].Duration = samples[i + 1].Time - samples[i].Time; }
            samples[samples.Count - 1].Duration = until - samples[samples.Count - 1].Time;
            // Replace cast markers with copies carrying the exact screen at their arrival.
            for (int i = 0; i < castMarkerCount; i++) { options.Markers.RemoveAt(options.Markers.Count - 1); }
            foreach (RecordingMarker marker in capturedMarkers) { options.Markers.Add(marker); }
            List<RecordedFrame> frames = RecordingTimeline.Apply(samples, options);
            if (trimEmptyRows) {
                int usedHeight = 1;
                foreach (RecordedFrame frame in frames) { usedHeight = Math.Max(usedHeight, UsedHeight(frame.Frame)); }
                options.Height = usedHeight;
                for (int i = 0; i < frames.Count; i++) {
                    RecordedFrame frame = frames[i];
                    frames[i] = new RecordedFrame(TrimRows(frame.Frame, usedHeight), frame.Start) { Duration = frame.Duration, ExplicitHold = frame.ExplicitHold };
                }
            }
            return frames;
        }
        // Count without retaining snapshots, so a large input cannot bypass the frame budget.
        private int CountSynchronizedFrames(TimeSpan from, TimeSpan until, out int started) {
            int count = 0, before = 0;
            TimeSpan at = TimeSpan.Zero;
            VtScreen screen = new VtScreen(Width, Height, false);
            // A recording shown from its beginning has no earlier screen to open with.
            screen.SynchronizedFrameStarted = () => { if (from > TimeSpan.Zero && at <= from) { before++; } };
            screen.SynchronizedFrameCompleted = () => { if (at >= from) { count++; } };
            foreach (CastEvent item in _events) {
                if (item.At > until) { break; }
                at = item.At;
                Apply(screen, item);
            }
            started = before;
            return count;
        }
        // Only export geometry is trimmed. The raw cast and terminal replay retain their recorded size and wrapping.
        private static int UsedHeight(CellBuffer frame) {
            return ConsoleExporter.MeasureContentRows(frame);
        }
        private static CellBuffer TrimRows(CellBuffer frame, int height) {
            if (frame.Height == height) { return frame; }
            CellBuffer trimmed = new CellBuffer(frame.Width, height);
            trimmed.Blit(frame, 0, 0, frame.Width, height, 0, 0);
            return trimmed;
        }
        private static void AddFrame(List<RecordingSourceFrame> frames, CellBuffer buffer, TimeSpan time, long sequence, bool completed = false) {
            if (frames.Count > 0 && RecordingFrames.Same(frames[frames.Count - 1].Frame, buffer)) { return; }
            if (frames.Count > 0 && frames[frames.Count - 1].Time == time && !frames[frames.Count - 1].Synchronized && !completed) { frames.RemoveAt(frames.Count - 1); }
            frames.Add(new RecordingSourceFrame(buffer, time) { Synchronized = completed, Sequence = sequence });
        }
        /// <summary>Replays sampled screens. Set trimEmptyRows to false to retain the complete terminal canvas.</summary>
        public List<RecordedFrame> CaptureFrames(RecordingExportOptions? options = null, bool trimEmptyRows = true) => Frames(Ready(options), trimEmptyRows);
        private static CellBuffer Pad(CellBuffer source, int width, int height) {
            CellBuffer frame = new CellBuffer(width, height);
            for (int y = 0; y < source.Height; y++) { for (int x = 0; x < source.Width; x++) { Cell cell = source[x, y]; if (!cell.IsContinuation) { frame.Set(x, y, cell.Glyph ?? " ", cell.Style, Math.Max(1, (int)cell.Width)); } } }
            return frame;
        }
        private sealed class CastEvent {
            public CastEvent(double time, string kind, string data) { Time = time; At = RecordingTimeline.FromMilliseconds(time * 1000); Kind = kind; Data = data; }
            public double Time { get; } public TimeSpan At { get; } public string Kind { get; } public string Data { get; }
        }
    }
}
