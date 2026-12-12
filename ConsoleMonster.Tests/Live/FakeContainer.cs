using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;

namespace ConsoleMonster.Tests.Live {
    internal sealed class FakeContainer : IContainer {
        private readonly IWidget[] _children;
        internal FakeContainer(params IWidget[] children) { _children = children; }

        internal int ChildReads { get; private set; }

        public IReadOnlyList<IWidget> Children {
            get { ChildReads++; return _children; }
        }

        public Size Measure(Constraints constraints, RenderContext context) => new Size(1, 1);

        public void Render(Region region, RenderContext context) {
            foreach (IWidget child in Children) { child.Render(region, context); }
        }
    }
}
