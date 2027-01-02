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
        // to compact ones when they would leave the plot fewer than four columns, then the unit goes, then the labels. Two
        // different ends never get the same label.
        internal static string[] EndLabels(double min, double max, string? unit, Func<double, string>? format, int width, System.Globalization.CultureInfo culture) {
            bool Leaves(string[] labels, int columns) => width - 1 - Math.Max(DisplayWidth.Measure(labels[0]), DisplayWidth.Measure(labels[1])) >= columns;
            string[] With(string[] labels) => Array.ConvertAll(labels, label => label + (unit ?? string.Empty));
            string[] none = { string.Empty, string.Empty };
            if (format != null) {
                string[] own = { format(min), format(max) };
                return own[0] != own[1] && Leaves(own, 1) ? own : none;
            }
            if (NumberFormat.IsBytes(unit)) {
                string[] sizes = { NumberFormat.WithUnit(min, unit, culture), NumberFormat.WithUnit(max, unit, culture) };
                if (sizes[0] != sizes[1]) { return Leaves(sizes, 1) ? sizes : none; }
            }
            string[] precise = NumberFormat.Ticks(min, max);
            string[] compact = { NumberFormat.Compact(min), NumberFormat.Compact(max) };
            bool distinct = compact[0] != compact[1];
            return Leaves(With(precise), 4) ? With(precise)
                : distinct && Leaves(With(compact), 1) ? With(compact)
                : distinct && Leaves(compact, 1) ? compact
                : !distinct && Leaves(precise, 2) ? precise : none;
        }

        // The widest of some texts that fits, or none: a number that lost its end reads as another number.
        internal static string Fitting(int width, params string[] texts) =>
            Array.Find(texts, text => DisplayWidth.Measure(text) <= width) ?? string.Empty;

        // A label that starts with a number is left out when it does not fit; other text is shortened.
        private static string Shortened(string label, int width, RenderContext context) =>
            label.Length > 0 && (char.IsDigit(label[0]) || label.Length > 1 && !char.IsLetter(label[0]) && char.IsDigit(label[1]))
                ? Fitting(width, label) : TextWrapper.Truncate(label, width, context.Ellipsis);

        internal static void Draw(Region region, int row, int x, int width, IList<string> labels, int count, RenderContext context) {
            int start = 0;
            int last = count - 1;
            if (width <= 0 || last < 0) return;
            string Label(int index) => index < labels.Count ? labels[index] : string.Empty;
            string firstText = Shortened(Label(start), width, context);
            string lastText = Shortened(Label(last), width, context);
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
