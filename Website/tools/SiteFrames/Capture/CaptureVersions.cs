using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;

namespace SiteFrames.Capture {
    /// <summary>
    /// Which ConsoleMonster release each committed capture was made with: <c>captures/versions.json</c> maps a capture to the
    /// module manifest's version at capture time (the latest release; work since then is on top of it). The capture command
    /// writes the entries for the files it produced. The render reports captures made before the current release, and fails
    /// on them when <c>SITEFRAMES_REQUIRE_CURRENT_CAPTURES=1</c> (the release capture refresh), so the site never keeps showing
    /// what an older release drew. A capture without an entry always fails: nothing says what made it.
    /// </summary>
    internal static class CaptureVersions {
        private static string ManifestPath(Site site) => Path.Combine(site.Captures, "versions.json");

        private static readonly string[] Extensions = { ".ansi", ".cast", ".txt" };

        /// <summary>Records the current release for the files a capture run produced.</summary>
        public static void Record(Site site, IEnumerable<string> produced) {
            // A capture fixture without the module manifest (the comparison tests) has no release to record.
            if (!File.Exists(Path.Combine(site.Repository, "Module", "ConsoleMonster.psd1"))) { return; }
            string version = SiteFacts.Version(site);
            using (Mutex mutex = new Mutex(false, @"Local\cmsite-capture-versions")) {
                try { mutex.WaitOne(); } catch (AbandonedMutexException) { }
                try {
                    SortedDictionary<string, string> entries = Read(site);
                    foreach (string file in produced) {
                        entries[Key(site, file)] = version;
                    }
                    Write(site, entries);
                } finally {
                    mutex.ReleaseMutex();
                }
            }
        }

        public static SortedDictionary<string, string> Read(Site site) {
            SortedDictionary<string, string> entries = new SortedDictionary<string, string>(StringComparer.Ordinal);
            string path = ManifestPath(site);
            if (!File.Exists(path)) { return entries; }
            foreach (KeyValuePair<string, JsonNode?> entry in JsonNode.Parse(File.ReadAllText(path))!["captures"]!.AsObject()) {
                entries[entry.Key] = entry.Value!.GetValue<string>();
            }
            return entries;
        }

        private static void Write(Site site, SortedDictionary<string, string> entries) {
            JsonObject captures = new JsonObject();
            foreach (KeyValuePair<string, string> entry in entries) { captures[entry.Key] = entry.Value; }
            string path = ManifestPath(site);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temporary, new JsonObject {
                ["about"] = "The ConsoleMonster release (Module/ConsoleMonster.psd1) each capture was made with; written by SiteFrames capture.",
                ["captures"] = captures
            }.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n") + "\n", new System.Text.UTF8Encoding(false));
            File.Move(temporary, path, true);
        }

        private static string Key(Site site, string capture) => Path.GetRelativePath(site.Captures, Path.GetFullPath(capture)).Replace('\\', '/');

        /// <summary>Every committed capture file.</summary>
        public static IEnumerable<string> Files(Site site) => Directory.EnumerateFiles(site.Captures, "*.*", SearchOption.AllDirectories)
            .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Select(f => Key(site, f))
            .OrderBy(f => f, StringComparer.Ordinal);

        /// <summary>Whether this machine produces the capture (platform-tagged files and Windows PowerShell 5.1 come from their own platform).</summary>
        private static bool ProducedHere(string key) {
            string? tag = CapturePlatforms.Tag(key);
            if (tag != null) { return tag == CaptureRun.Platform; }
            return !CapturePlatforms.IsWindowsOnly(key) || OperatingSystem.IsWindows();
        }

        public static void Check(Site site) {
            Version current = System.Version.Parse(SiteFacts.Version(site));
            SortedDictionary<string, string> entries = Read(site);
            bool strict = Environment.GetEnvironmentVariable("SITEFRAMES_REQUIRE_CURRENT_CAPTURES") == "1";
            List<string> missing = new List<string>();
            List<string> stale = new List<string>();
            HashSet<string> present = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in Files(site)) {
                present.Add(key);
                if (!entries.TryGetValue(key, out string? made)) { missing.Add(key); continue; }
                if (System.Version.Parse(made) < current) { stale.Add(key + " (" + made + ")"); }
            }
            foreach (string key in missing) {
                Console.Error.WriteLine("capture versions: " + key + " has no entry in captures/versions.json, so the release that made it is unknown; capture it again.");
            }
            Program.Failures += missing.Count;
            foreach (string key in entries.Keys.Where(k => !present.Contains(k))) {
                Console.Error.WriteLine("capture versions: captures/versions.json lists " + key + ", which no longer exists; capture its area again or remove the entry.");
                Program.Failures++;
            }

            // Stale captures are a report on an ordinary render (a release does not break the site) and a failure for the
            // release refresh, which must replace every capture this platform produces.
            string reports = Path.Combine(site.Website, "_reports");
            Directory.CreateDirectory(reports);
            JsonArray list = new JsonArray(stale.Select(s => (JsonNode)s).ToArray());
            File.WriteAllText(Path.Combine(reports, "stale-captures.json"), new JsonObject { ["release"] = current.ToString(), ["stale"] = list }.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            if (stale.Count > 0) {
                Console.WriteLine(stale.Count + " of " + present.Count + " captures were made before ConsoleMonster " + current + " (listed in _reports/stale-captures.json); run Website/build/Update-SiteCaptures.ps1.");
            }
            // Captures the capture command does not make yet (captures/manual.json) are reported, never required.
            HashSet<string> manual = new HashSet<string>(StringComparer.Ordinal);
            string manualPath = Path.Combine(site.Captures, "manual.json");
            if (File.Exists(manualPath)) {
                foreach (KeyValuePair<string, JsonNode?> entry in JsonNode.Parse(File.ReadAllText(manualPath))!["captures"]!.AsObject()) { manual.Add(entry.Key); }
            }
            if (strict) {
                List<string> required = stale.Select(s => s.Substring(0, s.IndexOf(' '))).Where(k => ProducedHere(k) && !manual.Contains(k))
                    .Select(k => k + " (" + entries[k] + ")").ToList();
                foreach (string key in required) { Console.Error.WriteLine("capture versions: " + key + " was made before ConsoleMonster " + current + "."); }
                Program.Failures += required.Count;
            }
        }
    }
}
