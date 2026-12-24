using System;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Rendering {
    /// <summary>
    /// How containers draw their children. In a live frame a child that throws is replaced by a one-line note in its own area
    /// and reported, so the rest of the frame stays. Elsewhere the exception reaches the caller.
    /// </summary>
    internal static class WidgetGuard {
        internal static Size MeasureChild(this IWidget child, Constraints constraints, RenderContext context) {
            if (context.ChildFailed == null) {
                return child.Measure(constraints, context);
            }
            try {
                return child.Measure(constraints, context);
            } catch (Exception ex) {
                context.ChildFailed(ex);
                // Room for the note.
                return new Size(constraints.MaxWidth, Math.Min(1, constraints.MaxHeight));
            }
        }

        internal static void RenderChild(this IWidget child, Region region, RenderContext context) {
            if (context.ChildFailed == null) {
                child.Render(region, context);
                return;
            }
            try {
                child.Render(region, context);
            } catch (Exception ex) {
                context.ChildFailed(ex);
                region.Fill(Style.Plain);
                WriteNote(region, context, ex);
            }
        }

        /// <summary>Writes the note on the first row of an area.</summary>
        internal static void WriteNote(Region region, RenderContext context, Exception ex) {
            string size = region.Width.ToString(CultureInfo.InvariantCulture) + "x" + region.Height.ToString(CultureInfo.InvariantCulture);
            string text = Localization.WidgetLabels.Format(context.Labels.RenderError, size, ex.GetType().Name);
            region.Write(0, 0, TextWrapper.Truncate(text, region.Width, context.Ellipsis), context.Style(ThemeToken.Warn));
        }
    }
}
