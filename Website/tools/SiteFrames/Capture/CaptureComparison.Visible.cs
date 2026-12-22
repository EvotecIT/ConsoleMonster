using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ConsoleMonster.Canvas;
using SiteFrames.Frames;

namespace SiteFrames.Capture {
    internal static partial class CaptureComparison {
        /// <summary>
        /// Lists the captures a reader would see differently after a refresh, so a refresh that only moved bytes, timings or
        /// measured numbers proposes nothing. Unlike <see cref="Run"/> it compares two versions of the committed folder:
        /// live-measured captures always differ and are left out, and everything else is compared as decoded cells and styles.
        /// Where a scripted recording pauses, the paused screens decide: a repaint may catch typing one letter earlier or later.
        /// </summary>
        internal static int VisibleChanges(string before, string after, string? report = null) {
            VisibleComparison comparison = CompareVisible(before, after);
            var changed = new JsonArray();
            foreach (KeyValuePair<string, string> change in comparison.Changed) { changed.Add(new JsonObject { ["file"] = change.Key, ["reason"] = change.Value }); }
            string json = new JsonObject {
                ["changed"] = changed,
                ["measured"] = new JsonArray(comparison.Measured.Select(f => (JsonNode?)f).ToArray()),
                ["invisible"] = new JsonArray(comparison.Invisible.Select(f => (JsonNode?)f).ToArray())
            }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            if (report != null) { File.WriteAllText(report, json + "\n"); }
            Console.WriteLine(report == null ? json : comparison.Changed.Count + " captures look different; " + comparison.Measured.Count
                + " differ only as measurements and " + comparison.Invisible.Count + " only in encoding. Report: " + Path.GetFullPath(report));
            return 0;
        }

        /// <summary>The captures that differ: with what a reader sees differently, as measured recordings, or in bytes only.</summary>
        private sealed record VisibleComparison(SortedDictionary<string, string> Changed, List<string> Measured, List<string> Invisible);

        private static VisibleComparison CompareVisible(string before, string after) {
            Dictionary<string, CaptureClasses.LiveMeasured> classes = CaptureClasses.Read(after);
            var changed = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var measured = new List<string>();
            var invisible = new List<string>();
            foreach (string file in CaptureNames(before).Union(CaptureNames(after)).OrderBy(f => f, StringComparer.Ordinal)) {
                string left = Path.Combine(before, file), right = Path.Combine(after, file);
                if (!File.Exists(left) || !File.Exists(right)) {
                    changed[file] = File.Exists(right) ? "new capture" : "removed capture";
                    continue;
                }
                byte[] a = File.ReadAllBytes(left), b = File.ReadAllBytes(right);
                if (a.AsSpan().SequenceEqual(b)) { continue; }
                if (classes.ContainsKey(CapturePlatforms.LogicalName(file))) { measured.Add(file); continue; }
                string? reason = VisibleDifference(file, before, after, a, b);
                if (reason == null) { invisible.Add(file); } else { changed[file] = reason; }
            }
            return new VisibleComparison(changed, measured, invisible);
        }

        private static IEnumerable<string> CaptureNames(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f) is ".ansi" or ".cast" or ".txt")
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'));

        /// <summary>What a reader sees differently, or null. A capture that cannot be decoded counts as changed.</summary>
        private static string? VisibleDifference(string file, string before, string after, byte[] a, byte[] b) {
            try {
                string extension = Path.GetExtension(file);
                string x = new UTF8Encoding(false, true).GetString(a), y = new UTF8Encoding(false, true).GetString(b);
                // Receipts describe only the areas of one run; the other side still knows the geometry of a file it lists.
                JsonObject? old = Receipt(before, file) ?? Receipt(after, file), current = Receipt(after, file) ?? old;
                (int Width, int Height) sizeA = Geometry(x, extension, old), sizeB = Geometry(y, extension, current);
                if (sizeA != sizeB) { return "terminal size"; }
                if (extension == ".txt") {
                    Descriptions(x, sizeA.Width, sizeA.Height, out _, out string[] hashesA);
                    Descriptions(y, sizeB.Width, sizeB.Height, out _, out string[] hashesB);
                    return hashesA.SequenceEqual(hashesB) ? null : "screens";
                }
                List<CellBuffer> framesA = Shown(Frames(x, extension, sizeA.Width, sizeA.Height, out _, out _), old);
                List<CellBuffer> framesB = Shown(Frames(y, extension, sizeB.Width, sizeB.Height, out _, out _), current);
                if (extension == ".cast" && HeldFrames(x, sizeA.Width, sizeA.Height) is { Count: > 1 } heldA
                    && HeldFrames(y, sizeB.Width, sizeB.Height) is { Count: > 1 } heldB) {
                    framesA = Shown(heldA, old);
                    framesB = Shown(heldB, current);
                }
                if (framesA.Count != framesB.Count) { return "frames (" + framesA.Count + " / " + framesB.Count + ")"; }
                int frame = Enumerable.Range(0, framesA.Count).FirstOrDefault(i => !SameFrame(framesA[i], framesB[i]), -1);
                return frame < 0 ? null : "frame " + (frame + 1) + " of " + framesA.Count;
            } catch (Exception ex) when (InputError(ex)) { return "not comparable: " + ex.Message; }
        }

        /// <summary>The screens a recording on the logical timeline stays on for longer than one 50 ms step, and its last one.</summary>
        private static List<CellBuffer> HeldFrames(string text, int width, int height) {
            var held = new List<CellBuffer>();
            string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            if (JsonNode.Parse(lines[0])!["cm_timing"]?.GetValue<string>() != "logical-50ms-with-holds") { return held; }
            var screen = new ConsoleMonster.Sessions.VtScreen(width, height);
            double previous = 0;
            foreach (JsonArray entry in lines.Skip(1).Select(l => JsonNode.Parse(l)!.AsArray()).Where(e => e[1]!.GetValue<string>() == "o")) {
                double time = entry[0]!.GetValue<double>();
                if (time - previous > 0.075) { held.Add(screen.Snapshot()); }
                screen.Feed(entry[2]!.GetValue<string>());
                previous = time;
            }
            held.Add(screen.Snapshot());
            return held;
        }

        private static JsonObject? Receipt(string root, string file) {
            string path = Path.Combine(root, "run.json");
            return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path))!["files"]?[file]?.AsObject() : null;
        }

        private static (int Width, int Height) Geometry(string text, string extension, JsonObject? receipt) {
            JsonObject source = extension == ".cast" ? JsonNode.Parse(text.Substring(0, text.IndexOf('\n')))!.AsObject()
                : receipt ?? throw new InvalidDataException("No recorded terminal geometry.");
            return (source["width"]!.GetValue<int>(), source["height"]!.GetValue<int>());
        }

        private static List<CellBuffer> Shown(List<CellBuffer> frames, JsonObject? receipt) => receipt?["screen"]?.GetValue<string>() switch {
            "dark" => frames.Select(f => FrameDefaults.Resolve(f, Screen.Dark)).ToList(),
            "light" => frames.Select(f => FrameDefaults.Resolve(f, Screen.Light)).ToList(),
            _ => frames
        };
    }
}
