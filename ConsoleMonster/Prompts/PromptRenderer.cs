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
        // A last folder longer than this is shortened too, before another segment is dropped for it.
        private const int MinimumPathCells = 16;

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
            string marker = Marker(configuration, context, width);
            int markerCells = Cells(marker, context);
            var input = new TextSpan(marker, context.Style(snapshot.Succeeded ? ThemeToken.Accent : ThemeToken.Fail));
            if (width <= 2) { return new[] { new StyledLine(new[] { input }) }; }

            IReadOnlyList<string> leftNames = transient ? configuration.Transient ?? Array.Empty<string>() : configuration.Left;
            List<Part> left = Resolve(leftNames);
            List<Part> right = plain || transient ? new List<Part>() : Resolve(configuration.Right);
            if (!plain && !transient && hint != null && !leftNames.Contains(hint) && !configuration.Right.Contains(hint)) {
                right.AddRange(Resolve(new[] { hint }));
            }
            bool twoLine = !transient && configuration.Layout == PromptLayout.TwoLine;
            int inputWidth = twoLine ? 0 : Math.Max(width / 2, markerCells + 1);
            int limit = width - inputWidth;
            while (right.Count > 0 && Width(left, style) + Width(right, style) + (left.Count == 0 ? 0 : 1) > limit) { Drop(right, false); }
            // A shorter path still says where you are; a dropped git segment says nothing.
            while (left.Count > 1 && Width(left, style) + Width(right, style) > limit && !ShortenPath()) { Drop(left, true); }
            if (left.Count > 0 && Width(left, style) > limit) {
                Part part = left[0];
                int overhead = style == PromptStyle.Plain ? 0 : style == PromptStyle.Powerline ? 3 : 4;
                string shortened = DisplayPath.Fit(part.Text, Math.Max(0, limit - overhead), context.Profile.WidthProfile, context.Ellipsis);
                if (shortened.Length == 0) { left.Clear(); }
                else { left[0] = new Part(part.Name, shortened, part.Style, part.Priority, Cells(shortened, context), part.Ink); }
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
                int tail = width - Width(left, style) - Width(right, style) - markerCells - (left.Count > 0 ? 1 : 0);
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

            // Fits the path into the room the other segments leave. False when that would cut into its last folder.
            bool ShortenPath() {
                int index = left.FindIndex(part => part.Name == "path");
                if (index < 0) { return false; }
                Part path = left[index];
                int room = limit - Width(right, style) - (Width(left, style) - path.Cells);
                int least = Math.Min(MinimumPathCells, Cells(DisplayPath.FileName(path.Text.TrimEnd('/', '\\')), context));
                if (room < Math.Max(1, least)) { return false; }
                string text = DisplayPath.Fit(path.Text, room, context.Profile.WidthProfile, context.Ellipsis);
                left[index] = new Part(path.Name, text, path.Style, path.Priority, Cells(text, context), path.Ink);
                return true;
            }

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
                    bool stale = observed?.IsStale == true;
                    Style tone = context.Style(stale ? ThemeToken.Muted : value.Role);
                    // A stale value keeps the muted role even when the theme gives the segment its own colours.
                    Color? fill = stale ? null : SegmentColor(options.Get("Background"), context);
                    Color? ink = stale ? null : SegmentColor(options.Get("Foreground"), context);
                    if (style == PromptStyle.Plain) {
                        if (ink.HasValue) { tone = tone.WithColor(ink.Value); }
                        if (fill.HasValue) { tone = tone.WithBackgroundColor(fill.Value); }
                        ink = null;
                    } else if (fill.HasValue) {
                        tone = tone.WithColor(fill.Value);
                    }
                    if (configuration.ShellIntegration && snapshot.Terminal.SupportsHyperlinks && !plain && value.Link != null) { tone = tone.WithLink(value.Link); }
                    values.Add(new Part(name, text, tone, value.Priority, Cells(text, context), ink));
                }
                return values;
            }
        }

        private static int Cells(string value, RenderContext context) => DisplayWidth.Measure(value, context.Profile.WidthProfile);

        // The configured marker, or > where the glyph tier cannot draw it or the width leaves no room for it.
        internal static string Marker(PromptConfiguration configuration, RenderContext context, int width) {
            if (width <= 1) { return ">"; }
            string marker = configuration.Marker;
            if (!Drawable(marker, context.Glyphs.Tier) || Cells(marker + " ", context) >= width) { marker = ">"; }
            return marker + " ";
        }

        private static bool Drawable(string text, GlyphTier tier) {
            if (tier == GlyphTier.Full) { return true; }
            for (int i = 0; i < text.Length; i++) {
                int scalar = char.IsSurrogatePair(text, i) ? char.ConvertToUtf32(text, i++) : text[i];
                if (tier == GlyphTier.Ascii ? scalar > 0x7e : !Wgl4Repertoire.Contains(scalar)) { return false; }
            }
            return true;
        }

        // A segment colour option names a theme role (Accent, Info) or a colour (#61afef, orange1, 208).
        internal static Color? SegmentColor(string value, RenderContext? context) {
            if (string.IsNullOrWhiteSpace(value)) { return null; }
            if (Theme.TryParseToken(value.Trim(), out ThemeToken token)) { return context?.Style(token).Color ?? Color.Default; }
            if (Color.TryParse(value, out Color color)) { return color; }
            return null;
        }

        internal static bool IsSegmentColor(string value) => Theme.TryParseToken(value.Trim(), out _) || Color.TryParse(value, out _);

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

        // A segment edge: the Powerline glyph where the font has it, otherwise the half block the Basic tier draws, which
        // every font has (see TerminalProfile.PowerlineGlyphs).
        private static string Separator(string key, RenderContext context) {
            bool halfBlock = context.Glyphs.Tier == GlyphTier.Full && context.Profile.PowerlineGlyphs == false;
            if (!halfBlock) { return context.Glyphs.Icon(Icon.Named(key)); }
            return key.EndsWith("-start", StringComparison.Ordinal) ? "▐" : "▌";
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
                Color ink = part.Ink ?? context.Style(ThemeToken.Surface).BackgroundColor;
                if (ink.IsDefault) { ink = context.Profile.DefaultBackground; }
                if (ink.IsDefault) { ink = Color.FromRgb(16, 16, 16); }
                bool diamond = style == PromptStyle.Diamond;
                if (diamond && i > 0) { spans.Add(new TextSpan(" ")); }
                if (diamond || right) {
                    Color previous = !diamond && i > 0 ? parts[i - 1].Style.Color : Color.Default;
                    spans.Add(new TextSpan(Separator(diamond ? "prompt-diamond-start" : "prompt-powerline-start", context), new Style(background, previous)));
                }
                spans.Add(new TextSpan(" " + part.Text + " ", new Style(ink, background, part.Style.Decoration, part.Style.Link)));
                if (diamond || !right) {
                    Color next = !diamond && i + 1 < parts.Count ? parts[i + 1].Style.Color : Color.Default;
                    spans.Add(new TextSpan(Separator(diamond ? "prompt-diamond-end" : "prompt-powerline-end", context), new Style(background, next)));
                }
            }
        }

        private readonly struct Part {
            internal Part(string name, string text, Style style, int priority, int cells, Color? ink = null) {
                Name = name; Text = text; Style = style; Priority = priority; Cells = cells; Ink = ink;
            }
            internal string Name { get; }
            internal string Text { get; }
            internal Style Style { get; }
            internal int Priority { get; }
            internal int Cells { get; }
            internal Color? Ink { get; }
        }
    }
}
