using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;

namespace ConsoleMonster.Widgets {
    /// <summary>
    /// A named place in a layout whose widget can be replaced while a live session runs: put it anywhere (inside a panel,
    /// a column, a dashboard), then swap its content with <see cref="LiveSession.Region"/> or a <see cref="RegionHandle"/>.
    /// The swap goes through the session's update queue, so it is thread-safe and lands between frames; the surrounding
    /// layout is recomposed and the existing cell diff writes only changed cells. Live widgets inside the new content are registered with the
    /// session under their names, replacing widgets of the same name.
    /// Live operations: <c>set</c> (Payload = the new widget), <c>clear</c>.
    /// </summary>
    public sealed class RegionWidget : LiveWidget, IContainer, IContentOwner {
        private IWidget _child;

        /// <summary>Creates a slot.</summary>
        /// <param name="widgetId">The live name the slot is addressed by.</param>
        /// <param name="content">The first content, or null for an empty slot.</param>
        public RegionWidget(string widgetId, IWidget? content = null) : base(widgetId) {
            _child = content ?? Empty.Instance;
        }

        /// <summary>The current content.</summary>
        public IWidget Content => _child;

        /// <inheritdoc />
        public IReadOnlyList<IWidget> Children => new[] { _child };

        void IContentOwner.ReplaceContent(IWidget[] content) => Set(ContentBuilder.Compose(content));

        /// <summary>A handle that replaces the content through a dispatcher (a live session).</summary>
        /// <param name="dispatcher">The dispatcher.</param>
        /// <returns>The handle.</returns>
        public RegionHandle Handle(ILiveDispatcher dispatcher) => new RegionHandle(dispatcher, WidgetId);

        /// <summary>Replaces the content directly (not thread-safe; use a handle while a session runs).</summary>
        /// <param name="content">The new content, or null to empty the slot.</param>
        /// <exception cref="ConsoleUpdateException">The new content would make the layout cyclic.</exception>
        public void Set(IWidget? content) {
            ValidateContent(content);
            _child = content ?? Empty.Instance;
        }

        // Sharing a child across branches is valid. Only an ancestor on the current path creates a cycle.
        internal void ValidateContent(IWidget? content, Func<RegionWidget, IWidget?>? projected = null) {
            if (!(content is IContainer)) { return; }
            var path = new HashSet<IWidget>(Values.ValueShaper.ReferenceIdentity.Instance) { this };
            var completed = new HashSet<IWidget>(Values.ValueShaper.ReferenceIdentity.Instance);
            void Visit(IWidget? widget) {
                if (!(widget is IContainer container) || completed.Contains(widget)) { return; }
                if (!path.Add(widget)) {
                    throw new ConsoleUpdateException("ConsoleMonsterRegionCycle", "Setting region '" + WidgetId + "' would create a cycle in the widget layout.");
                }
                if (widget is RegionWidget slot && projected != null) {
                    Visit(projected(slot));
                } else {
                    foreach (IWidget child in container.Children) { Visit(child); }
                }
                path.Remove(widget);
                completed.Add(widget);
            }
            Visit(content);
        }

        /// <inheritdoc />
        public override void Apply(LiveEvent liveEvent) {
            switch (liveEvent.Operation) {
                case "set":
                    if (liveEvent.Payload is IWidget widget) {
                        Set(widget);
                    } else if (liveEvent.Text != null) {
                        // A recording replays the text form of the content.
                        _child = TextBlock.FromMarkup(liveEvent.Text);
                    }
                    break;
                case "clear":
                    _child = Empty.Instance;
                    break;
            }
        }

        /// <inheritdoc />
        public override Size Measure(Constraints constraints, RenderContext context) => _child.Measure(constraints, context);

        /// <inheritdoc />
        public override void Render(Region region, RenderContext context) {
            RenderedWidth = region.Width;
            RenderedHeight = region.Height;
            _child.Render(region, context);
        }

        /// <summary>The width of the last render (0 before the first), used to snapshot the content for recordings.</summary>
        internal int RenderedWidth { get; private set; }

        /// <summary>The height of the last render (0 before the first).</summary>
        internal int RenderedHeight { get; private set; }

        private sealed class Empty : IWidget {
            internal static readonly Empty Instance = new Empty();

            public Size Measure(Constraints constraints, RenderContext context) => new Size(0, 0);

            public void Render(Region region, RenderContext context) {
            }
        }
    }

    /// <summary>Replaces the content of a <see cref="RegionWidget"/> through the live session's update queue (thread-safe).</summary>
    public sealed class RegionHandle : LiveHandle {
        /// <summary>Creates a handle.</summary>
        /// <param name="dispatcher">The dispatcher (a live session).</param>
        /// <param name="widgetId">The slot name.</param>
        public RegionHandle(ILiveDispatcher dispatcher, string widgetId) : base(dispatcher, widgetId) {
        }

        /// <summary>Shows <paramref name="widget"/> in the slot from the next frame on.</summary>
        /// <param name="widget">The new content.</param>
        public void Set(IWidget widget) => Update(new WidgetUpdate { Content = widget ?? throw new ArgumentNullException(nameof(widget)) });

        /// <summary>Shows <paramref name="widget"/> in the slot (same as <see cref="Set"/>).</summary>
        /// <param name="widget">The new content.</param>
        public void Replace(IWidget widget) => Set(widget);

        /// <summary>Empties the slot.</summary>
        public void Clear() => Update(new WidgetUpdate { Content = null });
    }
}
