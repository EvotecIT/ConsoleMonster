using System;
using System.IO;
using System.Text.Json.Nodes;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Styling;
using SiteFrames.Capture;

namespace SiteFrames.Pages {
    /// <summary>The C# quick start's figures: what Dump shows inside a LINQ chain and for an asynchronous sequence, from examples/dump.</summary>
    internal static class DumpFigures {
        private const int Width = 80;

        public static void Render(Site site) {
            Add(site, "dump", "dotnet run", "Three dumps from one LINQ chain: all servers, the busy ones, and one server on its own.", "One server");
            Add(site, "dump-stream", "dotnet run", "A table of checks from an asynchronous sequence, followed by the number that failed.", "1 failed");
        }

        private static void Add(Site site, string id, string title, string label, string expected) {
            string program = Path.Combine(site.Website, "examples", "dump", id == "dump" ? "dump.cs" : "stream.cs");
            CellBuffer dark = CSharpRunner.Run(program, Width, ColorDepth.TrueColor, GlyphTier.Full, Theme.Dark);
            CellBuffer light = CSharpRunner.Run(program, Width, ColorDepth.TrueColor, GlyphTier.Full, Theme.Light);
            if (!dark.ToPlainText().Contains(expected, StringComparison.Ordinal)) {
                throw new InvalidOperationException(Path.GetFileName(program) + " did not draw \"" + expected + "\".");
            }
            // Dump is an extension method for C#; Show-Console is what a PowerShell script uses, so there is no twin to show.
            (string shortForm, string full) = SourceSnippets.Program(Site.ReadText(program));
            Figures.Add(id, new JsonObject {
                ["title"] = title,
                ["label"] = label,
                ["meta"] = new JsonArray(Width + " columns", "24-bit", "Full"),
                ["frame"] = site.FrameAt(Width, dark, light),
                ["csharp"] = shortForm,
                ["csharpFull"] = full,
                ["csharpRepo"] = Path.GetRelativePath(site.Repository, program).Replace('\\', '/')
            });
            DocCards.Offer(id, dark, Frames.Screen.Dark);
        }
    }
}
