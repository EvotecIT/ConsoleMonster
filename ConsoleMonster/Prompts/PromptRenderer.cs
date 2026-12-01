using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Prompts {
    internal static class PromptRenderer {
        internal static StyledLine[] Build(PromptContext snapshot, PromptConfiguration configuration, PromptEngine? engine,
            RenderContext context, int width, bool transient = false, string? hint = null) =>
            Build(snapshot, configuration, engine, context, width, transient, hint, out _, out _, out _);

        internal static StyledLine[] Build(PromptContext snapshot, PromptConfiguration configuration, PromptEngine? engine,
            RenderContext context, int width, bool transient, string? hint, out int rightIndex, out int rightStart, out int leftEnd) {
            width = Math.Max(1, width);
            rightIndex = -1;
            rightStart = width;
            leftEnd = 0;
            bool plain = snapshot.Terminal.IsAccessible || snapshot.Terminal.Mode == OutputMode.Plain;
            PromptStyle style = plain || context.Glyphs.Tier == GlyphTier.Ascii || context.Depth == ColorDepth.None
                ? PromptStyle.Plain : configuration.Style;
            string marker = width == 1 ? ">" : "> ";
            var input = new TextSpan(marker, context.Style(snapshot.Succeeded ? ThemeToken.Accent : ThemeToken.Fail));
            if (width <= 2) { return new[] { new StyledLine(new[] { input }) }; }

            IReadOnlyList<string> leftNames = transient ? configuration.Transient ?? Array.Empty<string>() : configuration.Left;
            List<Part> left = Resolve(leftNames);
            List<Part> right = plain || transient ? new List<Part>() : Resolve(configuration.Right);
            if (!plain && !transient && hint != null && !leftNames.Contains(hint) && !configuration.Right.Contains(hint)) {
                right.AddRange(Resolve(new[] { hint }));
            }
            bool twoLine = !transient && configuration.Layout == PromptLayout.TwoLine;
            int inputWidth = twoLine ? 0 : Math.Max(width / 2, marker.Length + 1);
            int limit = width - inputWidth;
            while (right.Count > 0 && Width(left, style) + Width(right, style) + (left.Count == 0 ? 0 : 1) > limit) { Drop(right, false); }
            while (left.Count > 1 && Width(left, style) + Width(right, style) > limit) { Drop(left, true); }
            if (left.Count > 0 && Width(left, style) > limit) {
                Part part = left[0];
                int overhead = style == PromptStyle.Plain ? 0 : style == PromptStyle.Powerline ? 3 : 4;
                string shortened = DisplayPath.Fit(part.Text, Math.Max(0, limit - overhead), context.Profile.WidthProfile, context.Ellipsis);
                if (shortened.Length == 0) { left.Clear(); }
                else { left[0] = new Part(part.Name, shortened, part.Style, part.Priority, Cells(shortened, context)); }
            }

            leftEnd = Width(left, style);
            var spans = new List<TextSpan>();
            Append(spans, left, style, context);
            if (twoLine) {
                if (right.Count > 0) {
                    int remaining = width - Width(left, style) - Width(right, style);
                    spans.Add(new TextSpan(new string(' ', Math.Max(0, remaining))));
                    rightIndex = spans.Count;
                    rightStart = width - Width(right, style);
                    Append(spans, right, style, context, right: true);
                }
                return spans.Count == 0 ? new[] { new StyledLine(new[] { input }) }
                    : new[] { new StyledLine(spans), new StyledLine(new[] { input }) };
            }
            bool inlineRight = snapshot.Terminal.Mode == OutputMode.Interactive && !snapshot.Terminal.SupportsVirtualTerminal;
            if (right.Count > 0 && !inlineRight) {
                // Compact input needs a contiguous writing area. Save the input cursor while drawing the far edge.
                // Keep the marker contiguous in the data frame. ANSI moves back to it after painting the right side.
                if (spans.Count != 0) { spans.Add(new TextSpan(" ")); }
                spans.Add(input);
                int tail = width - Width(left, style) - Width(right, style) - marker.Length - (left.Count > 0 ? 1 : 0);
                if (tail > 0) { spans.Add(new TextSpan(new string(' ', tail))); }
                rightIndex = spans.Count;
                rightStart = width - Width(right, style);
                Append(spans, right, style, context, right: true);
            } else {
                if (right.Count > 0) {
                    if (spans.Count != 0) { spans.Add(new TextSpan(" ")); }
                    Append(spans, right, style, context, right: true);
                }
                if (spans.Count != 0) { spans.Add(new TextSpan(" ")); }
                spans.Add(input);
            }
            return new[] { new StyledLine(spans) };

            List<Part> Resolve(IEnumerable<string> names) {
                var values = new List<Part>();
                foreach (string name in names) {
                    PromptSegmentOptions options = configuration.Options(name);
                    PromptSegmentReading? observed = name == "path" && options.Get("Style").Equals("Unique", StringComparison.OrdinalIgnoreCase)
                        ? engine?.Observe("_unique-path", snapshot, options) : null;
                    if (observed?.Value == null) { observed = engine?.Observe(name, snapshot, options); }
                    PromptSegmentValue? value = observed?.Value;
                    if (engine == null) {
                        IPromptSegment? provider = PromptSegments.All.FirstOrDefault(candidate => candidate.Kind == PromptSegmentKind.Immediate && candidate.Name == name);
                        value = provider?.Evaluate(snapshot, options);
                    }
                    if (value == null || string.IsNullOrEmpty(value.Text)) { continue; }
                    string text = new string(value.Text.Where(character => !char.IsControl(character) && character != '\u2028' && character != '\u2029'
                        && (character < '\u202a' || character > '\u202e') && (character < '\u2066' || character > '\u2069')).ToArray());
                    if (text.Length == 0) { continue; }
                    if (!plain && value.Icon != null) { text = context.Glyphs.Icon(Icon.Named(value.Icon)) + " " + text; }
                    Style tone = context.Style(observed?.IsStale == true ? ThemeToken.Muted : value.Role);
                    if (configuration.ShellIntegration && snapshot.Terminal.SupportsHyperlinks && !plain && value.Link != null) { tone = tone.WithLink(value.Link); }
                    values.Add(new Part(name, text, tone, value.Priority, Cells(text, context)));
                }
                return values;
            }
        }

        private static int Cells(string value, RenderContext context) => DisplayWidth.Measure(value, context.Profile.WidthProfile);

        private static int Width(List<Part> parts, PromptStyle style) {
            if (parts.Count == 0) { return 0; }
            int width = parts.Sum(part => part.Cells);
            return style == PromptStyle.Plain ? width + parts.Count - 1
                : style == PromptStyle.Powerline ? width + 3 * parts.Count
                : width + 5 * parts.Count - 1;
        }

        private static void Drop(List<Part> parts, bool keepPath) {
            int chosen = 0;
            for (int i = 1; i < parts.Count; i++) {
                if (keepPath && parts[i].Name == "path") { continue; }
                if ((keepPath && parts[chosen].Name == "path") || parts[i].Priority <= parts[chosen].Priority) { chosen = i; }
            }
            parts.RemoveAt(chosen);
        }

        private static void Append(List<TextSpan> spans, List<Part> parts, PromptStyle style, RenderContext context, bool right = false) {
            for (int i = 0; i < parts.Count; i++) {
                Part part = parts[i];
                if (style == PromptStyle.Plain) {
                    if (i > 0) { spans.Add(new TextSpan(" ")); }
                    spans.Add(new TextSpan(part.Text, part.Style));
                    continue;
                }

                Color background = part.Style.Color;
                Color ink = context.Style(ThemeToken.Surface).BackgroundColor;
                if (ink.IsDefault) { ink = context.Profile.DefaultBackground; }
                if (ink.IsDefault) { ink = Color.FromRgb(16, 16, 16); }
                bool diamond = style == PromptStyle.Diamond;
                Color outside = diamond && context.Glyphs.Tier == GlyphTier.Basic ? background : Color.Default;
                if (diamond && i > 0) { spans.Add(new TextSpan(" ")); }
                if (diamond || right) {
                    Color previous = !diamond && i > 0 ? parts[i - 1].Style.Color : outside;
                    spans.Add(new TextSpan(context.Glyphs.Icon(Icon.Named(diamond ? "prompt-diamond-start" : "prompt-powerline-start")), new Style(background, previous)));
                }
                spans.Add(new TextSpan(" " + part.Text + " ", new Style(ink, background, part.Style.Decoration, part.Style.Link)));
                if (diamond || !right) {
                    Color next = !diamond && i + 1 < parts.Count ? parts[i + 1].Style.Color : outside;
                    spans.Add(new TextSpan(context.Glyphs.Icon(Icon.Named(diamond ? "prompt-diamond-end" : "prompt-powerline-end")), new Style(background, next)));
                }
            }
        }

        private readonly struct Part {
            internal Part(string name, string text, Style style, int priority, int cells) {
                Name = name; Text = text; Style = style; Priority = priority; Cells = cells;
            }
            internal string Name { get; }
            internal string Text { get; }
            internal Style Style { get; }
            internal int Priority { get; }
            internal int Cells { get; }
        }
    }
}
