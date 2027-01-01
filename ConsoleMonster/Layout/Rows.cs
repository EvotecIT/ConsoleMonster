using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Rendering;

namespace ConsoleMonster.Layout {
    /// <summary>
    /// Stacks children vertically. In print-once output every child gets its measured height; in a live frame,
    /// <see cref="LayoutSize.Fraction(double, int)"/> rows share the height left after fixed and auto rows (for example a
    /// log region that fills the bottom of the screen). Fraction rows are measured after the fixed and auto rows, so under a
    /// height limit an earlier fraction row (a long step list) takes only what the rows after it leave.
    /// </summary>
    public sealed class Rows : IContainer, IContentOwner {
        private readonly List<IWidget> _children = new List<IWidget>();
        private readonly List<LayoutSize> _sizes = new List<LayoutSize>();

        /// <summary>Creates rows from children sized to their content.</summary>
        /// <param name="children">The children.</param>
        public Rows(params IWidget[] children) {
            if (children != null) {
                foreach (IWidget child in children) {
                    Add(child);
                }
            }
        }

        /// <summary>Blank rows between children.</summary>
        public int Gap { get => _gap; set => _gap = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)); }
        private int _gap;

        /// <summary>
        /// Whether rows that do not fit shrink and then leave whole, lowest <see cref="Prioritized.Priority"/> first (default
        /// false: the last rows are cut). With it on, a <see cref="Prioritized"/> child shrinks toward its minimum height and
        /// is left out when even the minimums do not fit, so it is never given less than its minimum; the height left over
        /// goes back to the highest priorities first. Other children always stay.
        /// </summary>
        public bool DropByPriority { get; set; }

        // Rows made from a container's several content children; the container's own Gap governs them.
        internal bool ComposedContent { get; set; }

        /// <inheritdoc />
        public IReadOnlyList<IWidget> Children => _children;

        /// <summary>Size specifications, parallel to <see cref="Children"/>.</summary>
        public IReadOnlyList<LayoutSize> Sizes => _sizes;

        /// <summary>Adds a child.</summary>
        /// <param name="child">The child.</param>
        /// <param name="size">Its height specification (default auto).</param>
        /// <returns>This instance.</returns>
        public Rows Add(IWidget child, LayoutSize? size = null) {
            _children.Add(child ?? throw new ArgumentNullException(nameof(child)));
            _sizes.Add(size ?? (child is Sized sized ? sized.LayoutSize : LayoutSize.Auto));
            return this;
        }

        void IContentOwner.ReplaceContent(IWidget[] content) { _children.Clear(); _sizes.Clear(); foreach (IWidget widget in content) { Add(widget); } }

        /// <inheritdoc />
        public Size Measure(Constraints constraints, RenderContext context) {
            int width = 0;
            int height = Gap * Math.Max(0, _children.Count - 1);
            // Fixed and auto rows first, then fraction rows with the height left, as in Render.
            for (int pass = 0; pass < 2; pass++) {
                for (int i = 0; i < _children.Count; i++) {
                    LayoutSize spec = _sizes[i];
                    if ((spec.Kind == LayoutSizeKind.Fraction) != (pass == 1)) { continue; }
                    int available = constraints.IsHeightUnbounded ? Constraints.Unbounded : Math.Max(0, constraints.MaxHeight - height);
                    Size size = _children[i].MeasureChild(new Constraints(constraints.MaxWidth, spec.Kind == LayoutSizeKind.Fixed ? (int)spec.Value : available), context);
                    width = Math.Max(width, size.Width);
                    height += spec.Kind == LayoutSizeKind.Fixed ? (int)spec.Value : Math.Max(spec.Min, size.Height);
                }
            }
            if (!constraints.IsHeightUnbounded) {
                height = Math.Min(height, constraints.MaxHeight);
            }
            return new Size(Math.Min(width, constraints.MaxWidth), height);
        }

        /// <inheritdoc />
        public void Render(Region region, RenderContext context) {
            if (DropByPriority) {
                Rows? kept = KeptRows(region.Width, region.Height, context);
                if (kept != null) { kept.Render(region, context); return; }
            }
            int[] heights = ComputeHeights(region.Width, region.Height, context);
            if (LayoutNotes.IsRecording) {
                for (int i = 0; i < _children.Count; i++) {
                    LayoutNotes.Record(_children[i], _sizes[i], _children[i].MeasureChild(new Constraints(region.Width), context), new Size(region.Width, heights[i]), true);
                }
            }
            int y = 0;
            for (int i = 0; i < _children.Count; i++) {
                if (heights[i] > 0) {
                    _children[i].RenderChild(region.Sub(0, y, region.Width, heights[i]), context);
                }
                y += heights[i] + Gap;
            }
        }

        // The rows that fit, or null when every row fits as it is. Prioritized rows first shrink toward their minimum height;
        // when even the minimums do not fit, the lowest priority leaves whole. The height left over goes back to the kept
        // prioritized rows, highest priority first, up to what they measure, and the fractions share the rest.
        private Rows? KeptRows(int width, int height, RenderContext context) {
            int count = _children.Count;
            int[] minimum = new int[count];
            int[] natural = new int[count];
            bool raised = false;
            for (int i = 0; i < count; i++) {
                LayoutSize spec = _sizes[i];
                int least = _children[i] is Prioritized prioritized ? prioritized.MinimumSize.Height : 0;
                int measured = _children[i].MeasureChild(new Constraints(width, Constraints.Unbounded), context).Height;
                switch (spec.Kind) {
                    case LayoutSizeKind.Fixed: minimum[i] = natural[i] = Math.Max((int)spec.Value, least); break;
                    case LayoutSizeKind.Fraction:
                        minimum[i] = natural[i] = Math.Max(spec.Min, least);
                        raised |= least > spec.Min;
                        break;
                    default:
                        natural[i] = Math.Max(measured, least);
                        raised |= natural[i] > measured;
                        minimum[i] = _children[i] is Prioritized ? Math.Min(natural[i], least > 0 ? least : natural[i]) : natural[i];
                        break;
                }
            }
            List<int> kept = new List<int>();
            for (int i = 0; i < count; i++) { kept.Add(i); }
            int Sum(int[] heights) => kept.Sum(i => heights[i]) + Gap * Math.Max(0, kept.Count - 1);
            // A row that measures less than its minimum still gets the minimum, so the plain layout is used only when none does.
            if (!raised && Sum(natural) <= height && kept.All(i => _sizes[i].Kind != LayoutSizeKind.Fixed || natural[i] == (int)_sizes[i].Value)) { return null; }
            while (Sum(minimum) > height) {
                int lowest = -1;
                foreach (int i in kept) {
                    if (_children[i] is Prioritized candidate && (lowest < 0 || candidate.Priority < ((Prioritized)_children[lowest]).Priority)) { lowest = i; }
                }
                if (lowest < 0) { break; }
                kept.Remove(lowest);
            }
            int spare = height - Sum(minimum);
            int[] given = (int[])minimum.Clone();
            foreach (int i in kept.Where(i => _children[i] is Prioritized && _sizes[i].Kind == LayoutSizeKind.Auto).OrderByDescending(i => ((Prioritized)_children[i]).Priority)) {
                int grow = Math.Max(0, Math.Min(spare, natural[i] - given[i]));
                given[i] += grow;
                spare -= grow;
            }
            Rows rows = new Rows { Gap = Gap };
            foreach (int i in kept) {
                LayoutSize spec = _sizes[i];
                bool sized = (_children[i] is Prioritized && spec.Kind == LayoutSizeKind.Auto) || spec.Kind == LayoutSizeKind.Fixed;
                // A prioritized fraction keeps its minimum as the track's minimum, so the allocator cannot draw it shorter.
                rows.Add(_children[i], sized ? LayoutSize.Fixed(given[i]) : spec.Kind == LayoutSizeKind.Fraction ? LayoutSize.Fraction(spec.Value, minimum[i]) : spec);
            }
            return rows;
        }

        private int[] ComputeHeights(int width, int height, RenderContext context) {
            Func<int, int, int> measure = (index, remaining) => _children[index].MeasureChild(new Constraints(width, remaining), context).Height;
            int[] natural = TrackAllocator.Allocate(height, _sizes, Gap, measure, true);
            int used = TrackAllocator.Sum(natural) + (Gap * Math.Max(0, _children.Count - 1));
            int extra = height - used;
            if (extra <= 0) {
                return natural;
            }
            double weights = 0;
            for (int i = 0; i < _sizes.Count; i++) {
                if (_sizes[i].Kind == LayoutSizeKind.Fraction) {
                    weights += _sizes[i].Value;
                }
            }
            if (weights <= 0) {
                return natural;
            }
            int given = 0;
            int last = -1;
            for (int i = 0; i < _sizes.Count; i++) {
                if (_sizes[i].Kind != LayoutSizeKind.Fraction) {
                    continue;
                }
                int share = (int)Math.Floor(extra * (_sizes[i].Value / weights));
                natural[i] += share;
                given += share;
                last = i;
            }
            if (last >= 0) {
                natural[last] += extra - given;
            }
            return natural;
        }
    }
}
