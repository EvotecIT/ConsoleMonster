using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    // Sparse labels share the plot's coordinates; endpoints have priority over the midpoint when space is short.
    internal static class ChartAxis {
        // The ends of a value axis. A fixed end always holds; the other comes from the data, or lies one unit away when the
        // data is all on the far side. Without data, pass a minimum above the maximum.
        internal static void Range(ref double min, ref double max, double? fixedMinimum, double? fixedMaximum) {
            bool hasMinimum = fixedMinimum.HasValue && NumberFormat.IsFinite(fixedMinimum.Value);
            bool hasMaximum = fixedMaximum.HasValue && NumberFormat.IsFinite(fixedMaximum.Value);
            if (min > max) { min = 0; max = 1; }
            min = hasMinimum ? fixedMinimum!.Value : Math.Min(0, min);
            if (hasMaximum) { max = fixedMaximum!.Value; }
            if (max > min) { return; }
            if (hasMaximum && !hasMinimum) { min = max - 1; } else { max = min + 1; }
        }

        // The bottom and top labels of a value axis beside a plot, in a region of the given width. Labels with more digits give way
        // to compact ones when they would leave the plot fewer than four columns, then the unit goes, then the labels.
        internal static string[] EndLabels(double min, double max, string? unit, Func<double, string>? format, int width) {
            bool Leaves(string[] labels, int columns) => width - 1 - Math.Max(DisplayWidth.Measure(labels[0]), DisplayWidth.Measure(labels[1])) >= columns;
            string[] With(string[] labels) => Array.ConvertAll(labels, label => label + (unit ?? string.Empty));
            string[] compact = { NumberFormat.Compact(min), NumberFormat.Compact(max) };
            if (format != null) {
                string[] own = { format(min), format(max) };
                return Leaves(own, 1) ? own : new[] { string.Empty, string.Empty };
            } else {
                string[] precise = With(NumberFormat.Ticks(min, max));
                if (Leaves(precise, 4)) { return precise; }
                if (Leaves(With(compact), 1)) { return With(compact); }
            }
            return Leaves(compact, 1) ? compact : new[] { string.Empty, string.Empty };
        }

        internal static void Draw(Region region, int row, int x, int width, IList<string> labels, int count, RenderContext context) {
            int start = 0;
            int last = count - 1;
            if (width <= 0 || last < 0) return;
            string Label(int index) => index < labels.Count ? labels[index] : string.Empty;
            string firstText = TextWrapper.Truncate(Label(start), width, context.Ellipsis);
            string lastText = TextWrapper.Truncate(Label(last), width, context.Ellipsis);
            Style style = context.Style(ThemeToken.Muted);
            int firstEnd = region.Write(x, row, firstText, style);
            int end = x + width;
            int lastX = Math.Max(x, end - DisplayWidth.Measure(lastText));
            if (last > start && lastX > firstEnd) region.Write(lastX, row, lastText, style);
            int middle = start + (last - start + 1) / 2;
            if (middle == start || middle == last) return;
            string text = Label(middle);
            int at = x + (int)((long)middle * (width - 1) / Math.Max(1, last)) - DisplayWidth.Measure(text) / 2;
            if (at > firstEnd && at + DisplayWidth.Measure(text) < lastX) region.Write(at, row, text, style);
        }
    }
}
