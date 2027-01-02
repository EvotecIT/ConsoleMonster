using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Live {
    public sealed partial class LiveSession {
        // Validation follows accepted topology, which can be ahead of the render thread's adopted targets.
        // Topology, cell-capacity operations and high-level batches share this gate; other raw events remain lock-free.
        private readonly object _updateGate = new object();
        private Dictionary<string, ILiveTarget> _updateTargets = new Dictionary<string, ILiveTarget>(StringComparer.Ordinal);
        // A detached instance may return before its queue drains. Preserve its accepted state without rooting it.
        private readonly ConditionalWeakTable<RegionWidget, StrongBox<IWidget?>> _updateContent = new ConditionalWeakTable<RegionWidget, StrongBox<IWidget?>>();
        private readonly ConditionalWeakTable<CellMap, StrongBox<int>> _updateCellCounts = new ConditionalWeakTable<CellMap, StrongBox<int>>();
        private readonly ConditionalWeakTable<Phases, HashSet<string>> _updatePhaseKeys = new ConditionalWeakTable<Phases, HashSet<string>>();
        private readonly Dictionary<string, ILiveTarget> _additionalTargets = new Dictionary<string, ILiveTarget>(StringComparer.Ordinal);
        private bool _discovered;

        internal void ApplyUpdate(string widgetId, WidgetUpdate update) {
            lock (_updateGate) {
                if (!_updateTargets.TryGetValue(widgetId, out ILiveTarget? target)) {
                    throw new ConsoleUpdateException("ConsoleMonsterUnknownWidget", "Unknown WidgetId '" + widgetId + "'. Available targets: " + string.Join(", ", _updateTargets.Keys.OrderBy(x => x, StringComparer.Ordinal)) + ".");
                }
                int? count = target is CellMap cells ? ProjectedCount(cells) : (int?)null;
                IReadOnlyList<LiveEvent> events = ConsoleUpdate.Events(target, update, count, target is Phases phases ? PhaseKeys(phases) : null);
                // A full queue takes a whole update or none of it: new values must not appear under an old heading. The cells
                // of a map are separate updates of their own.
                if (events.Count < 2 || target is CellMap) { foreach (LiveEvent item in events) { Post(item); } }
                else { PostTogether(events); }
            }
        }

        private void PostTogether(IReadOnlyList<LiveEvent> events) {
            if (!TryReserve(events[0], events.Count)) { Interlocked.Add(ref _eventsDropped, events.Count); return; }
            int taken = 0;
            try {
                foreach (LiveEvent item in events) {
                    taken++;
                    if (!TryPost(item, reserved: true)) { Interlocked.Increment(ref _eventsDropped); }
                }
            } finally { Interlocked.Add(ref _queued, taken - events.Count); }
        }

        /// <summary>Finds a target like an update does, which includes widgets that are queued but not drawn yet.</summary>
        internal bool TryGetUpdateTarget(string widgetId, out ILiveTarget? target) {
            lock (_updateGate) { return _updateTargets.TryGetValue(widgetId, out target); }
        }

        // Phase creation, like cell capacity, follows admitted queue order rather than rendered state.
        private HashSet<string> PhaseKeys(Phases phases) {
            return _updatePhaseKeys.GetValue(phases, widget => new HashSet<string>(widget.Items.Select(phase => phase.Key), StringComparer.Ordinal));
        }

        private void ProjectPhaseKey(LiveEvent item) {
            if ((item.Operation == "add" || item.Operation == "insert" || item.Operation == "state") && item.Key != null
                && _updateTargets.TryGetValue(item.WidgetId, out ILiveTarget? target) && target is Phases phases) {
                PhaseKeys(phases).Add(item.Key);
            }
        }

        private int ProjectedCount(CellMap cells) => _updateCellCounts.TryGetValue(cells, out StrongBox<int>? projected) ? projected.Value : cells.Count;

        private IWidget? ProjectedContent(RegionWidget region) => _updateContent.TryGetValue(region, out StrongBox<IWidget?>? projected) ? projected.Value : region.Content;

        // The accepted queue, rather than the render thread's current state, determines available cell capacity.
        private void ProjectCellCount(LiveEvent item) {
            if (!_updateTargets.TryGetValue(item.WidgetId, out ILiveTarget? target) || !(target is CellMap cells)) { return; }
            int count = ProjectedCount(cells);
            if (item.Operation == "count" && !double.IsNaN(item.Value) && item.Value > 0) { count = (int)Math.Min(CellMap.MaxItems, item.Value); }
            else if (item.Operation == "add" && count < CellMap.MaxItems) { count++; }
            else if (item.Operation == "set" && int.TryParse(item.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) && index >= 0 && index < CellMap.MaxItems) { count = Math.Max(count, index + 1); }
            _updateCellCounts.GetValue(cells, _ => new StrongBox<int>()).Value = count;
        }

        // Called only after admission succeeds, under the same gate as enqueue, so a rejected publication cannot alter validation.
        private void ProjectContent(LiveEvent item) {
            if (!_updateTargets.TryGetValue(item.WidgetId, out ILiveTarget? target) || !(target is RegionWidget region)) { return; }
            // A text replacement, like a clear, leaves no child targets or region edges.
            IWidget? content = item.Operation == "clear" ? null : item.Payload as IWidget;
            region.ValidateContent(content, ProjectedContent);
            RebuildUpdateTargets(region, content);
            _updateContent.GetValue(region, _ => new StrongBox<IWidget?>()).Value = content;
        }

        // Rebuilds the update lookup from the layout as accepted: the drawn tree with queued region content in place of
        // what the regions draw now, plus independently registered targets. Called under the update gate.
        private void RebuildUpdateTargets(RegionWidget? replacing = null, IWidget? replacement = null) {
            var next = new Dictionary<string, ILiveTarget>(StringComparer.Ordinal);
            var visited = new HashSet<IWidget>(Values.ValueShaper.ReferenceIdentity.Instance);
            void Visit(IWidget widget) {
                if (!visited.Add(widget)) { return; }
                if (widget is ILiveTarget live && live.WidgetId != "$log") { next[live.WidgetId] = live; }
                if (widget is RegionWidget slot) {
                    IWidget? content = ReferenceEquals(slot, replacing) ? replacement : ProjectedContent(slot);
                    if (content != null) { Visit(content); }
                } else if (widget is IContainer container) {
                    foreach (IWidget child in container.Children) { Visit(child); }
                }
            }
            Visit(_root);
            foreach (KeyValuePair<string, ILiveTarget> additional in _additionalTargets) {
                if (additional.Value is IWidget widget) { Visit(widget); }
                else { next[additional.Key] = additional.Value; }
            }
            foreach (Phases current in next.Values.OfType<Phases>()) { PhaseKeys(current); }
            _updateTargets = next;
        }
    }
}
