using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Widgets {
    public sealed partial class RunDashboard {
        private readonly List<RunDashboardSection> _sections = new List<RunDashboardSection>();

        /// <summary>The host's own sections, in the order they are drawn after the running work and the category map.</summary>
        public IList<RunDashboardSection> Sections => _sections;

        /// <summary>
        /// The most items that run at once (the worker count), or 0 (default) when unknown. When set, the running work reads
        /// "3 of 4 workers busy" and idle worker slots show as idle rows.
        /// </summary>
        public int Workers { get; set; }

        /// <summary>
        /// Whether the dashboard draws a category × target map: one row per item group and one cell per target, coloured by
        /// the worst outcome of the items there (default false). It suits runs that check each category on every target.
        /// </summary>
        public bool ShowMap { get; set; }

        /// <summary>Adds a section that shows a widget the host keeps up to date.</summary>
        /// <param name="title">The literal title, or an empty string for none.</param>
        /// <param name="content">The widget.</param>
        /// <param name="priority">How much it matters next to the dashboard's parts (see <see cref="RunDashboardSection.Priority"/>).</param>
        /// <returns>This instance.</returns>
        public RunDashboard Section(string title, IWidget content, int priority = 50) {
            _sections.Add(new RunDashboardSection(title, content) { Priority = priority });
            return this;
        }

        /// <summary>Adds a section built for each frame from the run's state, such as a score so far.</summary>
        /// <param name="title">The literal title, or an empty string for none.</param>
        /// <param name="build">Builds the widget from the snapshot the frame draws.</param>
        /// <param name="priority">How much it matters next to the dashboard's parts (see <see cref="RunDashboardSection.Priority"/>).</param>
        /// <returns>This instance.</returns>
        public RunDashboard Section(string title, Func<RunSnapshot, IWidget> build, int priority = 50) {
            _sections.Add(new RunDashboardSection(title, build) { Priority = priority });
            return this;
        }

        // A titled part of the tall layout: its body takes the rows the height budget gives it.
        private sealed class Block {
            internal Block(int priority, int order, int desired, int minimum, Func<int, IWidget> render, bool whole = false, bool pinned = false, bool titled = true) {
                Priority = priority; Order = order; Desired = desired; Minimum = minimum; Render = render; Whole = whole; Pinned = pinned;
                TitleRows = pinned || !titled ? 0 : 1;
            }
            // The rows its title takes: none for a pinned part (reserved first) or an untitled section.
            internal int TitleRows { get; }
            // A part shown only when this other part is not (the group rows stand in for a map that does not fit).
            internal Block? Instead { get; set; }
            // Whether the title row is reserved before any other part is placed.
            internal bool Pinned { get; }
            // Whether the body shows in full or not at all (the title stays).
            internal bool Whole { get; }
            internal int Priority { get; }
            internal int Order { get; }
            internal int Desired { get; }
            internal int Minimum { get; }
            internal Func<int, IWidget> Render { get; }
            internal int Body { get; set; } = -1;
        }

        // The parts between the totals and the pinned problems, highest priority first into the height that is left;
        // a part that cannot have its title and minimum rows is left out.
        private List<IWidget> Blocks(RunSnapshot snapshot, RunItemSnapshot[] running, RunItemSnapshot[] next, int spare, int width, RenderContext context) {
            List<Block> blocks = new List<Block>();
            int columns = width >= 100 ? 2 : 1;
            int slots = Math.Max(running.Length, Workers);
            blocks.Add(new Block(90, 0, (slots + columns - 1) / columns, 0, body => RunningRows(running, slots, columns, body, context), pinned: true));
            CellMap? map = ShowMap ? Map(snapshot) : null;
            Block? mapBlock = null;
            if (map != null) {
                int mapRows = map.Measure(new Constraints(width), context).Height;
                // Without room for at least one row of cells the map is left out, title and all, rather than showing a header.
                int mapMinimum = Math.Min(mapRows, map.MinimumHeight(width, context));
                string suffix = map.ColumnLabelSuffix;
                string mapTitle = "Checks by category" + context.Own(" · ") + map.RowLabels.Count + " categories, " + map.ColumnLabels.Count + " targets" + (suffix.Length > 0 ? context.Own(" · ") + suffix : string.Empty);
                mapBlock = new Block(70, 1, mapRows, mapMinimum, body => Titled(mapTitle, map, body));
                blocks.Add(mapBlock);
            }
            for (int i = 0; i < _sections.Count; i++) {
                RunDashboardSection section = _sections[i];
                IWidget content = section.Resolve(snapshot);
                int desired = content.Measure(new Constraints(width), context).Height;
                if (section.MaxHeight > 0) { desired = Math.Min(desired, section.MaxHeight); }
                blocks.Add(new Block(section.Priority, 2 + i, desired, Math.Min(1, desired), body => Titled(section.Title, content, body), titled: section.Title.Length > 0));
            }
            blocks.Add(new Block(20, 100, Math.Min(3, next.Length), 0, body => NextRows(next, body, context), pinned: true));
            IGrouping<string, RunItemSnapshot>[] groups = snapshot.Items.Where(i => i.Item.Group.Length > 0).GroupBy(i => i.Item.Group).ToArray();
            // The map's row labels carry each category's progress, so the group rows would repeat it; they show only when
            // the map is left out for lack of room.
            if (ShowGroups && groups.Length > 0) {
                blocks.Add(new Block(30, 101, groups.Length, 0, body => GroupRows(groups, body, context), whole: true) { Instead = mapBlock });
            }
            // The running and queued titles always keep their rows; then each part, by priority, takes its title and body.
            int remaining = spare;
            foreach (Block block in blocks.Where(b => b.Pinned)) {
                if (remaining >= 1) { block.Body = 0; remaining--; }
            }
            foreach (Block block in blocks.OrderByDescending(b => b.Priority).ThenBy(b => b.Order)) {
                int title = block.TitleRows;
                if (block.Pinned && block.Body < 0) { continue; }
                if (block.Instead != null && block.Instead.Body >= 0) { continue; }
                if (remaining < title + block.Minimum) { continue; }
                int body = block.Whole && remaining - title < block.Desired ? 0 : Math.Min(block.Desired, remaining - title);
                block.Body = body;
                remaining -= title + body;
            }
            List<IWidget> parts = blocks.Where(b => b.Body >= 0).OrderBy(b => b.Order).Select(b => b.Render(b.Body)).ToList();
            // A blank row before each part and before the pinned problems when the height allows all of them; gaps go first
            // when it is short, so the parts keep their rows.
            if (parts.Count == 0 || remaining < parts.Count + 1) { return parts; }
            List<IWidget> spaced = new List<IWidget>();
            foreach (IWidget part in parts) { spaced.Add(Line(string.Empty)); spaced.Add(part); }
            spaced.Add(Line(string.Empty));
            return spaced;
        }

        // One row per category, one cell per target: the worst outcome of the items there.
        private static CellMap? Map(RunSnapshot snapshot) {
            if (!snapshot.Items.Any(i => i.Item.Group.Length > 0 && i.Item.Target.Length > 0)) { return null; }
            CellMap map = new CellMap("run-map") { ShowLegend = false, SpinRunning = false, ShowColumnLabels = true };
            RunItemSnapshot[] mapped = snapshot.Items.Where(i => i.Item.Group.Length > 0 && i.Item.Target.Length > 0).ToArray();
            foreach (IGrouping<(string Group, string Target), RunItemSnapshot> cell in mapped.GroupBy(i => (i.Item.Group, i.Item.Target))) {
                map.Cell(cell.Key.Group, cell.Key.Target, Worst(cell.Select(i => i.Status)));
            }
            // Each row label ends with the category's progress ("Kerberos  4/6"), in place of the group rows.
            // Progress counts every item of the category, with or without a target, as the group rows would.
            Dictionary<string, string> progress = snapshot.Items.Where(i => i.Item.Group.Length > 0).GroupBy(i => i.Item.Group).ToDictionary(g => g.Key, g => g.Count(i => RunTracker.IsTerminal(i.Status)) + "/" + g.Count());
            int nameWidth = map.RowLabels.Max(name => Text.DisplayWidth.Measure(name));
            int progressWidth = progress.Values.Max(value => value.Length);
            for (int row = 0; row < map.RowLabels.Count; row++) {
                string name = map.RowLabels[row];
                map.RowLabels[row] = name + new string(' ', nameWidth - Text.DisplayWidth.Measure(name)) + "  " + progress[name].PadLeft(progressWidth);
            }
            return map;
        }

        // A cell shows its worst finished outcome; until something is wrong it shows that work is still going.
        internal static StatusKind Worst(IEnumerable<StatusKind> states) => StatusKinds.Worst(states);

        private IWidget RunningRows(RunItemSnapshot[] running, int slots, int columns, int body, RenderContext context) {
            string title = Workers > 0
                ? "Running now" + context.Own(" · ") + running.Length + " of " + Workers + " workers busy"
                : "Running now" + context.Own(" · ") + running.Length + " workers";
            List<IWidget> rows = new List<IWidget> { SectionTitle(title) };
            string spin = context.Glyphs.SpinnerFrames.Count == 0 ? context.Glyphs.StatusSymbol(StatusKind.Running) : context.Glyphs.SpinnerFrames[(int)(context.Tick % context.Glyphs.SpinnerFrames.Count)];
            RunItemSnapshot?[] cells = running.Cast<RunItemSnapshot?>().Concat(Enumerable.Repeat<RunItemSnapshot?>(null, Math.Max(0, slots - running.Length))).ToArray();
            for (int i = 0; i < body; i++) {
                rows.Add(new ActiveRow(cells.Skip(i * columns).Take(columns).ToArray(), spin, columns));
            }
            return new StackedRows(rows);
        }

        // The next items. The title counts every queued item, so the rows show items and no "+ N more" line repeats it.
        private static IWidget NextRows(RunItemSnapshot[] next, int body, RenderContext context) {
            List<IWidget> rows = new List<IWidget> { SectionTitle("Up next" + context.Own(" · ") + next.Length + " queued") };
            foreach (RunItemSnapshot item in next.Take(Math.Min(body, next.Length))) { rows.Add(Line("  " + ItemName(item, context), ThemeToken.Muted)); }
            return new StackedRows(rows);
        }

        private static IWidget GroupRows(IGrouping<string, RunItemSnapshot>[] groups, int body, RenderContext context) {
            List<IWidget> rows = new List<IWidget> { SectionTitle(body > 0 ? "Groups" : "Groups" + context.Own(" · ") + groups.Length + " categories") };
            foreach (IGrouping<string, RunItemSnapshot> group in groups.Take(body)) { rows.Add(new GroupRow(group.Key, group.ToArray())); }
            return new StackedRows(rows);
        }

        private static IWidget Titled(string title, IWidget content, int body) {
            List<IWidget> rows = new List<IWidget>();
            if (title.Length > 0) { rows.Add(SectionTitle(title)); }
            return new StackedRows(rows, content, body);
        }

        // One-row widgets, then an optional widget given a fixed number of rows.
        private sealed class StackedRows : IWidget {
            private readonly List<IWidget> _rows;
            private readonly IWidget? _content;
            private readonly int _contentRows;

            internal StackedRows(List<IWidget> rows, IWidget? content = null, int contentRows = 0) {
                _rows = rows; _content = content; _contentRows = content == null ? 0 : contentRows;
            }

            internal int Height => _rows.Count + _contentRows;

            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(Height, constraints.MaxHeight));

            public void Render(Region region, RenderContext context) {
                int y = 0;
                foreach (IWidget row in _rows) {
                    if (y >= region.Height) { return; }
                    row.Render(region.Sub(0, y++, region.Width, 1), context);
                }
                if (_content != null && _contentRows > 0 && y < region.Height) {
                    _content.Render(region.Sub(0, y, region.Width, Math.Min(_contentRows, region.Height - y)), context);
                }
            }
        }
    }
}
