using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using SiteFrames.Capture;
using SiteFrames.Pages;

namespace SiteFrames {
    /// <summary>
    /// The consolemonster.dev site tool.
    /// <list type="bullet">
    /// <item><c>render [Website]</c>: renders every frame, replay, thumbnail and page data file from the ConsoleMonster sources
    /// and the committed captures. Deterministic: rerun it after a renderer change and commit what changed.</item>
    /// <item><c>capture [Website]</c>: runs the PowerShell examples on Windows PowerShell 5.1 and PowerShell 7 and records the
    /// live showcases through SessionRecorder on Windows, macOS and Linux, and saves the VT streams under <c>Website/captures/</c>.</item>
    /// <item><c>visible-changes Before After [Report]</c>: lists the captures that look different after a refresh, leaving out
    /// encoding, timings and the declared live measurements.</item>
    /// <item><c>check-facts [Website]</c>: fails when a page types a version, count or framework list the repository knows
    /// (see <see cref="SiteFactsCheck"/>) and reports captures made before the current release (<see cref="CaptureVersions"/>).</item>
    /// <item><c>capture-fullscreen-preview [Website]</c>: exports and stamps the paced service-browser GIF from its committed recording.</item>
    /// <item><c>app-review [Website] [OutputDirectory]</c>: exports the live-filter application at both widths and themes.</item>
    /// <item><c>theme-files-review [Website] [OutputDirectory]</c>: exports the portable theme examples.</item>
    /// <item><c>native-styling Website Output</c>: captures real PSReadLine and native progress at both review widths and exports their cells and restoration evidence.</item>
    /// </list>
    /// </summary>
    public static class Program {
        internal static int Failures;

        public static int Main(string[] args) {
            // A capture worker inherits the already pinned child environment rather than the renderer's clean defaults.
            if (args.Length > 0 && args[0] == "capture-csharp-worker") { return CSharpRunner.RunCheckpointWorker(args); }
            if (args.Length > 0 && args[0] == "capture-csharp-printed-worker") { return CSharpRunner.RunPrintedWorker(args); }
            string command = args.Length > 0 ? args[0] : "render";
            string website = args.Length > 1 ? args[1] : Path.Combine("..", "..");
            string? only = args.Length > 2 ? args[2] : null;
            if (command == "render" && only != null) {
                Console.Error.WriteLine("Render regenerates all areas together because they share styles and thumbnails. Use: SiteFrames render [WebsiteRoot]");
                return 2;
            }
            CultureInfo culture = Site.Culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;
            // Frames must not depend on the build machine (or a CI runner): the variables ConsoleMonster reads are cleared and the label
            // language is pinned (some widgets read it from the process, not from the profile).
            foreach (System.Collections.DictionaryEntry variable in Environment.GetEnvironmentVariables()) {
                string name = (string)variable.Key;
                if (name.StartsWith("CONSOLEMONSTER_", StringComparison.OrdinalIgnoreCase) || name == "NO_COLOR" || name == "COLORFGBG" || name == "CI" || name == "GITHUB_ACTIONS" || name == "TF_BUILD" || name == "BUILD_BUILDID" || name == "JENKINS_URL" || name == "GITLAB_CI" || name == "TEAMCITY_VERSION") {
                    Environment.SetEnvironmentVariable(name, null);
                }
            }
            Environment.SetEnvironmentVariable("CONSOLEMONSTER_LANGUAGE", "en");
            Environment.SetEnvironmentVariable("CONSOLEMONSTER_CULTURE", "en-US");
            CapturePlatforms.Capturing = command == "capture";
            if (CapturePlatforms.Capturing) { CaptureRun.Reset(); }
            if (command == "verify-gridview") {
                return GridViewHostProof.Run(new Site(website), only ?? throw new ArgumentException("A proof output directory is required."));
            }
            if (command == "review-gridview") {
                return GridViewFigures.Review(new Site(website), only ?? throw new ArgumentException("A review output directory is required."));
            }
            switch (command) {
                case "compare-captures":
                    return CaptureComparison.Run(website, only ?? throw new ArgumentException("Pass both capture directories."), args.Length > 3 ? args[3] : null);
                case "visible-changes":
                    return CaptureComparison.VisibleChanges(website, only ?? throw new ArgumentException("Pass the capture directories before and after the refresh."), args.Length > 3 ? args[3] : null);
                case "propose-changes" when only != null && args.Length is 5 or 6:
                    return CaptureComparison.ProposeChanges(website, only, args[3], args[4], args.Length == 6 && args[5] == "--measurements");
                case "capture-fullscreen-preview":
                    FullScreenPreview.CaptureGif(new Site(website));
                    return 0;
                case "write-fluent" when only != null && args.Length == 4:
                    string source = Path.GetFullPath(Path.Combine(website, only));
                    string fluent = CSharpRunner.FluentSource(source);
                    CSharpRunner.Check(source, fluent);
                    File.WriteAllText(Path.GetFullPath(Path.Combine(website, args[3])), fluent);
                    return 0;
                case "positional" when only != null:
                    foreach (string file in args.Skip(2)) {
                        string full = Path.GetFullPath(Path.Combine(website, file));
                        string original = File.ReadAllText(full);
                        string readable = CSharpRunner.PositionalSource(full, original);
                        if (readable != original) { File.WriteAllText(full, readable, new System.Text.UTF8Encoding(File.ReadAllBytes(full) is [0xEF, 0xBB, 0xBF, ..])); Console.WriteLine("normalized " + file); }
                    }
                    return 0;
                case "layout" when only != null:
                    // Lays out maintained example sources like the generated fluent programs: SiteFrames layout Website examples/home/summary.cs ...
                    foreach (string file in args.Skip(2)) {
                        string full = Path.GetFullPath(Path.Combine(website, file));
                        string original = File.ReadAllText(full);
                        string laid = CSharpRunner.LayoutSource(full, original);
                        if (laid != original.Replace("\r\n", "\n")) { File.WriteAllText(full, laid, new System.Text.UTF8Encoding(File.ReadAllBytes(full) is [0xEF, 0xBB, 0xBF, ..])); Console.WriteLine("laid out " + file); }
                    }
                    return 0;
                case "verify-gallery-sources":
                    GalleryPage.CheckSources(new Site(website));
                    return 0;
                case "write-gallery-fluent":
                    GalleryPage.WriteFluentSources(new Site(website));
                    return 0;
                case "write-source-tabs":
                    var sourceSite = new Site(website);
                    ApiParityPage.Render(sourceSite);
                    var refreshed = SourceStyles.RefreshStoredSources(sourceSite);
                    Console.WriteLine($"Source tabs: {refreshed.Refreshed.Count} refreshed, {refreshed.Unmatched.Count} unmatched, {refreshed.Ambiguous.Count} ambiguous.");
                    foreach (string entry in refreshed.Unmatched) { Console.Error.WriteLine("Unmatched: " + entry); }
                    foreach (string entry in refreshed.Ambiguous) { Console.Error.WriteLine("Ambiguous: " + entry); }
                    return refreshed.Ambiguous.Count == 0 && refreshed.Unmatched.Count == 0 ? 0 : 1;
                case "gallery-reference-update":
                case "gallery-reference-verify":
                    foreach (string name in GalleryReferences.Themes) GalleryReferences.Verify(new Site(website), name, command == "gallery-reference-update");
                    return 0;
                case "gallery-contact-sheet":
                    Console.WriteLine(GalleryReferences.ContactSheet(new Site(website), only ?? throw new ArgumentException("Pass an output directory."), args.Length > 3 ? args[3] : "Dark"));
                    return 0;
                case "verify-gallery":
                    GalleryPage.Verify(new Site(website), only);
                    return 0;
                case "gallery-review":
                    GalleryPage.Render(new Site(website), only ?? throw new ArgumentException("Pass an output directory."));
                    return 0;
                case "review-error-shapes":
                    if (only == null) { throw new ArgumentException("Pass the review output directory as the third argument."); }
                    ErrorShapeReview.Run(new Site(website), only);
                    return 0;
                case "review-errors":
                    ErrorFigures.ExportReview(new Site(website), only ?? Path.Combine(Path.GetTempPath(), "consolemonster-errors-review"));
                    return 0;
                case "render":
                    return Render(new Site(website), only);
                case "check-facts":
                    // The hand-typed facts check alone, without rendering: what the render's last step runs.
                    SiteFactsCheck.Check(new Site(website));
                    CaptureVersions.Check(new Site(website));
                    return Failures == 0 ? 0 : 1;
                case "capture":
                    try { return CaptureAll(new Site(website), only); }
                    catch (Exception error) {
                        // Catch at the command boundary so CaptureAll's finally writes a partial producer receipt.
                        Console.Error.WriteLine(error);
                        return 1;
                    }
                case "theme-files-review" when !string.IsNullOrWhiteSpace(only):
                    return ThemeFilesPage.Review(new Site(website), only, args.Length > 3 && args[3] == "--powershell");
                case "app-review" when only != null:
                    return AppPage.Review(new Site(website), only);
                case "review-overview":
                    return OverviewFigures.Review(new Site(website), only ?? Path.Combine(Path.GetTempPath(), "consolemonster-overview"));
                case "readme":
                    return Readme.Sync(new Site(website));
                case "review-large-run":
                    if (only == null) { Console.Error.WriteLine("Pass an output directory: SiteFrames review-large-run [WebsiteRoot] [OutputDirectory]"); return 2; }
                    return LargeRunFigures.Review(new Site(website), only);
                case "review-run-board":
                    if (only == null) { Console.Error.WriteLine("Pass an output directory: SiteFrames review-run-board [WebsiteRoot] [OutputDirectory]"); return 2; }
                    return RunBoardFigures.Review(only);
                case "review-doc-programs":
                    return DocProgramFigures.Review(new Site(website));
                case "review-app-parts":
                    if (only == null) { Console.Error.WriteLine("Pass an output directory: SiteFrames review-app-parts [WebsiteRoot] [OutputDirectory]"); return 2; }
                    return AppPartFigures.Review(new Site(website), only);
                case "review-object":
                    if (only == null) {
                        Console.Error.WriteLine("Usage: SiteFrames review-object [WebsiteRoot] [ScratchOutputDirectory]");
                        return 2;
                    }
                    return ExplorerFigures.Review(new Site(website), only);
                case "review-chart":
                    if (only == null) {
                        Console.Error.WriteLine("Pass the review output directory as the third argument.");
                        return 2;
                    }
                    return ChartFigures.Review(new Site(website), only);
                case "review-text":
                    if (only == null) {
                        Console.Error.WriteLine("Pass an output directory: SiteFrames review-text [WebsiteRoot] [OutputDirectory]");
                        return 2;
                    }
                    return TextDiffFigures.Review(new Site(website), only);
                case "review-markdown":
                    return MarkdownFigures.Review(new Site(website), only ?? throw new ArgumentException("Pass the Markdown review output directory."));
                case "help-review":
                    return HelpFormattingPage.Review(new Site(website), only ?? throw new ArgumentException("Use: SiteFrames help-review [WebsiteRoot] [scratch]"), args.Length > 3 && args[3] == "--reuse-captures");
                case "help-proof":
                    return HelpFormattingPage.Verify(new Site(website), only ?? throw new ArgumentException("Use: SiteFrames help-proof [WebsiteRoot] [scratch]"));
                case "native-styling":
                    return NativeStylingReview.Run(new Site(website), only ?? throw new ArgumentException("Supply an output directory for native styling evidence."));
                case "native-styling-all":
                    return NativeStylingReview.Run(new Site(website), only ?? throw new ArgumentException("Supply an output directory for native styling evidence."), useAll: true);
                case "builtins":
                    if (only == null) { return 2; }
                    return BuiltInViews.Review(new Site(website), Path.GetFullPath(only));
                case "builtins-proof":
                    if (only == null) { return 2; }
                    return BuiltInViews.Verify(new Site(website), Path.GetFullPath(only));
                case "review-prompt":
                    return PromptFigures.Review(new Site(website), only ?? throw new ArgumentException("Pass the review output directory."));
                case "tails-review" when only != null:
                    return TailsPage.Review(new Site(website), only);
                default:
                    Console.Error.WriteLine("Usage: SiteFrames render|capture|check-facts|readme|review-chart|review-text|review-markdown|review-object|review-large-run|review-run-board|review-overview|review-doc-programs|review-app-parts|app-review|help-review|help-proof|review-errors|review-error-shapes|native-styling|native-styling-all|builtins|builtins-proof|verify-gridview|review-gridview|review-prompt|theme-files-review|tails-review [WebsiteRoot] [area|output]");
                    return 2;
            }
        }

        // Pages fetch frame bundles, replays, recordings and Prism components by fixed URLs at run time, which asset
        // hashing cannot rename. Their combined content hash goes into data/assets.json; the pages carry it and the scripts
        // add it to those URLs (?v=), so a browser never pairs a new page with an old cached replay or frame bundle.
        // Line endings are normalised so every checkout computes the same value.
        private static void WriteRuntimeVersion(Site site) {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create()) {
                List<string> files = new List<string>();
                foreach (string folder in new[] { "frames", "replays", "recordings", Path.Combine("assets", "prism") }) {
                    string root = site.Static(folder.Replace(Path.DirectorySeparatorChar, '/'));
                    if (Directory.Exists(root)) {
                        files.AddRange(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));
                    }
                }
                string staticRoot = site.Static(string.Empty);
                files.Sort((x, y) => string.CompareOrdinal(Path.GetRelativePath(staticRoot, x).Replace('\\', '/'), Path.GetRelativePath(staticRoot, y).Replace('\\', '/')));
                foreach (string file in files) {
                    byte[] name = System.Text.Encoding.UTF8.GetBytes(Path.GetRelativePath(staticRoot, file).Replace('\\', '/') + "\n");
                    sha.TransformBlock(name, 0, name.Length, null, 0);
                    byte[] content = File.ReadAllBytes(file);
                    string extension = Path.GetExtension(file).ToLowerInvariant();
                    if (extension == ".json" || extension == ".jsonl" || extension == ".js" || extension == ".css" || extension == ".txt") {
                        content = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(content).Replace("\r\n", "\n"));
                    }
                    sha.TransformBlock(content, 0, content.Length, null, 0);
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                string version = Convert.ToHexString(sha.Hash!).Substring(0, 12).ToLowerInvariant();
                site.WriteJson(site.Data("assets"), new JsonObject { ["runtime"] = version });
            }
        }
        private static bool Wants(string? only, string area) => only == null || string.Equals(only, area, StringComparison.OrdinalIgnoreCase);

        private static int CaptureAll(Site site, string? only) {
            bool complete = false;
            // A killed or interrupted run must never leave a previous invocation's successful receipt in place.
            CaptureRun.Write(site, complete: false, area: only);
            try {
                // Gallery fixtures emit their selected cells through the same terminal recorder as the native producers.
                if (only == "gallery") { int result = GalleryPage.Capture(site); complete = result == 0; return result; }
                PowerShellPage.CheckSelected();
                string hostsPath = Path.Combine(site.Captures, "hosts.json");
                JsonObject hosts = File.Exists(hostsPath) ? JsonNode.Parse(File.ReadAllText(hostsPath))!.AsObject() : new JsonObject();
                JsonObject platforms = hosts["platforms"]?.AsObject() ?? new JsonObject();
                if (hosts["platforms"] == null) { hosts["platforms"] = platforms; }
                JsonObject currentHost = new JsonObject();
                if (!OperatingSystem.IsWindows()) { Console.WriteLine("Skipping Windows PowerShell 5.1 (ps5): Windows only; committed ps5 captures remain subject to freshness and parity checks."); }
                foreach (PowerShellHost host in PowerShellHost.Available) {
                    string version = PowerShellRunner.Version(host);
                    // One version labels all of a host's captures, so a few scripts cannot move to another one alone.
                    if (Wants(only, "powershell") && PowerShellPage.Selected().Length > 0 && hosts[host.Id]?.GetValue<string>() is string made && made != version) {
                        throw new InvalidOperationException("The PowerShell captures were made with " + made + " and this is " + version + ". Capture every area again without SITEFRAMES_POWERSHELL, on Windows too for the Windows-only scripts.");
                    }
                    currentHost[host.Id] = version;
                    hosts[host.Id] = version;
                }
                platforms[CaptureRun.Platform] = currentHost;
                site.WriteJson(Path.Combine(site.Captures, "hosts.json"), hosts);
                if (Wants(only, "widgets")) {
                    WidgetsPage.Capture(site);
                }
                if (Wants(only, "live")) {
                    LivePage.Capture(site);
                }
                if (Wants(only, "home")) {
                    HomePage.Capture(site);
                }
                if (Wants(only, "powershell")) {
                    PowerShellPage.Capture(site);
                }
                if (Wants(only, "benchmarks")) {
                    BenchmarksPage.Capture(site);
                }
                if (Wants(only, "docs")) {
                    DocsPage.Capture(site);
                }
                if (Wants(only, "objects") || Wants(only, "docs")) {
                    ExplorerFigures.Capture(site);
                }
                if (Wants(only, "charts") || Wants(only, "docs")) {
                    ChartFigures.Capture(site);
                }
                if (Wants(only, "docs") || Wants(only, "text-diff")) {
                    TextDiffFigures.Capture(site);
                }
                if (Wants(only, "docs") || Wants(only, "object-drift")) { ObjectDriftFigures.Capture(site); }
                if (Wants(only, "docs") || Wants(only, "diagrams")) { DiagramLadderFigures.Capture(site); }
                if (Wants(only, "docs") || Wants(only, "markdown")) { MarkdownFigures.Capture(site); }
                if (Wants(only, "docs") || Wants(only, "app-parts")) { AppPartFigures.Capture(site); }
                if (Wants(only, "docs") || Wants(only, "headless")) { DocProgramFigures.Capture(site); }
                if (Wants(only, "docs") || Wants(only, "starter")) { StarterFigures.Capture(site); }
                if (Wants(only, "docs") || Wants(only, "powershell-docs")) { PowerShellDocFigures.Capture(site); }
                if (Wants(only, "interactive")) {
                    InteractivePage.Capture(site);
                }
                if (Wants(only, "demos")) {
                    DemosPage.Capture(site);
                }
                if (Wants(only, "help-formatting")) {
                    HelpFormattingPage.Capture(site);
                }
                if (Wants(only, "app")) { AppPage.Capture(site); }
                if (Wants(only, "tails")) {
                    TailsPage.Capture(site);
                }
                if (Wants(only, "gallery")) { GalleryPage.Capture(site); }
                complete = true;
                return 0;
            } finally { CaptureRun.Write(site, complete, only); }
        }

        private static int Render(Site site, string? only) {
            JsonObject hosts = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(site.Captures, "hosts.json")))!;
            ApiParityPage.Render(site);
            PublishedDocs.Render(site);
            Figures.Render(site);
            OverviewFigures.Render(site);
            CommandLineHelpFigures.Render(site);
            ChartFigures.Render(site);
            TextDiffFigures.Render(site);
            ObjectDriftFigures.Render(site);
            DiagramLadderFigures.Render(site);
            MarkdownFigures.Render(site);
            ImageFigures.Render(site);
            ThemeFilesPage.Render(site);
            ColourSchemeFigures.Render(site);
            MigrationFigures.Render(site);
            AppPage.Render(site, hosts);
            WidgetsPage.Render(site, hosts);
            LivePage.Render(site);
            DemosPage.Render(site);
            GalleryPage.Render(site);
            SessionRecordingPage.Render(site);
            ChromeStylesPage.Render(site);
            TablesPage.Render(site);
            InteractivePage.Render(site);
            PowerShellPage.Render(site, hosts);
            BenchmarksPage.Render(site, (JsonObject)JsonNode.Parse(File.ReadAllText(site.Data("live")))!);
            DocsPage.Render(site, (JsonObject)JsonNode.Parse(File.ReadAllText(site.Data("powershell")))!);
            HelpFormattingPage.Render(site);
            PromptFigures.Render(site);
            PowerShellDocFigures.Render(site);
            CiFigures.Render(site);
            CommandsFigures.Render(site);
            DumpFigures.Render(site);
            ExplorerFigures.Render(site);
            AppPartFigures.Render(site);
            DocProgramFigures.Render(site);
            StarterFigures.Render(site);
            LargeRunFigures.Render(site);
            RunBoardFigures.Render(site);
            HomePage.Render(site, hosts);
            TailsPage.Render(site);
            Visuals.Render(site);
            Previews.Render(site);
            SiteFacts.Render(site);
            Figures.Write(site);
            site.Write(site.Static("css/frames.css"), site.Styles.Css());
            // The replay player is the engine's own (ConsoleExporter.PlayerScript and PlayerStyles), copied on every render.
            const string generated = "Generated by Website/tools/SiteFrames render from ConsoleMonster's ConsoleExporter.{0}; do not edit. The source is ConsoleMonster/Export/Assets/{1}.";
            site.Write(site.Static("assets/player/player.js"), "/* " + string.Format(System.Globalization.CultureInfo.InvariantCulture, generated, "PlayerScript", "player.js") + " */\n" + ConsoleMonster.Export.ConsoleExporter.PlayerScript);
            site.Write(site.Static("assets/player/player.css"), "/* " + string.Format(System.Globalization.CultureInfo.InvariantCulture, generated, "PlayerStyles", "player.css") + " */\n" + ConsoleMonster.Export.ConsoleExporter.PlayerStyles);
            SiteImages.Render(site);
            WriteRuntimeVersion(site);
            CodeGuard.Check(site);
            FrameSources.Check(site);
            Readme.Check(site);
            SiteFactsCheck.Check(site);
            CaptureVersions.Check(site);
            string glyphs = string.Join("\n", site.Styles.Glyphs.Where(g => !string.IsNullOrWhiteSpace(g)));
            site.Write(Path.Combine(site.Tool, "glyphs.txt"), glyphs.Length == 0 ? string.Empty : glyphs + "\n");
            Console.WriteLine("Wrote " + site.Written.Count + " files.");
            if (Failures > 0) {
                Console.Error.WriteLine(Failures + " problem(s); see above.");
                return 1;
            }
            return 0;
        }
    }
}
