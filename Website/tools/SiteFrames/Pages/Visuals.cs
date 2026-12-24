using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using ConsoleMonster.Examples.Showcases;
using SiteFrames.Frames;

namespace SiteFrames.Pages {
    /// <summary>Navigation thumbnails: a miniature of real output for each destination, in the dark and light themes.</summary>
    internal static class Visuals {
        private const int Rows = 20;
        private const int Columns = 64;

        public static void Render(Site site) {
            string folder = site.Static("site/nav");
            Site.Clean(folder);
            JsonObject nav = new JsonObject();
            Dictionary<string, Func<ITheme, CellBuffer?>> items = new Dictionary<string, Func<ITheme, CellBuffer?>> {
                ["widgets"] = theme => Site.Render(WidgetGallery.Build(), 70, ColorDepth.TrueColor, GlyphTier.Full, theme),
                ["tables"] = theme => TablesPage.Run(site, "dns", 80, theme),
                ["live"] = theme => LivePage.FrameAt(site, "assessment", 1.0),
                ["runs"] = theme => DocCards.Frame("parallel"),
                ["interactive"] = theme => InteractivePage.Thumbnail(site, theme),
                ["diagrams"] = theme => DiagramLadderFigures.Frame(site, 4, theme),
                // The presets preview fills the thumbnail; a single prompt is two rows, which a card stretches into bars.
                ["prompt"] = theme => DocCards.Frame("prompt-presets")
                    ?? Capture.CSharpRunner.Run(Path.Combine(site.Website, "examples", "docs", "shell-prompt.cs"), 80, ColorDepth.TrueColor, GlyphTier.Full, theme),
                ["cmon"] = theme => DocCards.Frame("cmon-files"),
                ["powershell"] = theme => HomePage.Run(site, 80, theme),
                ["docs"] = theme => Site.Render(Profile(), 80, ColorDepth.TrueColor, GlyphTier.Full, theme),
                ["guides"] = theme => Site.Render(Migration(), 80, ColorDepth.TrueColor, GlyphTier.Full, theme),
                ["api"] = theme => Site.Render(Namespaces(), 80, ColorDepth.TrueColor, GlyphTier.Full, theme),
                ["commands"] = theme => Site.Render(Commands(site), 80, ColorDepth.TrueColor, GlyphTier.Full, theme),
                ["benchmarks"] = theme => StressFrame(site)
            };
            GalleryPage.Demo[] demos = GalleryPage.Read(site);
            GalleryPage.Demo featured = demos.FirstOrDefault(demo => demo.Metadata["featured"]?.GetValue<bool>() ?? false) ?? demos.First();
            items["demos"] = theme => GalleryPage.CapturedPoster(site, featured);
            foreach (GalleryPage.Demo demo in demos) {
                items["demos/" + demo.Slug] = theme => GalleryPage.CapturedPoster(site, demo);
            }
            foreach (KeyValuePair<string, Func<ITheme, CellBuffer?>> item in items) {
                bool gallery = item.Key == "demos" || item.Key.StartsWith("demos/", StringComparison.Ordinal);
                bool wide = item.Key == "live" || item.Key == "runs" || item.Key == "benchmarks" || item.Key == "interactive" || item.Key == "diagrams" || item.Key == "cmon" || gallery;
                JsonObject entry = new JsonObject { ["w"] = 96, ["h"] = 60 };
                foreach ((Screen screen, ITheme theme) in new[] { (Screen.Dark, (ITheme)Theme.Dark), (Screen.Light, Theme.Light) }) {
                    CellBuffer? frame = item.Value(theme);
                    if (frame == null) {
                        continue;
                    }
                    // Recorded runs and captures exist in the dark theme only; the light thumbnail shows the same frame.
                    Screen shown = item.Key == "benchmarks" || item.Key == "live" || item.Key == "runs" || item.Key == "prompt" || item.Key == "cmon" || gallery ? Screen.Dark : screen;
                    int rows = wide ? Math.Min(frame.Height, 36) : Rows;
                    int columns = wide ? (int)Math.Round(rows * 3.2) : Columns;
                    string svg = FrameMinimap.Svg(frame, ColorDepth.TrueColor, shown, columns, rows);
                    string file = item.Key + "-" + screen.Name + ".svg";
                    site.Write(Path.Combine(folder, file), svg);
                    entry[screen.Name] = "/site/nav/" + file;
                }
                nav[item.Key] = entry;
            }
            WidgetsPage.Report(MissingThumbnails(site, nav), "navigation");
            site.WriteJson(site.Data("visuals"), new JsonObject { ["nav"] = nav, ["cards"] = DocCards.Render(site) });
        }

        /// <summary>Header menu items (site.json, menu "main") without a miniature: their place in the menu would be an empty box.</summary>
        internal static List<string> MissingThumbnails(Site site, JsonObject nav) {
            JsonNode config = JsonNode.Parse(File.ReadAllText(Path.Combine(site.Website, "site.json")))!;
            JsonNode menu = config["Navigation"]!["Menus"]!.AsArray().Single(m => m!["Name"]!.GetValue<string>() == "main")!;
            return menu["Items"]!.AsArray().SelectMany(group => group!["Items"]!.AsArray()).Select(item => item!["Id"]!.GetValue<string>())
                .Where(id => nav[id]?["dark"] == null)
                .Select(id => "site.json menu item \"" + id + "\" has no miniature; add one to Visuals.Render.").ToList();
        }

        // The last live frame of the recorded stress test.
        private static CellBuffer? StressFrame(Site site) {
            string path = Capture.CapturePlatforms.PathFor(site, Path.Combine(site.Captures, "live", "stress.cast"));
            if (!File.Exists(path)) {
                return null;
            }
            List<Replay.TimedFrame> frames = Replay.Replays.FromCast(File.ReadAllText(path), 3, true, out _, out _, out _);
            return frames.Count > 0 ? frames[frames.Count - 1].Frame : null;
        }
        private static IWidget Profile() {
            return new Panel(new KeyValueList()
                .Add("Colour", "24-bit [muted](CONSOLEMONSTER_COLOR)[/]")
                .Add("Glyphs", "Full [muted](console font)[/]")
                .Add("Mode", "Interactive")
                .Add("Theme", "dark [muted](auto)[/]")
                .Add("Culture", "en-US")
                .Add("Size", "120 × 36"), "[bold]Terminal profile[/]");
        }

        private static IWidget Migration() {
            return new Rows(
                new Rule("[bold]Write-Color[/] [muted]→[/] [bold]Write-ConsoleText[/]"),
                TextBlock.FromMarkup("[muted]-Text[/]  [accent]-Text[/]   [muted]-Color[/]  [accent]-Color[/]"),
                TextBlock.FromMarkup("[muted]-LogFile[/]  [accent]-LogFile[/]  [pass]√ same encoding[/]"),
                new Rule("[bold]Spectre.Console[/] [muted]→[/] [bold]markup[/]"),
                TextBlock.FromMarkup("[[bold red]] [bold red]text[/] [[/]]  [pass]√ unchanged[/]"));
        }

        private static IWidget Namespaces() {
            Tree tree = new Tree("[bold]ConsoleMonster[/]");
            IEnumerable<string> names = typeof(ConsoleMonster.Terminal).Assembly.GetExportedTypes()
                .Select(t => t.Namespace ?? string.Empty)
                .Where(n => n.StartsWith("ConsoleMonster.", StringComparison.Ordinal))
                .Distinct()
                .OrderBy(n => n, StringComparer.Ordinal);
            foreach (string name in names) {
                int count = typeof(ConsoleMonster.Terminal).Assembly.GetExportedTypes().Count(t => t.Namespace == name);
                tree.Add(name.Substring("ConsoleMonster.".Length), null, count + " types");
            }
            return tree;
        }

        private static IWidget Commands(Site site) {
            string manifest = File.ReadAllText(Path.Combine(site.Repository, "Module", "ConsoleMonster.psd1"));
            Match list = Regex.Match(manifest, @"CmdletsToExport\s*=\s*@\(([^)]*)\)");
            Dictionary<string, int> verbs = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(list.Groups[1].Value, "'([A-Za-z]+)-[^']+'")) {
                verbs[m.Groups[1].Value] = verbs.TryGetValue(m.Groups[1].Value, out int n) ? n + 1 : 1;
            }
            BarChart chart = new BarChart { Role = ThemeToken.Series3 };
            foreach (KeyValuePair<string, int> verb in verbs.OrderByDescending(v => v.Value).ThenBy(v => v.Key, StringComparer.Ordinal)) {
                chart.Add(verb.Key + "-Console*", verb.Value);
            }
            return chart;
        }

    }
}
