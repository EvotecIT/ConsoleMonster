using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using PowerForge.Fluent;

namespace ConsoleMonster.Widgets {
    /// <summary>
    /// A full-screen board for a long run (an assessment, a test suite, a release pipeline) that reads at a glance: a
    /// header with the product's wordmark and a chart, the stage track, one lane per group with aligned counts, one cell
    /// per item, the running items with their full titles, a right rail of boxed panels, a row of insight panels and a
    /// footer. It draws a <see cref="RunTracker"/> with declared <see cref="RunItem"/>s, as <see cref="RunDashboard"/>
    /// does, and falls back to that dashboard below <see cref="MinimumWidth"/> × <see cref="MinimumHeight"/>.
    /// <para>Layout: from 140 columns the work area and the rail sit side by side; from 100 columns the panels move under
    /// the running work, highest priority first; from 80 columns a compact board keeps the lanes, the running work and the
    /// results. Panels drop out by priority when the height runs out; a panel is never cut and its title always shows.</para>
    /// </summary>
    public sealed partial class RunBoard : IWidget, IContainer {
        private readonly RunTracker _tracker;
        private readonly object _gate = new object();
        private readonly List<RunBoardPanel> _panels = new List<RunBoardPanel>();
        private readonly List<FooterSegment> _footer = new List<FooterSegment>();

        /// <summary>The narrowest terminal the board draws in (80 columns); below it the <see cref="Dashboard"/> draws the run.</summary>
        public const int MinimumWidth = 80;

        /// <summary>The shortest terminal the board draws in (24 rows); below it the <see cref="Dashboard"/> draws the run.</summary>
        public const int MinimumHeight = 24;

        /// <summary>Creates a board over a tracker with declared <see cref="RunItem"/> metadata.</summary>
        /// <param name="tracker">The shared run state.</param>
        public RunBoard(RunTracker tracker) : this(tracker, new RunDashboard(tracker)) {
        }

        internal RunBoard(RunTracker tracker, RunDashboard dashboard) {
            _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker));
            Dashboard = dashboard ?? throw new ArgumentNullException(nameof(dashboard));
            _title = dashboard.Title;
        }

        /// <summary>The dashboard that draws the run on a terminal smaller than the board needs, sharing its tracker and log.</summary>
        public RunDashboard Dashboard { get; }

        /// <summary>The run name, shown as literal text when there is no <see cref="Wordmark"/> and in the compact header.</summary>
        public string Title { get => _title; set { _title = value ?? string.Empty; Dashboard.Title = _title; } }
        private string _title = "Run";

        /// <summary>The product version under the wordmark (literal, for example "v1.0.0"), or null.</summary>
        public string? Version { get; set; }

        /// <summary>A literal subtitle under the wordmark (the target, the configuration), or null.</summary>
        public string? Subtitle { get; set; }

        /// <summary>
        /// The product's wordmark (a <see cref="Logo"/> or any widget up to five rows tall), or null for the title as text. A live
        /// widget set after the run has started joins the run's session in place of the previous wordmark.
        /// </summary>
        public IWidget? Wordmark { get => _wordmark; set { IWidget? previous = _wordmark; Change(value, previous, () => _wordmark = value, () => _wordmark = previous); } }
        private IWidget? _wordmark;

        /// <summary>
        /// Builds the chart beside the wordmark from the frame's snapshot, or null (default) for a histogram of the durations of
        /// finished items. Its caption shows the throughput and the longest item either way.
        /// </summary>
        [Fluent("HeaderChartBy")]
        public Func<RunSnapshot, IWidget>? HeaderChart { get; set; }

        /// <summary>
        /// The stage track drawn under the header (usually <see cref="Phases"/>), or null for none. A live stage track set
        /// after the run has started joins the run's session in place of the previous track, so updates by its widget ids
        /// reach the track that is drawn.
        /// </summary>
        public IWidget? Stages {
            get => _stages;
            set { IWidget? previous = _stages; Change(value, previous, () => _stages = value, () => _stages = previous); }
        }
        private IWidget? _stages;

        // Raised when a stage track, wordmark or panel widget is added (the second value is the widget it replaces), so a
        // running session can take in its live widgets and let go of the replaced ones the board no longer draws. The
        // session calls the third value to make the change on the board while it holds its update lookup, so a region
        // update on another thread cannot rebuild that lookup between the change and the registration.
        internal event Action<IWidget?, IWidget?, Action>? ContentChanged;

        // Changes a part the board draws; when the session rejects the new part (a widget id already in use), the old one stays.
        private void Change(IWidget? value, IWidget? previous, Action apply, Action undo) {
            bool applied = false;
            void Apply() { if (!applied) { apply(); applied = true; } }
            try { ContentChanged?.Invoke(value, previous, Apply); } catch { if (applied) { undo(); } throw; }
            Apply();
        }

        /// <summary>
        /// The most items that run at once (the worker count), or 0 (default) when unknown. When set, the running list reads
        /// "3 of 4 workers busy".
        /// </summary>
        public int Workers { get => Dashboard.Workers; set => Dashboard.Workers = value; }

        /// <summary>The plural word for the run's items in captions and titles (default "items"), for example "checks" or "tests".</summary>
        public string ItemsLabel { get; set; } = "items";

        /// <summary>The board's own panels and charts that show (default all).</summary>
        public RunBoardParts Parts { get; set; } = RunBoardParts.All;

        /// <summary>The host's panels, in the order they were added.</summary>
        public IReadOnlyList<RunBoardPanel> Panels { get { lock (_gate) { return _panels.ToArray(); } } }

        /// <summary>The host's footer links and hints, after the key hints.</summary>
        public IReadOnlyList<FooterSegment> Footer { get { lock (_gate) { return _footer.ToArray(); } } }

        /// <summary>
        /// Adds a panel. Safe while the board is drawn on another thread. Live widgets in the panel join the run's session,
        /// so updates by their widget ids reach them; a widget id another widget on the board already uses is rejected.
        /// </summary>
        /// <param name="panel">The panel.</param>
        /// <returns>This instance.</returns>
        public RunBoard Panel(RunBoardPanel panel) {
            if (panel == null) { throw new ArgumentNullException(nameof(panel)); }
            Change(panel.Content, null, () => { lock (_gate) { _panels.Add(panel); } }, () => { lock (_gate) { _panels.Remove(panel); } });
            return this;
        }

        /// <summary>Adds a panel that shows a widget the host keeps up to date.</summary>
        /// <param name="title">The literal title.</param>
        /// <param name="content">The widget.</param>
        /// <param name="placement">The right rail (default) or the insight row.</param>
        /// <param name="priority">How much it matters next to the other panels (see <see cref="RunBoardPanel.Priority"/>).</param>
        /// <returns>This instance.</returns>
        public RunBoard Panel(string title, IWidget content, RunBoardPlacement placement = RunBoardPlacement.Rail, int priority = 50) =>
            Panel(new RunBoardPanel(title, content) { Placement = placement, Priority = priority });

        /// <summary>Adds a panel built for each frame from the run's state.</summary>
        /// <param name="title">The literal title.</param>
        /// <param name="build">Builds the widget from the snapshot the frame draws.</param>
        /// <param name="placement">The right rail (default) or the insight row.</param>
        /// <param name="priority">How much it matters next to the other panels (see <see cref="RunBoardPanel.Priority"/>).</param>
        /// <returns>This instance.</returns>
        public RunBoard Panel(string title, Func<RunSnapshot, IWidget> build, RunBoardPlacement placement = RunBoardPlacement.Rail, int priority = 50) =>
            Panel(new RunBoardPanel(title, build) { Placement = placement, Priority = priority });

        /// <summary>Adds a footer entry: a link (OSC 8 where the terminal supports it) or, without a target, a hint.</summary>
        /// <param name="text">The literal text.</param>
        /// <param name="target">An http, https or mailto target, or null for plain text.</param>
        /// <returns>This instance.</returns>
        public RunBoard Link(string text, string? target = null) {
            lock (_gate) { _footer.Add(new FooterSegment(text ?? string.Empty, target)); }
            return this;
        }

        /// <inheritdoc />
        public IReadOnlyList<IWidget> Children {
            get {
                List<IWidget> children = new List<IWidget>(Dashboard.Children);
                if (Stages != null) { children.Add(Stages); }
                if (Wordmark != null) { children.Add(Wordmark); }
                foreach (RunBoardPanel panel in Panels) { if (panel.Content != null) { children.Add(panel.Content); } }
                return children;
            }
        }

        /// <summary>Takes the whole region it is given; without a height limit (an export of the whole block) it uses 40 rows.</summary>
        /// <param name="constraints">The constraints.</param>
        /// <param name="context">The render context.</param>
        /// <returns>The size.</returns>
        public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, constraints.IsHeightUnbounded ? 40 : constraints.MaxHeight);

        /// <inheritdoc />
        public void Render(Region region, RenderContext context) {
            if (region.Width <= 0 || region.Height <= 0) { return; }
            RunSnapshot snapshot = _tracker.Snapshot();
            if (region.Width < MinimumWidth || region.Height < MinimumHeight || (snapshot.Items.Count == 0 && snapshot.Total > 0)) {
                Dashboard.Render(region, context);
                return;
            }
            // The header bar's clock is the run's own, so a replay or a host clock shows the run's time.
            RenderContext clocked = context.WithClock(context.Tick, snapshot.Elapsed);
            Compose(new BoardFrame(snapshot, clocked), region.Width, region.Height, clocked).Render(region, clocked);
        }
    }
}
