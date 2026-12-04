using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Layout;
using ConsoleMonster.Prompts;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using PowerForge.Fluent;

namespace ConsoleMonster.Widgets {
    /// <summary>A compact shell prompt. The host supplies status, history duration and optional cached git data.</summary>
    [Fluent]
    public sealed class ShellPrompt : IWidget {
        /// <summary>The immutable shell and terminal context for the segment engine.</summary>
        public PromptContext? Context { get; set; }
        /// <summary>Presentation, segment order and options for a snapshot-backed prompt.</summary>
        public PromptConfiguration Configuration { get; set; } = new PromptConfiguration();
        /// <summary>A shared engine whose cached values are read without starting a refresh.</summary>
        public PromptEngine? Engine { get; set; }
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
        /// <summary>Returns the prompt as terminal text without writing or changing terminal state.</summary>
        /// <param name="context">The active theme, glyphs and terminal capabilities.</param>
        /// <param name="width">Available terminal cells, including a trailing input space.</param>
        /// <returns>Prompt text, with SGR only when colour is supported.</returns>
        public string ToAnsi(RenderContext context, int width) {
            if (Context != null) { return RenderAnsi(Context, Configuration, Engine, context, width); }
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

        internal static string RenderAnsi(PromptContext snapshot, PromptConfiguration configuration, PromptEngine? engine,
            RenderContext context, int width, bool transient = false, string? hint = null) =>
            RenderAnsi(snapshot, configuration, engine, context, width, out _, out _, transient, hint);

        internal static string RenderAnsi(PromptContext snapshot, PromptConfiguration configuration, PromptEngine? engine,
            RenderContext context, int width, out int rightStart, out int leftEnd, bool transient = false, string? hint = null) {
            StyledLine[] lines = PromptRenderer.Build(snapshot, configuration, engine, context, width, transient, hint, out int rightIndex, out rightStart, out leftEnd);
            var result = new StringBuilder();
            string marker = PromptRenderer.Marker(configuration, context, width);
            bool compactRight = !transient && configuration.Layout == PromptLayout.Compact
                && snapshot.Terminal.Mode == OutputMode.Interactive && snapshot.Terminal.SupportsVirtualTerminal;
            for (int i = 0; i < lines.Length; i++) {
                if (i > 0) { result.Append('\n'); }
                bool restore = false;
                for (int j = 0; j < lines[i].Count; j++) {
                    TextSpan span = lines[i][j];
                    AppendSpan(result, span, context);
                    // The padding immediately before the right area is where the compact input cursor waits.
                    if (compactRight && i == 0 && rightIndex > 0 && span.Text == marker && j < rightIndex) {
                        result.Append("\u001b[s");
                        restore = true;
                    }
                }
                SgrEncoder.AppendReset(result, context.Profile);
                if (restore) { result.Append("\u001b[u"); }
            }
            return result.ToString();
        }

        internal static string RenderRightAnsi(PromptContext snapshot, PromptConfiguration configuration, PromptEngine engine,
            RenderContext context, int width, string? hint, out int start) {
            StyledLine[] lines = PromptRenderer.Build(snapshot, configuration, engine, context, width, false, hint, out int index, out start, out _);
            if (index < 0) { return string.Empty; }
            var result = new StringBuilder();
            for (int i = index; i < lines[0].Count; i++) { AppendSpan(result, lines[0][i], context); }
            SgrEncoder.AppendReset(result, context.Profile);
            return result.ToString();
        }

        private static void AppendSpan(StringBuilder result, TextSpan span, RenderContext context) {
            SgrEncoder.Append(result, span.Style, SgrEncoder.DepthFor(context.Profile), context.Profile);
            string? link = context.Profile.SupportsHyperlinks ? HyperlinkTarget.From(span.Style.Link) : null;
            if (link != null) { result.Append("\u001b]8;;").Append(link).Append("\u001b\\"); }
            result.Append(span.Text);
            if (link != null) { result.Append("\u001b]8;;\u001b\\"); }
        }

        private StyledLine[] Build(RenderContext context, int width) {
            if (Context != null) { return PromptRenderer.Build(Context, Configuration, Engine, context, width); }
            width = Math.Max(1, width);
            StatusKind status = Succeeded ? StatusKind.Pass : StatusKind.Fail;
            string tail = " " + context.Glyphs.StatusMarker(status) + " > ";
            if (width <= 2) {
                return new[] { StyledLine.From(width == 1 ? ">" : "> ", context.Style(status)) };
            }
            if (Cells(tail, context) > width) { tail = "> "; }
            string duration = Duration.TotalSeconds > 2
                ? " " + Duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s" : string.Empty;
            string branch = string.IsNullOrEmpty(Branch) ? string.Empty : " (" + Clean(Branch!) + (Dirty ? "*" : string.Empty) + ")";
            // Keep the status and input cursor visible; long branches and paths share the remaining cells.
            int budget = width - Cells(tail, context);
            if (Cells(duration, context) > budget) { duration = string.Empty; }
            budget -= Cells(duration, context);
            if (Cells(branch, context) > budget / 2) { branch = Shorten(branch, budget / 2, context); }
            string path = Clean(Path);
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
            spans.Add(new TextSpan(tail, context.Style(status)));
            return new[] { new StyledLine(spans) };
        }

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
