using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SiteFrames {
    /// <summary>
    /// The numbers and requirements the site states about ConsoleMonster, read from the repository at render time:
    /// the released version and its pending changes (<c>Module/ConsoleMonster.psd1</c>, <c>CHANGELOG.MD</c>), the
    /// PowerShell editions, each package's target frameworks (its <c>.csproj</c>), the exported commands and the demo
    /// counts (<c>data/gallery.json</c>). <c>render</c> writes them to <c>data/facts.json</c>; pages show them through the
    /// <c>cm-fact</c> shortcode, and <see cref="SiteFactsCheck"/> fails the render when a page types one by hand.
    /// </summary>
    internal static class SiteFacts {
        private static readonly Regex ModuleVersion = new Regex(@"(?m)^\s*ModuleVersion\s*=\s*'(?<v>[^']+)'", RegexOptions.CultureInvariant);
        private static readonly Regex PowerShellVersion = new Regex(@"(?m)^\s*PowerShellVersion\s*=\s*'(?<v>[^']+)'", RegexOptions.CultureInvariant);
        private static readonly Regex Editions = new Regex(@"(?m)^\s*CompatiblePSEditions\s*=\s*@\((?<v>[^)]*)\)", RegexOptions.CultureInvariant);
        private static readonly Regex Cmdlets = new Regex(@"(?m)^\s*CmdletsToExport\s*=\s*@\((?<v>[^)]*)\)", RegexOptions.CultureInvariant);
        private static readonly Regex Quoted = new Regex(@"'([^']+)'", RegexOptions.CultureInvariant);
        private static readonly Regex Frameworks = new Regex(@"<TargetFrameworks?>(?<v>[^<]+)</TargetFrameworks?>", RegexOptions.CultureInvariant);

        /// <summary>The ConsoleMonster version in the module manifest: the latest release, since the release build writes it.</summary>
        public static string Version(Site site) => Match(ModuleVersion, Manifest(site), "ModuleVersion");

        private static string Manifest(Site site) => Site.ReadText(Path.Combine(site.Repository, "Module", "ConsoleMonster.psd1"));

        private static string Match(Regex pattern, string text, string what) {
            Match match = pattern.Match(text);
            if (!match.Success) { throw new InvalidDataException("Module/ConsoleMonster.psd1 has no " + what + "."); }
            return match.Groups["v"].Value.Trim();
        }

        /// <summary>A target framework moniker as the site names it (net472 is .NET Framework 4.7.2).</summary>
        public static string FrameworkName(string moniker) {
            moniker = moniker.Trim();
            Match standard = Regex.Match(moniker, @"^netstandard(?<v>\d+\.\d+)$");
            if (standard.Success) { return ".NET Standard " + standard.Groups["v"].Value; }
            Match framework = Regex.Match(moniker, @"^net(?<v>4\d{1,2})$");
            if (framework.Success) { return ".NET Framework " + string.Join(".", framework.Groups["v"].Value.ToCharArray()); }
            Match modern = Regex.Match(moniker, @"^net(?<v>\d+)\.0(-\w+)?$");
            if (modern.Success) { return ".NET " + modern.Groups["v"].Value; }
            throw new InvalidDataException("Unknown target framework '" + moniker + "'.");
        }

        /// <summary>The first PowerShell 7 release that runs a module built for these frameworks: .NET 10 is 7.6, .NET 11 is 7.7.</summary>
        public static string MinimumPowerShell(IEnumerable<string> monikers) {
            int[] runtimes = monikers.Select(m => Regex.Match(m, @"^net(?<v>\d+)\.0$")).Where(m => m.Success)
                .Select(m => int.Parse(m.Groups["v"].Value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            if (runtimes.Length == 0) { throw new InvalidDataException("ConsoleMonster.PowerShell targets no .NET version."); }
            return "7." + (runtimes.Min() - 4).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Names joined as a sentence: "a, b and c".</summary>
        public static string Sentence(IReadOnlyList<string> names) =>
            names.Count <= 1 ? string.Join(string.Empty, names) : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];

        /// <summary>Every project in the repository (packages, tests, tools) with the framework names it targets.</summary>
        public static SortedDictionary<string, List<string>> ProjectTargets(Site site) {
            SortedDictionary<string, List<string>> names = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, List<string>> project in ProjectMonikers(site)) { names[project.Key] = project.Value.Select(FrameworkName).ToList(); }
            return names;
        }

        /// <summary>Every project in the repository with its target framework monikers (net472, net10.0).</summary>
        public static SortedDictionary<string, List<string>> ProjectMonikers(Site site) {
            SortedDictionary<string, List<string>> projects = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (string project in Directory.EnumerateFiles(site.Repository, "*.csproj", SearchOption.AllDirectories)) {
                string relative = Path.GetRelativePath(site.Repository, project).Replace('\\', '/');
                // Website CI stages PowerForge in hidden directories or in the render-budget checkout.
                if (relative.StartsWith('.') || relative.StartsWith("_powerforge/", StringComparison.Ordinal)
                    || relative.StartsWith("Website/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal)
                    || relative.Contains("/obj/", StringComparison.Ordinal) || relative.StartsWith("Artefacts/", StringComparison.Ordinal)) {
                    continue;
                }
                Match match = Frameworks.Match(File.ReadAllText(project));
                if (!match.Success || match.Groups["v"].Value.Contains('$')) { continue; }
                projects[Path.GetFileNameWithoutExtension(project)] = match.Groups["v"].Value.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(m => m.Trim()).ToList();
            }
            return projects;
        }

        public static void Render(Site site) {
            string manifest = Manifest(site);
            string version = Version(site);
            string[] editions = Quoted.Matches(Match(Editions, manifest, "CompatiblePSEditions")).Select(m => m.Groups[1].Value).ToArray();
            string minimum = Match(PowerShellVersion, manifest, "PowerShellVersion");
            List<string> hosts = new List<string>();
            if (editions.Contains("Desktop")) { hosts.Add("Windows PowerShell " + minimum); }
            string core = MinimumPowerShell(ProjectMonikers(site)["ConsoleMonster.PowerShell"]);
            if (editions.Contains("Core")) { hosts.Add("PowerShell " + core + " or later"); }
            int commands = Quoted.Matches(Match(Cmdlets, manifest, "CmdletsToExport")).Count;

            JsonObject targets = new JsonObject();
            JsonObject monikers = new JsonObject();
            foreach (KeyValuePair<string, List<string>> project in ProjectTargets(site)) {
                if (project.Key.StartsWith("ConsoleMonster", StringComparison.Ordinal) && !project.Key.Contains("Tests", StringComparison.Ordinal)
                    && !project.Key.Contains("Example", StringComparison.Ordinal) && !project.Key.Contains("Benchmark", StringComparison.Ordinal)) {
                    targets[project.Key] = Sentence(project.Value);
                    monikers[project.Key] = string.Join(", ", ProjectMonikers(site)[project.Key]);
                }
            }

            JsonArray demos = JsonNode.Parse(File.ReadAllText(site.Data("gallery")))!["demos"]!.AsArray();
            int showcases = demos.Count(d => d!["tier"]?.GetValue<string>() == "showcase");
            Changelog.Release[] releases = Changelog.Read(site);
            Changelog.Release? pending = releases.FirstOrDefault(r => r.Unreleased);
            string template = TemplateVersion(site);

            site.WriteJson(site.Data("facts"), new JsonObject {
                ["generated"] = "SiteFrames render reads these from the repository; never edit them.",
                ["version"] = version,
                ["line"] = string.Join(".", version.Split('.').Take(2)),
                ["template"] = template,
                ["pending"] = pending != null && pending.Count > 0,
                ["powershell"] = new JsonObject {
                    ["minimum"] = minimum,
                    ["editions"] = string.Join(", ", editions),
                    ["text"] = Sentence(hosts),
                    ["short"] = editions.Contains("Desktop") && editions.Contains("Core") ? "PowerShell " + minimum + " and " + core + "+" : Sentence(hosts)
                },
                ["targets"] = targets,
                ["monikers"] = monikers,
                ["commands"] = commands,
                ["demos"] = demos.Count,
                ["showcases"] = showcases,
                ["starters"] = demos.Count - showcases
            });
            Changelog.Write(site, releases);
        }

        /// <summary>The default ConsoleMonster version of the dotnet new template.</summary>
        public static string TemplateVersion(Site site) {
            string path = Path.Combine(site.Repository, "Templates", "ConsoleMonster.Templates", "content", "ConsoleMonsterApp", ".template.config", "template.json");
            JsonNode template = JsonNode.Parse(File.ReadAllText(path))!;
            return template["symbols"]?["ConsoleMonsterVersion"]?["defaultValue"]?.GetValue<string>()
                ?? throw new InvalidDataException("template.json has no ConsoleMonsterVersion default.");
        }
    }
}
