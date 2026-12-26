using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Interactive;
using ConsoleMonster.Output;
using ConsoleMonster.Styling;
using SiteFrames.Pages;

namespace SiteFrames.Capture {
    /// <summary>Drives ordinary programs using capture recipes kept outside the copyable source.</summary>
    internal static class GalleryFrames {
        internal static CellBuffer Run(GalleryPage.Demo demo, int step, bool fluent = false, ITheme? theme = null, int? width = null, int? height = null,
            ThemeDensity density = ThemeDensity.Comfortable, StatusMarkerStyle markers = StatusMarkerStyle.Symbols) {
            theme ??= Theme.Dark;
            JsonNode state = demo.Metadata["capture"]!["states"]![step]!;
            string? ready = state["ready"]?.GetValue<string>() ?? demo.Metadata["capture"]!["ready"]?.GetValue<string>();
            string? actionClock = demo.Metadata["capture"]!["actionClock"]?.GetValue<string>();
            if (actionClock != null && actionClock != "Frozen") { throw new InvalidDataException(demo.Slug + ": unsupported actionClock " + actionClock); }
            var profile = CSharpRunner.Profile(width ?? demo.Width, height ?? demo.Height, ColorDepth.TrueColor, GlyphTier.Full)
                .WithDensity(density).WithStatusMarkers(markers);
            var target = new RecordingTarget(profile, ready == null ? state["keys"]?.GetValue<string>() : string.Empty) {
                Theme = theme, SkipDelays = true,
                Checkpoints = state["checkpoint"] == null ? Array.Empty<int>() : new[] { state["checkpoint"]!.GetValue<int>() }
            };
            if (target.Input is ConsoleMonster.Input.ScriptedInput input) {
                input.RealTime = state["realTime"]?.GetValue<bool>() ?? false;
                if (ready != null) {
                    input.Append(state["startKeys"]?.GetValue<string>() ?? string.Empty);
                    input.WaitForOutput(target.Screens, ready, TimeSpan.FromSeconds(30));
                    input.Append(state["keys"]?.GetValue<string>() ?? string.Empty);
                }
            }
            string? previousStorage = Environment.GetEnvironmentVariable("CONSOLEMONSTER_STORAGE_ROOT");
            string storage = Path.Combine(Path.GetTempPath(), "cm-gallery-presets-" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable("CONSOLEMONSTER_STORAGE_ROOT", storage);
            try {
                CSharpRunner.Execute(fluent ? demo.CSharpFluent : demo.CSharp, profile, theme, new InteractiveOptions {
                    Target = target, Input = target.Input, Capture = target.Screens, Profile = profile, Theme = theme,
                    ActionClock = actionClock == "Frozen" ? new ConsoleMonster.Live.SimulatedClock().Read : null,
                    Mode = target.Input == null ? InteractionMode.None : InteractionMode.Rich
                }, arguments: state["arguments"]?.AsArray().Select(a => a!.GetValue<string>()).ToArray(), recording: target, allowIncompleteInput: state["incomplete"]?.GetValue<bool>() ?? false);
            } finally {
                Environment.SetEnvironmentVariable("CONSOLEMONSTER_STORAGE_ROOT", previousStorage);
                Site.RemoveTemporary(storage);
            }
            if (state["checkpoint"] is JsonNode checkpoint && target.CheckpointCount <= checkpoint.GetValue<int>()) {
                throw new InvalidDataException(demo.Slug + " never reached checkpoint " + checkpoint);
            }
            CellBuffer frame;
            if (state["contains"] is JsonNode contains) {
                string text = contains.GetValue<string>();
                var matches = target.Screens.Frames.Where(f => f.ToPlainText().Contains(text, StringComparison.Ordinal));
                frame = ((state["first"]?.GetValue<bool>() ?? false) ? matches.FirstOrDefault() : matches.LastOrDefault())
                    ?? throw new InvalidDataException(demo.Slug + " never reached '" + text + "'.");
            } else if (state["outputStart"] == null && target.Screens.LastFrame != null) {
                frame = target.Screens.LastFrame;
            } else {
                frame = target.Transcript();
                if (state["outputStart"] is JsonNode outputStart) {
                    string text = outputStart.GetValue<string>();
                    int[] starts = Enumerable.Range(0, frame.Height).Where(row => frame.GetRowText(row).Contains(text, StringComparison.Ordinal)).ToArray();
                    int occurrence = state["occurrence"]?.GetValue<int>() ?? starts.Length - 1;
                    if (occurrence < 0 || occurrence >= starts.Length) throw new InvalidDataException(demo.Slug + " never printed '" + text + "'.");
                    int start = starts[occurrence];
                    int rows = state["rows"]?.GetValue<int>() ?? frame.Height - start;
                    var selected = new CellBuffer(frame.Width, rows);
                    selected.Blit(frame, 0, start, frame.Width, rows, 0, 0);
                    frame = selected;
                }
            }
            if (frame.Width < profile.Width) {
                // An inline app leaves the terminal's last column free; the terminal around it is as wide as declared.
                var terminal = new CellBuffer(profile.Width, frame.Height);
                terminal.Blit(frame, 0, 0, frame.Width, frame.Height, 0, 0);
                frame = terminal;
            }
            return Parity.Trim(frame);
        }
    }
}
