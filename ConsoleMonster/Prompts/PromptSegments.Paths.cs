using System;
using System.Globalization;
using System.IO;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Prompts {
    internal static partial class PromptSegments {
        private static PromptSegmentValue? UniquePath(PromptContext context, PromptSegmentOptions options) {
            if (!context.IsFileSystem) { return null; }
            string display = AbbreviateHome(context);
            char separator = display.IndexOf('\\') >= 0 ? '\\' : '/';
            string[] parts = display.Split(separator);
            StringComparison comparison = separator == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            DirectoryInfo? directory = new DirectoryInfo(context.ProviderPath).Parent;
            for (int i = parts.Length - 2; i > 0 && directory?.Parent != null; i--, directory = directory.Parent) {
                options.Cancellation.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(parts[i])) { continue; }
                int needed = 1;
                foreach (DirectoryInfo sibling in directory.Parent.EnumerateDirectories()) {
                    options.Cancellation.ThrowIfCancellationRequested();
                    if (sibling.Name.Equals(directory.Name, comparison)) { continue; }
                    int common = 0;
                    while (common < parts[i].Length && common < sibling.Name.Length
                        && string.Compare(parts[i], common, sibling.Name, common, 1, comparison) == 0) { common++; }
                    needed = Math.Max(needed, common + 1);
                }
                if (needed >= parts[i].Length) { continue; }
                var clusters = StringInfo.GetTextElementEnumerator(parts[i]);
                while (clusters.MoveNext()) {
                    int end = clusters.ElementIndex + clusters.GetTextElement().Length;
                    if (end >= needed) { parts[i] = parts[i].Substring(0, end); break; }
                }
            }
            return PathValue(string.Join(separator.ToString(), parts), context, options);
        }

        private static string AbbreviateHome(PromptContext context) {
            string path = context.Path;
            string home = context.Home?.TrimEnd('/', '\\') ?? string.Empty;
            StringComparison comparison = path.IndexOf('\\') >= 0 ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return context.IsFileSystem && home.Length != 0 && path.StartsWith(home, comparison)
                && (path.Length == home.Length || path[home.Length] == '/' || path[home.Length] == '\\')
                ? "~" + path.Substring(home.Length) : path;
        }

        private static PromptSegmentValue PathValue(string path, PromptContext context, PromptSegmentOptions options) {
            int width = options.Int("MaxWidth", int.MaxValue, 1, 1000);
            path = ConsoleMonster.Text.DisplayPath.Fit(path, width, context.Terminal.WidthProfile, context.Terminal.Glyphs == Capabilities.GlyphTier.Ascii ? "..." : "…");
            string? link = context.IsFileSystem ? PromptShellIntegration.FileUrl(context.ProviderPath) : null;
            return new PromptSegmentValue(path, ThemeToken.Accent, 100, link: link);
        }
    }
}
