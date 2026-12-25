using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Xml;
using ConsoleMonster.Canvas;
using SiteFrames.Capture;
using SiteFrames.Vt;

namespace SiteFrames.Pages {
    /// <summary>
    /// The PowerShell page and the PowerShell figures in the guides: scripts under <c>Website/examples/powershell/</c> run on
    /// Windows PowerShell 5.1 and PowerShell 7, including the built-in Format cmdlets they replace, and the cmdlet list
    /// from the module's help.
    /// </summary>
    internal static class PowerShellPage {
        public const int Width = 100;

        /// <summary>The width of the narrow variant, a console too small for the table.</summary>
        public const int NarrowWidth = 56;

        /// <summary>The console width a capture variant ran at.</summary>
        public static int RunWidth(string variant) => variant == "narrow" ? NarrowWidth : Width;

        /// <summary>A capture: the script, a variant name, the environment and the hosts it runs on.</summary>
        private sealed class Run {
            public Run(string id, string variant, Dictionary<string, string?> environment, PowerShellHost[] hosts, int width = Width) {
                Id = id;
                Variant = variant;
                Environment = environment;
                Hosts = hosts;
                RunWidth = width;
            }

            public string Id { get; }
            public string Variant { get; }
            public Dictionary<string, string?> Environment { get; }
            public PowerShellHost[] Hosts { get; }
            public int RunWidth { get; }
            // Typed at a real prompt, so Enable-ConsoleFormatting's automatic output routing draws the result.
            public bool InteractiveSession { get; set; }
            // Uses Windows-only commands (Get-Acl); other producers keep the committed Windows captures.
            public bool WindowsOnly { get; set; }
            // Capture-only fixture definitions, kept off the typed prompt and included in the source stamp.
            public string? SetupFile { get; set; }
        }

        private static IEnumerable<Run> Runs() {
            foreach (string id in new[] { "format-table", "format-consoletable", "format-list", "format-consolelist", "format-consoletree", "markup", "write-consoletext", "job" }) {
                yield return new Run(id, "rich", PowerShellRunner.Environment("dark"), PowerShellHost.All);
            }
            Dictionary<string, string?> plain = PowerShellRunner.Environment("dark", mode: "plain");
            yield return new Run("format-consoletable", "plain", plain, new[] { PowerShellHost.Core });
            Dictionary<string, string?> noColor = PowerShellRunner.Environment("dark");
            noColor["CONSOLEMONSTER_COLOR"] = null;
            noColor["NO_COLOR"] = "1";
            yield return new Run("format-consoletable", "nocolor", noColor, new[] { PowerShellHost.Core });
            Dictionary<string, string?> ascii = PowerShellRunner.Environment("dark", "16", "ascii");
            yield return new Run("format-consoletable", "16-ascii", ascii, new[] { PowerShellHost.Desktop });
            yield return new Run("format-consoletable", "narrow", PowerShellRunner.Environment("dark"), new[] { PowerShellHost.Core }, NarrowWidth);
            // Export-ConsoleFrame returns a document instead of drawing; the console shows that text as it is.
            yield return new Run("export-markdown", "rich", PowerShellRunner.Environment("dark"), new[] { PowerShellHost.Core });
            yield return new Run("relative-dates", "rich", PowerShellRunner.Environment("dark"), new[] { PowerShellHost.Core });
            yield return new Run("files", "rich", PowerShellRunner.Environment("dark"), new[] { PowerShellHost.Core });
            // Native stream colours before and after -Feature Streams, on both hosts and in both themes.
            yield return new Run("streams", "rich", PowerShellRunner.Environment("dark"), PowerShellHost.All);
            yield return new Run("streams", "light", PowerShellRunner.Environment("light"), PowerShellHost.All);
            // Compare-Object before and after Enable-ConsoleFormatting, on both hosts.
            yield return new Run("compare-object", "rich", PowerShellRunner.Environment("dark"), PowerShellHost.All) { InteractiveSession = true };
            // Everyday views for commands typed at the prompt (Select-String, Get-Acl, certificates, Group/Measure, TimeSpan).
            yield return new Run("everyday-commands", "rich", PowerShellRunner.Environment("dark"), PowerShellHost.All) { InteractiveSession = true, WindowsOnly = true, SetupFile = "EverydayWindows.ps1" };
            yield return new Run("everyday-commands", "light", PowerShellRunner.Environment("light"), PowerShellHost.All) { InteractiveSession = true, WindowsOnly = true, SetupFile = "EverydayWindows.ps1" };
            // The same commands before and after Enable-ConsoleFormatting, in one session: the pairs that open the page.
            yield return new Run("everyday-before-after", "rich", PowerShellRunner.Environment("dark"), new[] { PowerShellHost.Core }) { InteractiveSession = true };
            // A command whose result was not kept, then the same objects from Get-ConsoleLastOutput.
            yield return new Run("last-output", "rich", PowerShellRunner.Environment("dark"), new[] { PowerShellHost.Core }) { InteractiveSession = true };
            // Summary lines under default views and a recursive listing as one tree, typed at the prompt.
            // The script replaces a "release" folder under TEMP (macOS and Linux use /tmp). On Windows that is a folder of the
            // capture's own, with one fixed path on every host, so the producing machine's temp path stays out of the capture,
            // the source stamp is the same everywhere, and the script never replaces another program's folder.
            Dictionary<string, string?> summaries = PowerShellRunner.Environment("dark");
            summaries["TEMP"] = @"C:\Temp\ConsoleMonster";
            summaries["TMP"] = @"C:\Temp\ConsoleMonster";
            if (CapturePlatforms.Capturing && OperatingSystem.IsWindows()) { Directory.CreateDirectory(@"C:\Temp\ConsoleMonster"); }
            yield return new Run("everyday-summaries", "rich", summaries, new[] { PowerShellHost.Core }) { InteractiveSession = true };
            // Administration commands (path lists, drives, the OS, updates, features, firewall rules, a web response and a hash).
            // Registry views and secret masking, on an invented key under HKCU that the script removes again.
            yield return new Run("everyday-registry", "rich", PowerShellRunner.Environment("dark"), new[] { PowerShellHost.Core }) { InteractiveSession = true, WindowsOnly = true };
            yield return new Run("everyday-admin", "rich", PowerShellRunner.Environment("dark"), new[] { PowerShellHost.Core }) { InteractiveSession = true, SetupFile = "EverydayAdmin.ps1" };
            // Another module's command before and after registering a view with a summary.
            yield return new Run("restyle-commands", "rich", PowerShellRunner.Environment("dark"), new[] { PowerShellHost.Core }) { InteractiveSession = true };
        }

        private static string Path_(Site site, Run run, PowerShellHost host) => CapturePath(site, run.Id, run.Variant, host);

        /// <summary>The raw capture of a script run: captures/powershell/&lt;id&gt;.&lt;variant&gt;.&lt;host&gt;.ansi.</summary>
        public static string CapturePath(Site site, string id, string variant, PowerShellHost host) => CapturePlatforms.PathFor(site, Path.Combine(site.Captures, "powershell", id + "." + variant + "." + host.Id + ".ansi"));

        /// <summary>A capture as a frame, as the page shows it: from its first line with text, cropped.</summary>
        public static CellBuffer? CaptureFrame(Site site, string id, string variant, PowerShellHost host, int width = Width) {
            string path = CapturePath(site, id, variant, host);
            return File.Exists(path) ? Site.Crop(TrimTop(Parity.Transcript(File.ReadAllBytes(path), width, 120))) : null;
        }

        private static string? Setup(Site site, Run run) => run.SetupFile == null ? null :
            Site.ReadText(Path.Combine(site.Tool, "Capture", "Assets", run.SetupFile));

        private static string Stamp(Site site, Run run, PowerShellHost host) {
            var inputs = new List<string> { host.Id, run.RunWidth.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            if (Setup(site, run) is string setup) { inputs.Add(setup); }
            return Stamps.Of(Twins.Script(site, "powershell", run.Id), run.Environment, inputs.ToArray());
        }

        /// <summary>The scripts named in SITEFRAMES_POWERSHELL (comma-separated ids). Only those are captured, and the other captures stay as they are; none means every script.</summary>
        internal static string[] Selected() {
            string[] wanted = (Environment.GetEnvironmentVariable("SITEFRAMES_POWERSHELL") ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string[] unknown = wanted.Except(Runs().Select(run => run.Id), StringComparer.OrdinalIgnoreCase).ToArray();
            if (unknown.Length > 0) { throw new InvalidOperationException("SITEFRAMES_POWERSHELL names no such script: " + string.Join(", ", unknown) + "."); }
            return wanted;
        }

        public static void Capture(Site site) {
            string[] wanted = Selected();
            foreach (Run run in Runs()) {
                if (wanted.Length > 0 && !wanted.Contains(run.Id, StringComparer.OrdinalIgnoreCase)) { continue; }
                if (run.WindowsOnly && !OperatingSystem.IsWindows()) {
                    Console.WriteLine("skipped " + run.Id + "." + run.Variant + ": Windows-only commands; the committed Windows captures stay.");
                    continue;
                }
                foreach (PowerShellHost host in run.Hosts.Where(host => host.CanCapture)) {
                    List<OutputChunk> chunks = PowerShellRunner.Run(site, host, Twins.Script(site, "powershell", run.Id), run.RunWidth, 120, run.Environment,
                        session: run.InteractiveSession, interactiveSession: run.InteractiveSession, setup: Setup(site, run));
                    string path = Path_(site, run, host);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllBytes(path, PowerShellRunner.Bytes(chunks));
                    Stamps.Write(site, path, Stamp(site, run, host));
                    CaptureRun.Record(path, run.RunWidth, 120, run.Environment["CONSOLEMONSTER_THEME"]);
                    Console.WriteLine("captured " + Path.GetRelativePath(site.Website, path));
                }
            }
        }

        public static void Render(Site site, JsonObject hosts) {
            JsonObject examples = new JsonObject();
            List<string> problems = new List<string>();
            foreach (Run run in Runs()) {
                JsonObject? example = examples[run.Id] as JsonObject;
                if (example == null) {
                    (string shortForm, string full) = SourceSnippets.Program(Site.ReadText(Twins.Script(site, "powershell", run.Id)));
                    example = new JsonObject { ["script"] = shortForm, ["scriptFull"] = WidgetsPage.Longer((shortForm, full)) };
                }
                examples[run.Id] = example;
                JsonObject variant = new JsonObject();
                foreach (PowerShellHost host in run.Hosts) {
                    string path = Path_(site, run, host);
                    if (!File.Exists(path)) {
                        problems.Add("missing capture " + Path.GetFileName(path) + "; run the capture command.");
                        continue;
                    }
                    string? stale = Stamps.Check(site, path, Stamp(site, run, host), "powershell");
                    if (stale != null) {
                        problems.Add(stale);
                    }
                    CellBuffer transcript = TrimTop(Parity.Transcript(File.ReadAllBytes(path), run.RunWidth, 120));
                    CellBuffer frame = Site.Crop(run.InteractiveSession ? TrimSessionEnd(transcript) : transcript);
                    variant[host.Id] = new JsonObject {
                        ["host"] = (host == PowerShellHost.Core ? "PowerShell " : "Windows PowerShell ") + hosts[host.Id]?.GetValue<string>(),
                        ["frame"] = site.Frame(frame, null)
                    };
                }
                example[run.Variant] = variant;
            }
            site.WriteJson(site.Data("powershell"), new JsonObject {
                ["examples"] = examples,
                ["families"] = Families(site)
            });
            WidgetsPage.Report(problems, "powershell");
        }

        // Built-in formatting starts with an empty line; the page frames start at the first line with text.
        private static CellBuffer TrimTop(CellBuffer frame) {
            int first = 0;
            while (first < frame.Height - 1 && frame.GetRowText(first).Trim().Length == 0) {
                first++;
            }
            if (first == 0) {
                return frame;
            }
            CellBuffer trimmed = new CellBuffer(frame.Width, frame.Height - first);
            trimmed.Blit(frame, 0, first, frame.Width, frame.Height - first, 0, 0);
            return trimmed;
        }

        // A typed session ends with its idle prompt and the typed exit; the page frame ends with the last output.
        private static CellBuffer TrimSessionEnd(CellBuffer frame) {
            int height = frame.Height;
            while (height > 1) {
                string row = frame.GetRowText(height - 1).Trim();
                if (row.Length != 0 && row != "PS>" && row != "PS> exit") { break; }
                height--;
            }
            if (height == frame.Height) { return frame; }
            CellBuffer trimmed = new CellBuffer(frame.Width, height);
            trimmed.Blit(frame, 0, 0, frame.Width, height, 0, 0);
            return trimmed;
        }

        // The cmdlets grouped by verb, with the synopsis from the module's MAML help.
        private static JsonArray Families(Site site) {
            XmlDocument help = new XmlDocument();
            help.Load(Path.Combine(site.Repository, "Module", "en-US", "ConsoleMonster-help.xml"));
            XmlNamespaceManager ns = new XmlNamespaceManager(help.NameTable);
            ns.AddNamespace("command", "http://schemas.microsoft.com/maml/dev/command/2004/10");
            ns.AddNamespace("maml", "http://schemas.microsoft.com/maml/2004/10");
            SortedDictionary<string, List<(string Name, string Synopsis)>> verbs = new SortedDictionary<string, List<(string, string)>>(StringComparer.Ordinal);
            foreach (XmlNode command in help.SelectNodes("//command:command", ns)!) {
                string name = command.SelectSingleNode("command:details/command:name", ns)?.InnerText.Trim() ?? string.Empty;
                string synopsis = command.SelectSingleNode("command:details/maml:description/maml:para", ns)?.InnerText.Trim() ?? string.Empty;
                string verb = name.Split('-')[0];
                if (!verbs.TryGetValue(verb, out List<(string, string)>? list)) {
                    list = new List<(string, string)>();
                    verbs[verb] = list;
                }
                list.Add((name, synopsis));
            }
            string[] order = { "Write", "Format", "New", "Start", "Update", "Read", "Show", "Export", "Invoke" };
            JsonArray families = new JsonArray();
            foreach (string verb in order.Concat(verbs.Keys.Where(v => !order.Contains(v)))) {
                if (!verbs.TryGetValue(verb, out List<(string Name, string Synopsis)>? list)) {
                    continue;
                }
                JsonArray items = new JsonArray();
                foreach ((string name, string synopsis) in list.OrderBy(c => c.Name, StringComparer.Ordinal)) {
                    items.Add(new JsonObject { ["name"] = name, ["synopsis"] = synopsis, ["url"] = "/powershell/commands/" + name.ToLowerInvariant() + "/" });
                }
                families.Add(new JsonObject { ["verb"] = verb, ["count"] = list.Count, ["commands"] = items });
            }
            return families;
        }
    }
}
