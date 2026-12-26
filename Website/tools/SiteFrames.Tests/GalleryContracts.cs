using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Text.Json.Nodes;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Export;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Live;
using ConsoleMonster.Output;
using ConsoleMonster.Styling;
using SiteFrames.Capture;
using SiteFrames.Pages;
using Xunit;

namespace SiteFrames.Tests {
    /// <summary>Exercises the published single-file gallery programs through their actual app and capture paths.</summary>
    [Collection("Interactive process defaults")]
    public sealed class GalleryContracts : IDisposable {
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;
        private readonly CultureInfo? _defaultCulture = CultureInfo.DefaultThreadCurrentCulture;
        private readonly CultureInfo? _defaultUICulture = CultureInfo.DefaultThreadCurrentUICulture;

        // The programs format numbers with the current culture, and render runs them under the site's en-US culture; the
        // collection runs alone, so the process defaults (for the programs' own threads) can be pinned for each test.
        public GalleryContracts() => UseCulture(Site.Culture, Site.Culture, Site.Culture, Site.Culture);

        public void Dispose() => UseCulture(_culture, _uiCulture, _defaultCulture, _defaultUICulture);

        private static void UseCulture(CultureInfo culture, CultureInfo uiCulture, CultureInfo? defaultCulture, CultureInfo? defaultUICulture) {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
            CultureInfo.DefaultThreadCurrentCulture = defaultCulture;
            CultureInfo.DefaultThreadCurrentUICulture = defaultUICulture;
        }

        private static Site Repository() {
            DirectoryInfo? root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "ConsoleMonster.sln"))) root = root.Parent;
            return new Site(Path.Combine(root!.FullName, "Website"));
        }

        // Authoring gate: this catches later changes to complete static demo cells/styles in each supported theme;
        // component tests cannot observe whole-program composition, and references run the real public programs.
        [Theory]
        [InlineData("Dark")]
        [InlineData("Light")]
        [InlineData("ColorBlindSafe")]
        public void StaticGalleryMatchesReviewedCellsAndStyles(string theme) => GalleryReferences.Verify(Repository(), theme);

        [Theory]
        [InlineData("assessment")]
        [InlineData("stress")]
        [InlineData("build-steps")]
        [InlineData("log-tail")]
        [InlineData("worker-progress")]
        [InlineData("process-monitor")]
        [InlineData("pipeline")]
        [InlineData("setup")]
        [InlineData("prompt-tour")]
        public void CancellingAnOrdinaryDemoDuringItsPauseExitsCleanly(string slug) {
            GalleryPage.Demo demo = GalleryPage.Read(Repository()).Single(d => d.Slug == slug);
            var profile = CSharpRunner.Profile(demo.Width, demo.Height, ColorDepth.TrueColor, GlyphTier.Full);
            string? keys = slug == "setup" ? demo.Metadata["capture"]!["states"]!.AsArray().Last()!["keys"]!.GetValue<string>()
                : demo.Metadata["capture"]!["runKeys"]?.GetValue<string>();
            var target = new RecordingTarget(profile, keys);
            if (target.Input is ScriptedInput input) input.RealTime = true;
            Thread producer = Thread.CurrentThread;
            using var finished = new ManualResetEventSlim();
            bool cancelled = false;
            var cancellation = new Thread(() => {
                var timeout = System.Diagnostics.Stopwatch.StartNew();
                while (!finished.IsSet && timeout.Elapsed < TimeSpan.FromSeconds(20)) {
                    LiveSession? current = LiveSession.Current;
                    if (current != null && target.CheckpointCount > 0 && (producer.ThreadState & ThreadState.WaitSleepJoin) != 0) {
                        cancelled = true;
                        current.Cancel();
                        return;
                    }
                    finished.Wait(1);
                }
            }) { IsBackground = true };
            Assert.Null(LiveSession.Current);
            cancellation.Start();
            try {
                CSharpRunner.Execute(demo.CSharp, profile, Theme.Dark, new InteractiveOptions {
                    Target = target, Input = target.Input, Capture = target.Screens,
                    Mode = target.Input == null ? InteractionMode.None : InteractionMode.Rich
                }, recording: target);
            } finally {
                finished.Set();
                Assert.True(cancellation.Join(TimeSpan.FromSeconds(5)), "Cancellation worker did not finish.");
            }
            Assert.True(cancelled, "The demo never reached a cancellable pause.");
            Assert.Null(LiveSession.Current);
            Assert.False(ConsoleInput.IsAcquired);
            if (slug == "setup") Assert.DoesNotContain("Toolbox Agent installed", target.Text);
        }

        [Theory]
        [InlineData(120, 0, "portal.example.test", "TRUSTED")]
        [InlineData(120, 1, "legacy.example.test", "UNTRUSTED")]
        [InlineData(48, 0, "portal.example.test", "TRUSTED")]
        [InlineData(48, 1, "legacy.example.test", "UNTRUSTED")]
        public void TlsScenariosRetainTheirVerdictAndEvidence(int width, int step, string host, string verdict) {
            GalleryPage.Demo demo = GalleryPage.Read(Repository()).Single(d => d.Slug == "tls-verdict");
            var profile = CSharpRunner.Profile(width, 140, ColorDepth.TrueColor, GlyphTier.Full);
            var target = CSharpRunner.Execute(demo.CSharp, profile, Theme.Dark, null,
                new[] { step == 0 ? "Healthy" : "ExpiredIntermediate" });
            string text = target.Text;
            Assert.Contains(host, text);
            Assert.Contains((step == 0 ? "✓ " : "✗ ") + verdict, text);
            Assert.Matches(@"Exit\s+" + step + " · 184 ms", text);
            Assert.DoesNotContain("(simulated)", text);
            Assert.Contains("[05/05]", text);
            if (step == 1) {
                Assert.Contains("expired intermediate", text);
                Assert.Matches(@"\[05/05\] – [^\r\n]*skipped", text);
                Assert.DoesNotContain("date failed", text);
                Assert.Contains("2026-09-30", text);
                Assert.Contains("Renew the intermediate", text);
            }
        }

        [Fact]
        public void GalleryKeepsProgramsWithoutAdvertisingUnavailableTemplateChoices() {
            JsonArray demos = JsonNode.Parse(File.ReadAllText(Repository().Data("gallery")))!["demos"]!.AsArray();
            JsonNode help = demos.Single(demo => demo!["slug"]!.GetValue<string>() == "help-sections")!;
            // The template ships help-sections since 2.2.0, so its page offers both C# styles.
            Assert.Equal("dotnet new consolemonster --demo help-sections", help["run"]!["csharp"]!.GetValue<string>());
            Assert.Equal("dotnet new consolemonster --demo help-sections --DemoStyle Fluent", help["run"]!["csharpFluent"]!.GetValue<string>());
            Assert.Contains("Splitter", help["source"]!["csharp"]!["text"]!.GetValue<string>());
            Assert.Contains("Splitter", help["source"]!["csharpFluent"]!["text"]!.GetValue<string>());
            JsonNode stress = demos.Single(demo => demo!["slug"]!.GetValue<string>() == "stress")!;
            Assert.Equal("dotnet new consolemonster --demo stress", stress["run"]!["csharp"]!.GetValue<string>());
        }

        [Fact]
        public void PublishedDetailPagesMatchTheCatalogueMetadata() {
            Site site = Repository();
            GalleryPage.Demo[] demos = GalleryPage.Read(site);
            GalleryPage.ValidateDetailPages(site, demos);
            foreach (GalleryPage.Demo demo in demos) {
                string[] lines = File.ReadAllLines(Path.Combine(site.Website, "content", "pages", "demos", demo.Slug + ".md"));
                Assert.Equal(8, lines.Length);
                Assert.Equal("title: " + demo.Title, lines[1]);
                Assert.Equal(demo.Metadata["pitch"]!.GetValue<string>(),
                    JsonNode.Parse(lines[2].Substring("description: ".Length))!.GetValue<string>());
                Assert.Equal("slug: demos/" + demo.Slug, lines[3]);
                Assert.Equal("layout: demo", lines[4]);
                Assert.Equal("demo: " + demo.Slug, lines[5]);
                Assert.Equal("meta.seo_title: " + demo.Title + " demo | ConsoleMonster", lines[6]);
            }
        }

        [Theory]
        [InlineData("missing")]
        [InlineData("orphaned")]
        [InlineData("stale")]
        public void DetailPageValidationRejectsBrokenCatalogueLinks(string failure) {
            string root = Path.Combine(Path.GetTempPath(), "cm-gallery-pages-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "Website"));
            File.WriteAllText(Path.Combine(root, "ConsoleMonster.sln"), string.Empty);
            try {
                Site site = new Site(Path.Combine(root, "Website"));
                GalleryPage.Demo demo = GalleryPage.Read(Repository()).First();
                demo.Metadata["pitch"] = "Read \"quoted values\" and \\paths without changing the description.";
                GalleryPage.Demo[] demos = new[] { demo };
                GalleryPage.WriteDetailPages(site, demos);
                string folder = Path.Combine(site.Website, "content", "pages", "demos");
                string page = Path.Combine(folder, demo.Slug + ".md");
                string description = File.ReadAllLines(page)[2].Substring("description: ".Length);
                Assert.Equal(demo.Metadata["pitch"]!.GetValue<string>(), JsonNode.Parse(description)!.GetValue<string>());
                if (failure == "missing") File.Delete(page);
                else if (failure == "orphaned") File.WriteAllText(Path.Combine(folder, "unknown-demo.md"), "---\nlayout: demo\n---\n");
                else File.AppendAllText(page, "outdated content\n");
                Assert.Throws<InvalidDataException>(() => GalleryPage.ValidateDetailPages(site, demos));
            } finally {
                Site.RemoveTemporary(root);
            }
        }

        [Fact]
        public void GallerySourcesAndDownloadsPreserveEveryCanonicalByte() {
            Site site = Repository();
            JsonArray entries = JsonNode.Parse(File.ReadAllText(site.Data("gallery")))!["demos"]!.AsArray();
            Assert.Equal(GalleryPage.Read(site).Length, entries.Count);
            Assert.InRange(entries.Count(entry => entry!["featured"]!.GetValue<bool>()), 2, 3);
            Assert.True(File.Exists(site.Static("site/nav/demos-dark.svg")));
            foreach (JsonNode entry in entries.Cast<JsonNode>()) {
                string slug = entry["id"]!.GetValue<string>();
                Assert.True(File.Exists(site.Static("site/nav/demos/" + slug + "-dark.svg")), slug);
                string tier = entry["tier"]!.GetValue<string>();
                Assert.Contains(tier, new[] { "starter", "showcase" });
                Assert.StartsWith("Use it when ", entry["useCase"]!.GetValue<string>());
                if (entry["featured"]!.GetValue<bool>()) Assert.Equal("showcase", tier);
                foreach (string language in new[] { "powershell", "csharp", "csharpFluent" }) {
                    JsonNode source = entry["source"]![language]!;
                    string file = language == "powershell" ? slug + ".ps1" : language == "csharpFluent" ? "Program.Fluent.cs" : "Program.cs";
                    string repo = "Website/examples/gallery/" + slug + "/" + file;
                    Assert.Equal(file, source["file"]!.GetValue<string>());
                    Assert.Equal(repo, source["repo"]!.GetValue<string>());
                    byte[] canonical = File.ReadAllBytes(Path.Combine(site.Website, "..", repo));
                    string text = source["text"]!.GetValue<string>();
                    Assert.False(text.StartsWith('\uFEFF'), slug);
                    Assert.Equal(File.ReadAllText(Path.Combine(site.Website, "..", repo)), text);
                    if (language == "powershell") Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, canonical.Take(3));
                    Assert.Equal(canonical, File.ReadAllBytes(site.Static("examples/gallery/" + slug + "/" + file)));
                    int lines = File.ReadAllLines(Path.Combine(site.Website, "..", repo)).Length;
                    Assert.Equal(lines, entry["lines"]![language]!.GetValue<int>());
                    Assert.InRange(lines, 1, tier == "showcase" ? 750 : 300);
                }
                if (entry["mode"]!.GetValue<string>() == "static") {
                    Assert.Null(entry["replay"]);
                } else {
                    JsonNode replay = entry["replay"]!;
                    string replayFile = site.Static(replay["url"]!.GetValue<string>().TrimStart('/'));
                    JsonNode player = JsonNode.Parse(File.ReadAllText(replayFile))!;
                    Assert.Equal(player["width"]!.GetValue<int>(), replay["w"]!.GetValue<int>());
                    Assert.Equal(player["height"]!.GetValue<int>(), replay["h"]!.GetValue<int>());
                    Assert.True(JsonNode.DeepEquals(entry["frame"], replay["poster"]));
                    Assert.InRange(replay["start"]!.GetValue<long>(), 0, player["duration"]!.GetValue<long>());
                }
            }
        }

        [Theory]
        [InlineData("live-filter", "\"sql\" Escape", "sql-02", "web-01")]
        [InlineData("fleet-filter", "\"missing\" Escape", "No matching hosts", "web-01")]
        [InlineData("task-menu", "Down Enter Escape", "12 jobs waiting", "CPU 24%")]
        [InlineData("setup-basic", "Tab Tab Tab Enter Enter Escape", "Ready to install", "Choose a writable folder")]
        [InlineData("config-editor", "Down Down End Left \"9\" Escape", "65535 or lower", "Ready:")]
        public void ScriptedKeysReachThePublishedAppsResult(string slug, string keys, string expected, string absent) {
            Site site = Repository();
            GalleryPage.Demo demo = GalleryPage.Read(site).Single(d => d.Slug == slug);
            ScreenCapture capture = new ScreenCapture(demo.Width, demo.Height);
            using ScriptedInput input = new ScriptedInput(keys) { Paced = true };
            var profile = CSharpRunner.Profile(demo.Width, demo.Height, ColorDepth.TrueColor, GlyphTier.Full);
            CSharpRunner.Execute(demo.CSharp, profile, Theme.Dark, new InteractiveOptions {
                Input = input, Capture = capture, Mode = InteractionMode.Rich, Profile = profile, Theme = Theme.Dark
            });
            Assert.NotNull(capture.LastFrame);
            string result = ConsoleExporter.ToText(capture.LastFrame!);
            Assert.Contains(expected, result, StringComparison.Ordinal);
            Assert.DoesNotContain(absent, result, StringComparison.Ordinal);
            Assert.True(capture.Frames.Count > 1);
        }

        [Theory]
        [InlineData("worker-progress", "Updates", "2,080")]
        [InlineData("build-steps", "Package", "complete")]
        [InlineData("log-tail", "Batch complete", "5 / 5")]
        [InlineData("patch-progress", "5 passed", "1 retry needed")]
        [InlineData("backup-runner", "4 passed", "1 recovered on retry")]
        [InlineData("process-monitor", "CPU 66%", "1,768 MiB")]
        public void LiveDriversFinishAndRetainTheirResult(string slug, string expected, string detail) {
            GalleryPage.Demo demo = GalleryPage.Read(Repository()).Single(d => d.Slug == slug);
            var profile = CSharpRunner.Profile(demo.Width, demo.Height, ColorDepth.TrueColor, GlyphTier.Full);
            var target = CSharpRunner.Execute(demo.CSharp, profile, Theme.Dark, null);
            string text = Parity.Describe(Parity.Transcript(System.Text.Encoding.UTF8.GetBytes(target.Output), demo.Width, demo.Height));
            Assert.Contains(expected, text, StringComparison.Ordinal);
            Assert.Contains(detail, text, StringComparison.Ordinal);
        }
    }
}
