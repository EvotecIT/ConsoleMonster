using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Examples;
using ConsoleMonster.Export;
using ConsoleMonster.Graphics;
using ConsoleMonster.Styling;

namespace SiteFrames.Pages {
    /// <summary>Full-screen run boards from the same deterministic scenes as the golden tests.</summary>
    internal static class RunBoardFigures {
        private static readonly int[][] Sizes = { new[] { 160, 50 }, new[] { 140, 45 }, new[] { 120, 40 }, new[] { 100, 30 }, new[] { 80, 24 }, new[] { 72, 20 } };

        /// <summary>The runnable program for the assessment board.</summary>
        /// <param name="site">The website containing the published examples.</param>
        /// <returns>The program's absolute path.</returns>
        public static string ProgramPath(Site site) => Path.Combine(site.Website, "examples", "docs", "run-board.cs");

        public static void Render(Site site) {
            foreach ((string scene, int width, int height, string title, string label) in new[] {
                ("assessment", 160, 50, "Run board", "A security assessment: six areas, 300 checks, eight workers and the host's own panels"),
                ("release", 120, 40, "Run board", "The same board for a release pipeline: stages, steps per package and artifacts") }) {
                var dark = RunBoardScene.Frame(scene, width, height, Theme.Dark);
                var light = RunBoardScene.Frame(scene, width, height, Theme.Light);
                JsonObject figure = new JsonObject {
                    ["title"] = title, ["label"] = label,
                    ["meta"] = new JsonArray(width + " columns", height + " rows", "Illustrative data"),
                    ["frame"] = site.FrameAt(width, dark, light), ["csharpRepo"] = "ConsoleMonster.Examples/RunBoardScene.cs"
                };
                if (scene == "assessment") {
                    // The runnable program: the same board on a simulated assessment, shown beside the frame.
                    string full = Site.ReadText(ProgramPath(site));
                    figure["csharp"] = string.Join("\n", full.Split('\n').SkipWhile(line => line.StartsWith("using ", StringComparison.Ordinal) || line.Trim().Length == 0));
                    figure["csharpFull"] = full;
                    figure["csharpRepo"] = "Website/examples/docs/run-board.cs";
                }
                Figures.Add("run-board-" + scene, figure);
            }
        }

        // Text, SVG and PNG captures of both scenes at every breakpoint, light and dark, for visual review.
        public static int Review(string output) {
            Directory.CreateDirectory(output);
            foreach (string scene in RunBoardScene.Scenes) foreach (int[] size in Sizes) foreach (bool light in new[] { false, true }) foreach (bool final in new[] { false, true }) {
                if (final && size[0] != 160) { continue; }
                var frame = RunBoardScene.Frame(scene, size[0], size[1], light ? Theme.Light : Theme.Dark, final);
                string path = Path.Combine(output, scene + (final ? "-final" : "") + "-" + size[0] + "x" + size[1] + "-" + (light ? "light" : "dark"));
                ExportOptions options = new ExportOptions { Theme = light ? ExportTheme.Light : ExportTheme.Dark };
                File.WriteAllText(path + ".txt", ConsoleExporter.ToText(frame) + "\n");
                File.WriteAllText(path + ".svg", ConsoleExporter.ToSvg(frame, options));
                File.WriteAllBytes(path + ".png", frame.ToPng(new GraphicsExportOptions { Frame = options }));
            }
            foreach (ColorDepth depth in new[] { ColorDepth.Ansi16, ColorDepth.None }) {
                var frame = RunBoardScene.Frame("assessment", 140, 45, Theme.Dark, depth: depth);
                string path = Path.Combine(output, "assessment-140x45-" + (depth == ColorDepth.None ? "no-colour" : "16-colour"));
                File.WriteAllText(path + ".txt", ConsoleExporter.ToText(frame) + "\n");
                File.WriteAllBytes(path + ".png", frame.ToPng(new GraphicsExportOptions { Frame = new ExportOptions { Theme = ExportTheme.Dark } }));
            }
            return 0;
        }
    }
}
