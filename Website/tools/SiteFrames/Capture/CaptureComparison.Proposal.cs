using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiteFrames.Capture {
    internal static partial class CaptureComparison {
        /// <summary>
        /// Reduces a capture refresh to what a review is for. A capture stays only when it looks different both from the
        /// release it was made with and from the default branch: a change the default branch already has, or one that only
        /// the default branch made since, is no result of this refresh. Measured recordings stay when
        /// <paramref name="includeMeasurements"/> asks for them. Every other capture goes back to the release's file,
        /// together with its source stamp and the version that made it.
        /// </summary>
        internal static int ProposeChanges(string released, string current, string captures, string report, bool includeMeasurements) {
            VisibleComparison refreshed = CompareVisible(released, captures), missing = CompareVisible(current, captures);
            Dictionary<string, string> proposed = refreshed.Changed.Where(c => missing.Changed.ContainsKey(c.Key))
                .ToDictionary(c => c.Key, c => c.Value, StringComparer.Ordinal);
            if (includeMeasurements) {
                foreach (string file in refreshed.Measured.Intersect(missing.Measured)) { proposed[file] = "measurements"; }
            }
            KeepHostsTrue(released, captures, refreshed, proposed);
            string[] restored = refreshed.Changed.Keys.Concat(refreshed.Measured).Concat(refreshed.Invisible)
                .Where(f => !proposed.ContainsKey(f)).OrderBy(f => f, StringComparer.Ordinal).ToArray();
            foreach (string file in restored) {
                RestoreFile(released, captures, file);
            }
            RestoreCompanions(released, captures, proposed.Keys);
            // A capture with the same bytes needs no new version either: the release that made the file still describes it.
            string[] kept = CaptureNames(released).Union(CaptureNames(captures)).Union(restored).Where(f => !proposed.ContainsKey(f)).ToArray();
            RestoreEntries(released, captures, "versions.json", "captures", kept);
            RestoreEntries(released, captures, "sources.json", null, kept);
            // With nothing to propose the run's receipt goes back as well, so the refresh leaves no difference at all.
            if (proposed.Count == 0) { RestoreFile(released, captures, "run.json"); } else { RestoreHashes(captures, restored); }

            var list = new JsonArray();
            foreach (KeyValuePair<string, string> change in proposed.OrderBy(c => c.Key, StringComparer.Ordinal)) {
                list.Add(new JsonObject { ["file"] = change.Key, ["reason"] = change.Value });
            }
            WriteText(report, new JsonObject { ["proposed"] = list, ["restored"] = restored.Length });
            Console.WriteLine(proposed.Count + " captures to propose; " + restored.Length + " went back to the released files. Report: " + Path.GetFullPath(report));
            return 0;
        }

        // hosts.json holds one version per PowerShell host, and the site labels all of that host's captures with it. When the
        // version moved, either every capture of the host comes from this run or the host keeps its released version.
        private static void KeepHostsTrue(string released, string captures, VisibleComparison refreshed, Dictionary<string, string> proposed) {
            string path = Path.Combine(captures, "hosts.json"), original = Path.Combine(released, "hosts.json");
            if (!File.Exists(path) || !File.Exists(original)) { return; }
            JsonObject now = JsonNode.Parse(File.ReadAllText(path))!.AsObject(), kept = JsonNode.Parse(File.ReadAllText(original))!.AsObject();
            bool moved = false;
            foreach (string host in new[] { "ps5", "ps7" }) {
                string? version = now[host]?.GetValue<string>();
                if (version == null || version == kept[host]?.GetValue<string>()) { continue; }
                bool Labelled(string file) => Path.GetFileNameWithoutExtension(CapturePlatforms.LogicalName(file)).EndsWith("." + host, StringComparison.Ordinal);
                if (!proposed.Keys.Any(Labelled)) { continue; }
                JsonNode? run = JsonNode.Parse(File.ReadAllText(Path.Combine(captures, "run.json")));
                if (run?["allSetsCompleted"]?.GetValue<bool>() != true) {
                    throw new InvalidOperationException("The PowerShell version for " + host + " moved from " + kept[host] + " to " + version
                        + ", and this run made only some of its captures. Refresh every area.");
                }
                foreach (string file in refreshed.Changed.Keys.Concat(refreshed.Invisible).Where(Labelled)) { proposed.TryAdd(file, "made with PowerShell " + version); }
                kept[host] = version;
                foreach (KeyValuePair<string, JsonNode?> platform in now["platforms"]!.AsObject()) {
                    if (platform.Value![host] is JsonNode entry) {
                        if (kept["platforms"]![platform.Key] == null) { kept["platforms"]![platform.Key] = new JsonObject(); }
                        kept["platforms"]![platform.Key]![host] = entry.DeepClone();
                    }
                }
                moved = true;
            }
            if (moved) { WriteText(path, kept); } else { RestoreFile(released, captures, "hosts.json"); }
        }

        private static void RestoreEntries(string released, string captures, string manifest, string? property, IEnumerable<string> files) {
            string path = Path.Combine(captures, manifest), original = Path.Combine(released, manifest);
            if (!File.Exists(path) || !File.Exists(original)) { return; }
            JsonNode document = JsonNode.Parse(File.ReadAllText(path))!, before = JsonNode.Parse(File.ReadAllText(original))!;
            JsonObject entries = (property == null ? document : document[property]!).AsObject();
            JsonObject old = (property == null ? before : before[property]!).AsObject();
            foreach (string file in files) {
                if (old[file] is JsonNode entry) { entries[file] = entry.DeepClone(); } else { entries.Remove(file); }
            }
            KeyValuePair<string, JsonNode?>[] sorted = entries.OrderBy(e => e.Key, StringComparer.Ordinal).ToArray();
            entries.Clear();
            foreach (KeyValuePair<string, JsonNode?> entry in sorted) { entries[entry.Key] = entry.Value; }
            WriteText(path, document);
        }

        // What a capture leaves beside itself (the benchmark's machine description) follows the captures of its folder.
        private static void RestoreCompanions(string released, string captures, IEnumerable<string> proposed) {
            var folders = new HashSet<string>(proposed.Select(f => Path.GetDirectoryName(f)!.Replace(Path.DirectorySeparatorChar, '/')), StringComparer.Ordinal);
            string[] names = new[] { released, captures }.SelectMany(root => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(root, f))).Except(CaptureNames(released).Union(CaptureNames(captures)).Select(f => f.Replace('/', Path.DirectorySeparatorChar))).ToArray();
            foreach (string file in names.Where(f => Path.GetDirectoryName(f) is { Length: > 0 } folder && !folders.Contains(folder.Replace(Path.DirectorySeparatorChar, '/')))) {
                RestoreFile(released, captures, file);
            }
        }

        private static void RestoreFile(string released, string captures, string file) {
            string source = Path.Combine(released, file), target = Path.Combine(captures, file);
            if (!File.Exists(source)) { File.Delete(target); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
        }

        // The receipt lists what the run made; a restored file keeps its place there with the hash of the file that is kept.
        private static void RestoreHashes(string captures, IEnumerable<string> restored) {
            string path = Path.Combine(captures, "run.json");
            if (!File.Exists(path)) { return; }
            JsonNode document = JsonNode.Parse(File.ReadAllText(path))!;
            JsonObject files = document["files"]!.AsObject();
            foreach (string file in restored) {
                string target = Path.Combine(captures, file);
                if (!File.Exists(target)) { files.Remove(file); } else if (files[file] is JsonObject entry) { entry["sha256"] = CaptureRun.Hash(File.ReadAllBytes(target)); }
            }
            WriteText(path, document);
        }

        private static void WriteText(string path, JsonNode document) => File.WriteAllText(path,
            document.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Replace("\r\n", "\n") + "\n", new System.Text.UTF8Encoding(false));
    }
}
