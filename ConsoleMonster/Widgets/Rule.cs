using System;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    /// <summary>A horizontal line across the width, optionally with a title: <c>── Results ──────</c>.</summary>
    public sealed class Rule : IWidget {
        /// <summary>Creates a rule with a multicolour title.</summary>
        /// <param name="title">The title.</param>
        public Rule(Text.RichText title) : this((title ?? throw new System.ArgumentNullException(nameof(title))).ToMarkup()) {
        }

        /// <summary>Creates a rule with an optional title (markup).</summary>
        /// <param name="title">The title, or null.</param>
        public Rule(string? title = null) {
            Title = title;
        }

        /// <summary>The title (markup).</summary>
        public string? Title { get; set; }

        /// <summary>Title alignment (default left).</summary>
        public HorizontalAlignment Alignment { get; set; } = HorizontalAlignment.Left;

        /// <summary>The line's theme role (default <see cref="ThemeToken.Border"/>).</summary>
        public ThemeToken LineRole { get; set; } = ThemeToken.Border;

        /// <summary>The line's box style, or null to use the glyph profile's ordinary rule line.</summary>
        public BoxStyle? LineStyle { get; set; }

        /// <inheritdoc />
        public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(1, constraints.MaxHeight));

        /// <inheritdoc />
        public void Render(Region region, RenderContext context) {
            if (region.Height <= 0 || region.Width <= 0) {
                return;
            }
            string glyph = LineStyle.HasValue
                ? context.Glyphs.GetBox(LineStyle.Value).Horizontal
                : context.Glyphs.Get(Glyph.RuleLine);
            Style line = context.Style(LineRole);
            region.HorizontalLine(0, 0, region.Width, glyph, line);
            if (string.IsNullOrEmpty(Title) || region.Width < 8) {
                return;
            }
            StyledLine title = TextWrapper.Truncate(context.Markup(Title!).JoinedLine().WithBaseStyle(context.Style(ThemeToken.Title)), region.Width - 6, context.Ellipsis);
            int x;
            switch (Alignment) {
                case HorizontalAlignment.Center:
                    x = Math.Max(2, (region.Width - title.Width) / 2);
                    break;
                case HorizontalAlignment.Right:
                    x = Math.Max(2, region.Width - title.Width - 3);
                    break;
                default:
                    x = 3;
                    break;
            }
            region.Put(x - 1, 0, " ", Style.Plain);
            int end = region.Write(x, 0, title);
            region.Put(end, 0, " ", Style.Plain);
        }
    }
}
