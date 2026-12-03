using System.IO;
using System.Text.Json.Nodes;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Styling;
using SiteFrames.Capture;

namespace SiteFrames.Pages {
    /// <summary>The CI integration page's figure: a test run's heartbeat lines and its closing summary, from examples/docs/ci-heartbeat.cs.</summary>
    internal static class CiFigures {
        private const int Width = 100;

        private static string ProgramPath(Site site) => Path.Combine(site.Website, "examples", "docs", "ci-heartbeat.cs");

        public static void Render(Site site) {
            string program = ProgramPath(site);
            CellBuffer dark = CSharpRunner.Run(program, Width, ColorDepth.TrueColor, GlyphTier.Full, Theme.Dark);
            CellBuffer light = CSharpRunner.Run(program, Width, ColorDepth.TrueColor, GlyphTier.Full, Theme.Light);
            Figures.Add("ci-heartbeat", Figures.WithProgram(site, new JsonObject {
                ["title"] = "dotnet run",
                ["label"] = "Heartbeat lines every 150 tests, then the run summary with failures, the error and skips.",
                ["meta"] = new JsonArray(Width + " columns", "24-bit", "Full"),
                ["frame"] = site.FrameAt(Width, dark, light)
            }, program));
        }
    }
}
