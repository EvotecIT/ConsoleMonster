using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    /// <summary>
    /// The one header bar of every full-screen surface (dashboards, the Shell app, full-screen forms, runs started from a
    /// menu): a row on the Surface band with the title in SurfaceAccent, then the breadcrumb or a subtitle, and on the
    /// right a status (with its marker), free text and the elapsed clock. Without colour the band is left out and the same
    /// text is drawn plain. See Docs/Design-System.md.
    /// </summary>
    public sealed class HeaderBar : IWidget {
        /// <summary>Creates a header bar.</summary>
        /// <param name="title">The title (markup).</param>
        public HeaderBar(string title) {
            Title = title ?? string.Empty;
        }

        /// <summary>The title (markup).</summary>
        public string Title { get; set; }

        /// <summary>Breadcrumb steps after the title, plain text ("Tasks", "Review &amp; run"). Left empty inside an app with <see cref="AppScreens"/>, the bar shows the open screens.</summary>
        public IList<string> Crumbs { get; } = new List<string>();

        /// <summary>A subtitle after the title, separated by a dot (markup).</summary>
        public string? Subtitle { get; set; }

        /// <summary>Status text on the right (markup).</summary>
        public string? Detail { get; set; }

        /// <summary>The status kind; its marker goes before the status text.</summary>
        public StatusKind? Status { get; set; }

        /// <summary>Plain text on the right, before the clock (an app's subtitle, a step count).</summary>
        public string? HeaderRight { get; set; }

        /// <summary>Shows the elapsed clock on the right.</summary>
        public bool ShowElapsed { get; set; }

        /// <summary>The clock value; null uses the render context's elapsed time.</summary>
        public TimeSpan? Elapsed { get; set; }

        /// <inheritdoc />
        public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(1, constraints.MaxHeight));

        /// <inheritdoc />
        public void Render(Region region, RenderContext context) {
            if (region.Width <= 0 || region.Height <= 0) {
                return;
            }
            Region bar = region.Sub(0, 0, region.Width, 1);
            Style surface = context.Style(ThemeToken.Surface);
            bool hasSurface = context.HasColor && !surface.BackgroundColor.IsDefault;
            if (hasSurface) {
                bar.Fill(surface);
            }
            Style accent = hasSurface ? context.Style(ThemeToken.SurfaceAccent) : context.Style(ThemeToken.Title);
            Style text = hasSurface ? surface : context.Style(ThemeToken.Text);
            Style quiet = hasSurface ? surface.Without(TextDecoration.Bold) : context.Style(ThemeToken.Muted);
            string separator = " " + InteractiveGlyphs.For(context).Separator + " ";

            // The right side in parts; when the row is narrow they give way in this order: the free text, the clock, then
            // the status is shortened and finally dropped, so the title always stays.
            StyledLine? status = null;
            if (Status.HasValue || !string.IsNullOrEmpty(Detail)) {
                List<TextSpan> spans = new List<TextSpan>();
                if (Status.HasValue) {
                    Style marker = context.Style(Status.Value);
                    spans.Add(new TextSpan(context.Glyphs.StatusMarker(Status.Value) + " ", hasSurface ? marker.WithBackgroundColor(surface.BackgroundColor) : marker));
                }
                foreach (TextSpan span in context.Markup(Detail ?? context.Labels.StatusWord(Status!.Value)).Lines[0]) {
                    spans.Add(new TextSpan(span.Text, text.Combine(span.Style)));
                }
                status = new StyledLine(spans);
            }
            StyledLine? free = string.IsNullOrEmpty(HeaderRight) ? null : StyledLine.From(HeaderRight!, quiet);
            StyledLine? clock = ShowElapsed ? StyledLine.From(NumberFormat.Clock(Elapsed ?? context.Elapsed), accent) : null;
            StyledLine titleOnly = context.Markup(Title).Lines[0];
            int available = Math.Max(0, bar.Width - 2);
            // The title keeps its full width whenever it fits; the right side takes what is left.
            int titleKeep = Math.Min(titleOnly.Width, available);
            StyledLine rightLine = JoinRight(status, free, clock, separator, quiet);
            if (titleKeep + 2 + rightLine.Width > available) {
                rightLine = JoinRight(status, null, clock, separator, quiet);
            }
            if (titleKeep + 2 + rightLine.Width > available) {
                rightLine = JoinRight(status, null, null, separator, quiet);
            }
            if (titleKeep + 2 + rightLine.Width > available && status != null) {
                int room = available - titleKeep - 2;
                rightLine = room >= 6 ? TextWrapper.Truncate(status, room, context.Ellipsis) : new StyledLine(new List<TextSpan>());
            }
            int rightX = Math.Max(0, bar.Width - rightLine.Width - 1);

            List<TextSpan> left = new List<TextSpan>();
            foreach (TextSpan span in context.Markup(Title).Lines[0]) {
                left.Add(new TextSpan(span.Text, accent.Combine(span.Style)));
            }
            string breadcrumb = " " + InteractiveGlyphs.For(context).Breadcrumb + " ";
            bool ambient = Crumbs.Count == 0 && AppScreens.AmbientCrumbs != null;
            List<int[]> crumbCells = new List<int[]>();
            int column = new StyledLine(left).Width;
            foreach (string crumb in ambient ? AppScreens.AmbientCrumbs! : (IEnumerable<string>)Crumbs) {
                left.Add(new TextSpan(breadcrumb, quiet));
                left.Add(new TextSpan(crumb, text));
                column += DisplayWidth.Measure(breadcrumb);
                crumbCells.Add(new[] { column, DisplayWidth.Measure(crumb) });
                column += DisplayWidth.Measure(crumb);
            }
            int leftRoom = Math.Max(0, (rightLine.Width > 0 ? rightX - 2 : bar.Width - 1) - 1);
            if (!string.IsNullOrEmpty(Subtitle)) {
                // A subtitle of facts ("ad.adatum.com · 12 targets · 332 rules") gives way a whole fact at a time from the
                // end, so no number is cut in half; only its first fact is shortened when even that does not fit.
                StyledLine subtitle = context.Markup(Subtitle!).Lines[0];
                int room = leftRoom - new StyledLine(left).Width - DisplayWidth.Measure(separator);
                if (subtitle.Width > room) {
                    string plain = subtitle.PlainText;
                    int cut = plain.Length;
                    while (DisplayWidth.Measure(plain.Substring(0, cut)) > room) {
                        // The fact separator as the tier draws it: a middle dot, or its ASCII fallbacks.
                        int previous = -1;
                        foreach (string mark in new[] { " · ", " | ", " * " }) { previous = Math.Max(previous, plain.LastIndexOf(mark, cut - 1, StringComparison.Ordinal)); }
                        if (previous <= 0) { break; }
                        cut = previous;
                    }
                    if (cut < plain.Length && DisplayWidth.Measure(plain.Substring(0, cut)) <= room) {
                        subtitle = TextWrapper.Truncate(subtitle, DisplayWidth.Measure(plain.Substring(0, cut)), string.Empty);
                    }
                }
                left.Add(new TextSpan(separator, quiet));
                foreach (TextSpan span in subtitle) {
                    left.Add(new TextSpan(span.Text, text.Combine(span.Style)));
                }
            }
            StyledLine leftLine = TextWrapper.Truncate(new StyledLine(left), leftRoom, context.Ellipsis);
            bar.Write(1, 0, leftLine);
            if (ambient) {
                // A click on an open screen's crumb returns to it.
                for (int i = 0; i < crumbCells.Count; i++) {
                    int width = Math.Min(crumbCells[i][1], leftLine.Width - crumbCells[i][0]);
                    Action? back = AppScreens.AmbientCrumbAction(i);
                    if (back != null && width > 0) { PointerTargets.RecordAction(new Rect(bar.Bounds.X + 1 + crumbCells[i][0], bar.Bounds.Y, width, 1), back, AppScreens.AmbientCrumbId(i)!); }
                }
            }
            if (rightLine.Width > 0 && rightX > leftLine.Width + 1) {
                bar.Write(rightX, 0, rightLine);
            }
        }

        private static StyledLine JoinRight(StyledLine? status, StyledLine? free, StyledLine? clock, string separator, Style quiet) {
            List<TextSpan> spans = new List<TextSpan>();
            foreach (StyledLine? part in new[] { status, free, clock }) {
                if (part == null) {
                    continue;
                }
                if (spans.Count > 0) {
                    spans.Add(new TextSpan(" " + separator + " ", quiet));
                }
                spans.AddRange(part);
            }
            return new StyledLine(spans);
        }
    }
}
