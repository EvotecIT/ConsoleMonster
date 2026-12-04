using System.Collections.Generic;
using System.Text.Json.Nodes;
using ConsoleMonster.Canvas;
using SiteFrames.Capture;

namespace SiteFrames.Pages {
    /// <summary>
    /// Docs figures that are what a PowerShell script draws, with no C# twin: the script under <c>examples/docs/</c> is
    /// captured on both hosts (<see cref="Twins.Capture"/>) and the page shows the PowerShell 7 output beside the script.
    /// A variant pins another terminal profile (a glyph tier) for the same script.
    /// </summary>
    internal static class PowerShellDocFigures {
        private sealed class Figure {
            public Figure(string script, string? variant, string glyphs, string title, string label) {
                Script = script; Variant = variant; Glyphs = glyphs; Title = title; Label = label;
            }
            public string Script { get; }
            public string? Variant { get; }
            public string Glyphs { get; }
            public string Title { get; }
            public string Label { get; }
            public string Id => Script + (Variant == null ? string.Empty : "-" + Variant);
        }

        private const int Width = 100;

        private static IEnumerable<Figure> All() {
            // The shell prompt page: every preset on each glyph tier, and a configured session's preview.
            yield return new Figure("prompt-presets", null, "full", "Show-ConsolePrompt -Preset *", "Every built-in preset with the preview's sample values.");
            yield return new Figure("prompt-presets", "basic", "basic", "Show-ConsolePrompt -Preset *", "The presets on the Basic glyph tier.");
            yield return new Figure("prompt-presets", "ascii", "ascii", "Show-ConsolePrompt -Preset *", "The presets on the ASCII glyph tier.");
            yield return new Figure("prompt-segments", null, "full", "Show-ConsolePrompt", "A compact Powerline prompt with optional segments, previewed with sample values.");
            yield return new Figure("prompt-schemes", null, "full", "Show-ConsolePrompt -Preset Developer", "One preset under six colour schemes.");
            yield return new Figure("prompt-colours", null, "full", "Show-ConsolePrompt", "A Diamond prompt with its own segment colours and input marker.");
            // Talks and demos: a function with its help as it goes on a slide, and the source an exported SVG carries.
            yield return new Figure("code-frame", null, "full", "Show-Console -View Code", "A function with its comment-based help, line numbers and indentation guides.");
            yield return new Figure("code-frame-source", null, "full", "Import-ConsoleCodeFrame", "The source, language and line range read back from an exported SVG.");
        }

        /// <summary>Records every figure's script on every available host.</summary>
        public static void Capture(Site site) {
            foreach (Figure figure in All()) {
                Twins.Capture(site, "docs", figure.Script, Width, figure.Variant, PowerShellRunner.Environment("dark", glyphs: figure.Glyphs));
            }
        }

        public static void Render(Site site) {
            List<string> problems = new List<string>();
            foreach (Figure figure in All()) {
                // The page shows PowerShell 7; the committed Windows PowerShell 5.1 capture must still be current.
                Twins.Captured(site, "docs", figure.Script, Width, PowerShellHost.Desktop, figure.Variant, PowerShellRunner.Environment("dark", glyphs: figure.Glyphs), problems);
                CellBuffer? frame = Twins.Captured(site, "docs", figure.Script, Width, PowerShellHost.Core, figure.Variant, PowerShellRunner.Environment("dark", glyphs: figure.Glyphs), problems);
                if (frame == null) { continue; }
                (string script, string scriptFull) = SourceSnippets.Program(Site.ReadText(Twins.Script(site, "docs", figure.Script)));
                Figures.Add(figure.Id, new JsonObject {
                    ["title"] = figure.Title,
                    ["file"] = figure.Script + ".ps1",
                    ["label"] = figure.Label,
                    ["meta"] = new JsonArray(Width + " columns", "24-bit", char.ToUpperInvariant(figure.Glyphs[0]) + figure.Glyphs.Substring(1)),
                    ["frame"] = site.FrameAt(Width, frame, null),
                    ["script"] = script,
                    ["scriptFull"] = scriptFull
                });
                DocCards.Offer(figure.Id, frame, Frames.Screen.Dark);
            }
            WidgetsPage.Report(problems, "powershell docs");
        }
    }
}
