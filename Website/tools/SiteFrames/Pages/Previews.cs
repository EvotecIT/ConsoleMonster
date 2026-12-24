using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ConsoleMonster.Canvas;
using ConsoleMonster.Styling;
using SiteFrames.Capture;
using SiteFrames.Frames;

namespace SiteFrames.Pages {
    /// <summary>
    /// The frames on the cards of <c>/demos/</c> and the home page. A card is a few hundred pixels wide, so a 100-column frame
    /// scaled into it is unreadable. A preview is the same program run in a narrow terminal, so its tables and panels lay
    /// themselves out for the card, or, for a full-screen program that needs its size, a region cut from its real frame.
    /// <c>config/previews.json</c> says which: <c>width</c> (the terminal to run in) and <c>step</c> (the
    /// demo's state to show, its last by default), then <c>x</c>, <c>y</c>, <c>columns</c>
    /// and <c>rows</c> (the region to show). Written to <c>data/previews.json</c>, keyed like the file.
    /// </summary>
    internal static class Previews {
        /// <summary>The widest preview: at this many columns a card in the narrowest column still shows 11 px text.</summary>
        internal const int MaxColumns = 80;

        /// <summary>The rows the tallest card shows; the rest of a longer frame would only be weight on the page.</summary>
        internal const int MaxRows = 20;

        public static void Render(Site site) {
            Dictionary<string, GalleryPage.Demo> demos = new Dictionary<string, GalleryPage.Demo>(StringComparer.Ordinal);
            foreach (GalleryPage.Demo demo in GalleryPage.Read(site)) { demos["gallery/" + demo.Slug] = demo; }
            JsonObject config = Config(site);
            List<string> problems = new List<string>();
            foreach (string key in demos.Keys) {
                if (!config.ContainsKey(key)) { problems.Add("config/previews.json has no entry for " + key + ", so its card has no picture."); }
            }
            JsonNode home = JsonNode.Parse(File.ReadAllText(site.Data("copy")))!["home"]!;
            foreach (JsonNode? link in home["sides"]!.AsArray().SelectMany(side => side!["links"]!.AsArray())) {
                string key = link!["from"]!.GetValue<string>() + "/" + link["id"]!.GetValue<string>();
                if (!demos.ContainsKey(key) && !config.ContainsKey(key)) { problems.Add("config/previews.json has no entry for " + key + ", so its home page card has no picture."); }
            }
            JsonObject previews = new JsonObject();
            foreach (KeyValuePair<string, JsonNode?> entry in config) {
                CellBuffer? frame = Source(site, demos, entry.Key, entry.Value!);
                if (frame == null) {
                    problems.Add("config/previews.json: " + entry.Key + " names no gallery demo, recording or figure.");
                    continue;
                }
                CellBuffer region = Region(frame, entry.Value!);
                if (region.Width > MaxColumns) {
                    problems.Add("config/previews.json: " + entry.Key + " is " + region.Width.ToString(CultureInfo.InvariantCulture) + " columns wide; a card shows at most " + MaxColumns.ToString(CultureInfo.InvariantCulture) + ".");
                }
                previews[entry.Key] = site.Frame(region, null);
            }
            site.WriteJson(site.Data("previews"), previews);
            WidgetsPage.Report(problems, "previews");
        }

        internal static JsonObject Config(Site site) =>
            JsonNode.Parse(File.ReadAllText(Path.Combine(site.Website, "config", "previews.json")))!["previews"]!.AsObject();

        // A gallery demo or the home page's table runs again at the preview's width; recordings and figures offer the frame they show.
        private static CellBuffer? Source(Site site, Dictionary<string, GalleryPage.Demo> demos, string key, JsonNode settings) {
            int? width = Number(settings, "width");
            if (demos.TryGetValue(key, out GalleryPage.Demo? demo)) { return GalleryFrames.Run(demo, (Number(settings, "step") ?? demo.Steps) - 1, width: width); }
            if (key == "home/controllers") { return HomePage.Run(site, width ?? HomePage.Wide, Theme.Dark); }
            return DocCards.Frame(key.Substring(key.IndexOf('/') + 1));
        }

        /// <summary>The configured part of a frame: whole cells, never past its edges, cut to the columns that show anything.</summary>
        internal static CellBuffer Region(CellBuffer frame, JsonNode region) {
            int x = Math.Min(Number(region, "x") ?? 0, frame.Width - 1);
            int y = Math.Min(Number(region, "y") ?? 0, frame.Height - 1);
            int columns = Math.Min(Number(region, "columns") ?? frame.Width, frame.Width - x);
            int rows = Math.Min(Number(region, "rows") ?? MaxRows, frame.Height - y);
            CellBuffer cut = new CellBuffer(columns, rows);
            cut.Blit(frame, x, y, columns, rows, 0, 0);
            return Site.Crop(cut);
        }

        private static int? Number(JsonNode node, string name) => node[name]?.GetValue<int>();
    }
}
