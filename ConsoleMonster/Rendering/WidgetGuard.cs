using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Rendering {
    /// <summary>The widgets that threw while one frame was drawn.</summary>
    internal sealed class WidgetFailures {
        private readonly List<KeyValuePair<IWidget, Exception>> _measured = new List<KeyValuePair<IWidget, Exception>>();

        /// <summary>The most recent exception, or null when every widget was drawn.</summary>
        internal Exception? Last { get; private set; }

        internal void Report(Exception ex) => Last = ex;

        internal void ReportMeasure(IWidget widget, Exception ex) {
            Last = ex;
            if (Measured(widget) == null) { _measured.Add(new KeyValuePair<IWidget, Exception>(widget, ex)); }
        }

        /// <summary>The widget fits after all: containers may try several sizes, and the last one counts.</summary>
        internal void MeasuredWell(IWidget widget) => _measured.RemoveAll(failure => ReferenceEquals(failure.Key, widget));

        /// <summary>What the widget threw when it was last measured for this frame, or null.</summary>
        internal Exception? Measured(IWidget widget) {
            foreach (KeyValuePair<IWidget, Exception> failure in _measured) {
                if (ReferenceEquals(failure.Key, widget)) { return failure.Value; }
            }
            return null;
        }
    }

    /// <summary>
    /// How containers draw their children. In a live frame a child that throws is replaced by a one-line note in its own area
    /// and reported, so the rest of the frame stays. Elsewhere the exception reaches the caller.
    /// </summary>
    internal static class WidgetGuard {
        internal static Size MeasureChild(this IWidget child, Constraints constraints, RenderContext context) {
            WidgetFailures? failures = context.Failures;
            if (failures == null) {
                return child.Measure(constraints, context);
            }
            try {
                Size size = child.Measure(constraints, context);
                failures.MeasuredWell(child);
                return size;
            } catch (Exception ex) {
                failures.ReportMeasure(child, ex);
                // Room for the note and no more: the widgets beside it need theirs. Its area is not known yet, so allow for the
                // size it will name.
                int width = DisplayWidth.Measure(Note(Math.Min(constraints.MaxWidth, 999), 99, context, ex), context.Profile.WidthProfile);
                return new Size(Math.Min(width, constraints.MaxWidth), Math.Min(1, constraints.MaxHeight));
            }
        }

        internal static void RenderChild(this IWidget child, Region region, RenderContext context) {
            WidgetFailures? failures = context.Failures;
            if (failures == null) {
                child.Render(region, context);
                return;
            }
            // Its area was sized for the note, not for what it would draw now.
            if (failures.Measured(child) is Exception measured) {
                WriteNote(region, context, measured);
                return;
            }
            try {
                child.Render(region, context);
            } catch (Exception ex) {
                failures.Report(ex);
                region.Fill(Style.Plain);
                WriteNote(region, context, ex);
            }
        }

        /// <summary>Draws a layer over others: when it throws, they come back and only the note's row covers them.</summary>
        internal static void RenderOverlay(this IWidget layer, Region region, RenderContext context, WidgetFailures failures) {
            Exception? failure = failures.Measured(layer);
            if (failure == null) {
                // Whole rows: a wide glyph may straddle the edge of the area.
                Cell[] below = region.Buffer.SaveRows(region.Bounds.Y, region.Height);
                try {
                    layer.Render(region, context);
                    return;
                } catch (Exception ex) {
                    failures.Report(ex);
                    failure = ex;
                    region.Buffer.RestoreRows(region.Bounds.Y, below);
                }
            }
            WriteNote(region, context, failure);
        }

        /// <summary>Writes the note on the first row of an area.</summary>
        internal static void WriteNote(Region region, RenderContext context, Exception ex) {
            region.Write(0, 0, TextWrapper.Truncate(Note(region.Width, region.Height, context, ex), region.Width, context.Ellipsis), context.Style(ThemeToken.Warn));
        }

        private static string Note(int width, int height, RenderContext context, Exception ex) => Localization.WidgetLabels.Format(context.Labels.RenderError,
            width.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture), ex.GetType().Name);
    }
}
