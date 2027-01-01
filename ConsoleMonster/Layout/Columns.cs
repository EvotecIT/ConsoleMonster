using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Rendering;

namespace ConsoleMonster.Layout {
    /// <summary>
    /// Places children side by side. Children in a row share their height, so panels line up instead of forming a
    /// staircase. When the width drops below the children's minimum widths the columns stack vertically instead of
    /// squeezing content unreadably.
    /// </summary>
    public sealed class Columns : IContainer, IContentOwner {
        private const int DefaultFractionMin = 16;
        private readonly List<IWidget> _children = new List<IWidget>();
        private readonly List<LayoutSize> _sizes = new List<LayoutSize>();

        /// <summary>Creates columns that share the width equally.</summary>
        /// <param name="children">The children.</param>
        public Columns(params IWidget[] children) {
            if (children != null) {
                foreach (IWidget child in children) {
                    Add(child);
                }
            }
        }

        /// <summary>Blank columns between children (default 1).</summary>
        public int Gap { get => _gap ?? 1; set => _gap = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)); }
        private int? _gap;

        private int EffectiveGap(int width, int maxHeight, RenderContext context) {
            int gap = _gap ?? LayoutSpacing.Gap(1, context, _children);
            if (_gap.HasValue || gap != 0) { return gap; }
            // A cramped panel falls back to bare content. Its declared border cannot separate these columns.
            int[] widths = ComputeWidths(width, maxHeight, 0, context);
            for (int i = 0; i < _children.Count; i++) {
                if (widths[i] < 2 || _children[i].MeasureChild(new Constraints(widths[i], maxHeight), context).Height < 2) { return 1; }
            }
            return 0;
        }

        /// <summary>
        /// Width below which the columns stack vertically. -1 (default) uses the sum of the children's minimum widths
        /// (fractions without a minimum count as 16 cells).
        /// </summary>
        public int CollapseBelow { get; set; } = -1;

        /// <inheritdoc />
        public IReadOnlyList<IWidget> Children => _children;

        /// <summary>Size specifications, parallel to <see cref="Children"/>.</summary>
        public IReadOnlyList<LayoutSize> Sizes => _sizes;

        /// <summary>Adds a child.</summary>
        /// <param name="child">The child.</param>
        /// <param name="size">Its width specification (default one equal fraction).</param>
        /// <returns>This instance.</returns>
        public Columns Add(IWidget child, LayoutSize? size = null) {
            _children.Add(child ?? throw new ArgumentNullException(nameof(child)));
            _sizes.Add(size ?? (child is Sized sized ? sized.ColumnSize : LayoutSize.Fraction()));
            return this;
        }

        void IContentOwner.ReplaceContent(IWidget[] content) { _children.Clear(); _sizes.Clear(); foreach (IWidget widget in content) { Add(widget); } }

        /// <inheritdoc />
        public Size Measure(Constraints constraints, RenderContext context) {
            int gap = EffectiveGap(constraints.MaxWidth, constraints.MaxHeight, context);
            if (IsCollapsed(constraints.MaxWidth, gap)) {
                int stackedHeight = 0;
                foreach (IWidget child in _children) {
                    stackedHeight += child.MeasureChild(new Constraints(constraints.MaxWidth, constraints.MaxHeight), context).Height;
                }
                return new Size(constraints.MaxWidth, constraints.IsHeightUnbounded ? stackedHeight : Math.Min(stackedHeight, constraints.MaxHeight));
            }
            int[] widths = ComputeWidths(constraints.MaxWidth, constraints.MaxHeight, gap, context);
            int height = 0;
            bool hasFraction = false;
            for (int i = 0; i < _children.Count; i++) {
                hasFraction |= _sizes[i].Kind == LayoutSizeKind.Fraction;
                if (widths[i] <= 0) {
                    continue;
                }
                height = Math.Max(height, _children[i].MeasureChild(new Constraints(widths[i], constraints.MaxHeight), context).Height);
            }
            int width = hasFraction ? constraints.MaxWidth : Math.Min(constraints.MaxWidth, TrackAllocator.Sum(widths) + (gap * Math.Max(0, _children.Count - 1)));
            return new Size(width, height);
        }

        /// <inheritdoc />
        public void Render(Region region, RenderContext context) {
            int gap = EffectiveGap(region.Width, region.Height, context);
            if (IsCollapsed(region.Width, gap)) {
                int y = 0;
                foreach (IWidget child in _children) {
                    int h = child.MeasureChild(new Constraints(region.Width, Math.Max(0, region.Height - y)), context).Height;
                    child.RenderChild(region.Sub(0, y, region.Width, h), context);
                    y += h;
                }
                return;
            }
            int[] widths = ComputeWidths(region.Width, region.Height, gap, context);
            if (LayoutNotes.IsRecording) {
                // The allocator offers fixed columns first, then each auto column what is left; fill columns take the rest.
                int offered = Math.Max(0, region.Width - gap * (_children.Count - 1));
                for (int i = 0; i < _children.Count; i++) { if (_sizes[i].Kind == LayoutSizeKind.Fixed) { offered -= widths[i]; } }
                for (int i = 0; i < _children.Count; i++) {
                    int offer = _sizes[i].Kind == LayoutSizeKind.Auto ? Math.Max(0, offered) : widths[i];
                    LayoutNotes.Record(_children[i], _sizes[i], _children[i].MeasureChild(new Constraints(offer, region.Height), context), new Size(widths[i], region.Height), false);
                    if (_sizes[i].Kind == LayoutSizeKind.Auto) { offered -= widths[i]; }
                }
            }
            int x = 0;
            for (int i = 0; i < _children.Count; i++) {
                if (widths[i] > 0) {
                    _children[i].RenderChild(region.Sub(x, 0, widths[i], region.Height), context);
                }
                x += widths[i] + gap;
            }
        }

        private bool IsCollapsed(int width, int gap) {
            if (_children.Count < 2) {
                return false;
            }
            int threshold = CollapseBelow;
            if (threshold < 0) {
                threshold = gap * (_children.Count - 1);
                foreach (LayoutSize spec in _sizes) {
                    threshold += spec.Kind == LayoutSizeKind.Fixed ? (int)spec.Value : (spec.Min > 0 ? spec.Min : (spec.Kind == LayoutSizeKind.Fraction ? DefaultFractionMin : 0));
                }
            }
            return width < threshold;
        }

        private int[] ComputeWidths(int width, int maxHeight, int gap, RenderContext context) {
            Func<int, int, int> measure = (index, remaining) => _children[index].MeasureChild(new Constraints(remaining, maxHeight), context).Width;
            return TrackAllocator.Allocate(width, _sizes, gap, measure, false);
        }
    }
}
