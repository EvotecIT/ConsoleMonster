using System;
using System.IO;
using System.Text.Json.Nodes;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Styling;
using SiteFrames.Capture;

namespace SiteFrames.Pages {
    /// <summary>The command-line tools page's figure: the help a ConsoleMonster.Commands tool draws, from examples/docs/commands-help.cs.</summary>
    internal static class CommandsFigures {
        private const int Width = 90;

        private static string ProgramPath(Site site) => Path.Combine(site.Website, "examples", "docs", "commands-help.cs");

        public static void Render(Site site) {
            string program = ProgramPath(site);
            CellBuffer dark = CSharpRunner.Run(program, Width, ColorDepth.TrueColor, GlyphTier.Full, Theme.Dark);
            CellBuffer light = CSharpRunner.Run(program, Width, ColorDepth.TrueColor, GlyphTier.Full, Theme.Light);
            if (!dark.ToPlainText().Contains("--depth", StringComparison.Ordinal)) {
                throw new InvalidOperationException("commands-help.cs did not draw the help for audit scan.");
            }
            // Command definitions have no fluent or PowerShell form, so the figure shows the program as it is.
            (string shortForm, string full) = SourceSnippets.Program(Site.ReadText(program));
            Figures.Add("commands-help", new JsonObject {
                ["title"] = "audit scan --help",
                ["label"] = "The help ConsoleMonster.Commands draws for a subcommand: usage, arguments, options in their groups with defaults and accepted values, and an example.",
                ["meta"] = new JsonArray(Width + " columns", "24-bit", "Full"),
                ["frame"] = site.FrameAt(Width, dark, light),
                ["csharp"] = shortForm,
                ["csharpFull"] = full,
                ["csharpRepo"] = Path.GetRelativePath(site.Repository, program).Replace('\\', '/')
            });
            DocCards.Offer("commands-help", dark, Frames.Screen.Dark);
        }
    }
}
