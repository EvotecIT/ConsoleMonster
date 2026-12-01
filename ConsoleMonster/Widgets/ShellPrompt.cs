using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Layout;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using PowerForge.Fluent;

namespace ConsoleMonster.Widgets {
    /// <summary>Placement of the shell's input marker.</summary>
    public enum ShellPromptLayout {
        /// <summary>Fits prompt information and the input marker on one line.</summary>
        Compact,
        /// <summary>Gives the input marker a line of its own.</summary>
        TwoLine
    }

    /// <summary>Information shown before the shell's input marker.</summary>
    [Flags]
    public enum ShellPromptSegments {
        /// <summary>Only the input marker.</summary>
        None = 0,
        /// <summary>Current provider path.</summary>
        Path = 1,
        /// <summary>Git branch and working tree state.</summary>
        Git = 2,
        /// <summary>Duration of the previous command.</summary>
        Duration = 4,
        /// <summary>Success or failure of the previous command.</summary>
        Status = 8,
        /// <summary>All available information.</summary>
        All = Path | Git | Duration | Status
    }

    /// <summary>A compact shell prompt. The host supplies status, history duration and optional cached git data.</summary>
    [Fluent]
    public sealed class ShellPrompt : IWidget {
        /// <summary>The current provider path.</summary>
        public string Path { get; set; } = string.Empty;
        /// <summary>The home directory, abbreviated only at a complete path boundary.</summary>
        public string? Home { get; set; }
        /// <summary>The branch name, or a detached commit identifier; null omits git information.</summary>
        public string? Branch { get; set; }
        /// <summary>Whether git reported working tree or index changes.</summary>
        public bool Dirty { get; set; }
        /// <summary>Whether PowerShell reported the last command as successful.</summary>
        public bool Succeeded { get; set; } = true;
        /// <summary>The last completed command's duration. Only values strictly above two seconds are shown.</summary>
        public TimeSpan Duration { get; set; }
        /// <summary>Whether to put the input marker on its own line.</summary>
        public ShellPromptLayout Layout { get; set; }
        /// <summary>Information shown in the prompt. Defaults to all segments.</summary>
        public ShellPromptSegments Segments { get; set; } = ShellPromptSegments.All;

        /// <summary>Returns the prompt as terminal text without writing or changing terminal state.</summary>
        /// <param name="context">The active theme, glyphs and terminal capabilities.</param>
        /// <param name="width">Available terminal cells, including a trailing input space.</param>
        /// <returns>Prompt text, with SGR only when colour is supported.</returns>
        public string ToAnsi(RenderContext context, int width) {
            StyledLine[] lines = Build(context, width);
            StringBuilder result = new StringBuilder();
            for (int i = 0; i < lines.Length; i++) {
                if (i > 0) { result.Append('\n'); }
                foreach (TextSpan span in lines[i]) {
                    SgrEncoder.Append(result, span.Style, SgrEncoder.DepthFor(context.Profile), context.Profile);
                    result.Append(span.Text);
                }
                SgrEncoder.AppendReset(result, context.Profile);
            }
            return result.ToString();
        }

        /// <inheritdoc />
        public Size Measure(Constraints constraints, RenderContext context) {
            StyledLine[] lines = Build(context, constraints.MaxWidth);
            int width = 0;
            foreach (StyledLine line in lines) { width = Math.Max(width, line.Width); }
            return new Size(width, Math.Min(lines.Length, constraints.MaxHeight));
        }

        /// <inheritdoc />
        public void Render(Region region, RenderContext context) {
            StyledLine[] lines = Build(context, region.Width);
            int count = Math.Min(lines.Length, region.Height);
            for (int i = 0; i < count; i++) {
                region.Write(0, i, lines[i + lines.Length - count]);
            }
        }

        private StyledLine[] Build(RenderContext context, int width) {
            width = Math.Max(1, width);
            StatusKind status = Succeeded ? StatusKind.Pass : StatusKind.Fail;
            bool twoLine = Layout == ShellPromptLayout.TwoLine;
            string tail = Has(ShellPromptSegments.Status)
                ? (twoLine ? "" : " ") + context.Glyphs.StatusMarker(status) + " > "
                : (twoLine ? "> " : " > ");
            if (width <= 2) {
                return new[] { StyledLine.From(width == 1 ? ">" : "> ", context.Style(status)) };
            }
            if (Cells(tail, context) > width) { tail = "> "; }
            string duration = Has(ShellPromptSegments.Duration) && Duration.TotalSeconds > 2
                ? " " + Duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s" : string.Empty;
            string branch = !Has(ShellPromptSegments.Git) || string.IsNullOrEmpty(Branch) ? string.Empty : " (" + Clean(Branch!) + (Dirty ? "*" : string.Empty) + ")";
            // Keep the status and input cursor visible; long branches and paths share the remaining cells.
            int budget = width - (twoLine ? 0 : Cells(tail, context));
            if (Cells(duration, context) > budget) { duration = string.Empty; }
            budget -= Cells(duration, context);
            if (Cells(branch, context) > budget / 2) { branch = Shorten(branch, budget / 2, context); }
            string path = Has(ShellPromptSegments.Path) ? Clean(Path) : string.Empty;
            string home = Home?.TrimEnd('/', '\\') ?? string.Empty;
            StringComparison comparison = path.IndexOf('\\') >= 0 ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (home.Length > 0 && path.StartsWith(home, comparison)
                && (path.Length == home.Length || path[home.Length] == '/' || path[home.Length] == '\\')) {
                path = "~" + path.Substring(home.Length);
            }
            path = DisplayPath.Fit(path, Math.Max(0, budget - Cells(branch, context)), context.Profile.WidthProfile, context.Ellipsis);
            List<TextSpan> spans = new List<TextSpan> {
                new TextSpan(path, context.Style(ThemeToken.Accent)),
                new TextSpan(branch + duration, context.Style(ThemeToken.Muted))
            };
            var marker = new TextSpan(tail, Has(ShellPromptSegments.Status) ? context.Style(status) : context.Style(ThemeToken.Accent));
            if (twoLine) {
                return path.Length + branch.Length + duration.Length > 0
                    ? new[] { new StyledLine(spans), new StyledLine(new[] { marker }) }
                    : new[] { new StyledLine(new[] { marker }) };
            }
            spans.Add(marker);
            return new[] { new StyledLine(spans) };
        }

        private bool Has(ShellPromptSegments segment) => (Segments & segment) != 0;

        /// <summary>Returns a subdued continuation marker for a line editor that supports styling.</summary>
        public static string Continuation(RenderContext context) {
            StringBuilder result = new StringBuilder();
            SgrEncoder.Append(result, context.Style(ThemeToken.Muted), SgrEncoder.DepthFor(context.Profile), context.Profile);
            result.Append(">> ");
            SgrEncoder.AppendReset(result, context.Profile);
            return result.ToString();
        }

        private static int Cells(string value, RenderContext context) => DisplayWidth.Measure(value, context.Profile.WidthProfile);
        private static string Shorten(string value, int width, RenderContext context) => width <= 0 ? string.Empty
            : TextWrapper.TruncateMiddle(value, width, context.Profile.WidthProfile, context.Ellipsis);

        // Provider paths and branch names are data, never markup or terminal control sequences.
        private static string Clean(string value) {
            StringBuilder result = new StringBuilder(value.Length);
            foreach (char c in value) { if (!char.IsControl(c) && c != '\u2028' && c != '\u2029') { result.Append(c); } }
            return result.ToString();
        }
    }
}
