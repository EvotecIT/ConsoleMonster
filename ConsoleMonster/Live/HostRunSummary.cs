using System;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;

namespace ConsoleMonster.Live {
    // A host's own run summary: built once, from the final snapshot, when the session prints it.
    internal sealed class HostRunSummary : IWidget {
        private readonly RunTracker _tracker;
        private readonly Func<RunSnapshot, IWidget> _build;
        private IWidget? _built;

        internal HostRunSummary(RunTracker tracker, Func<RunSnapshot, IWidget> build) { _tracker = tracker; _build = build; }

        private IWidget Built => _built ??= _build(_tracker.Snapshot()) ?? throw new InvalidOperationException("The run summary callback returned no widget; set ShowSummary to false for none.");

        public Size Measure(Constraints constraints, RenderContext context) => Built.Measure(constraints, context);

        public void Render(Region region, RenderContext context) => Built.Render(region, context);
    }
}
