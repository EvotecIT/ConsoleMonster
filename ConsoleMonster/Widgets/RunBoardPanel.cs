using System;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;

namespace ConsoleMonster.Widgets {
    /// <summary>Where a <see cref="RunBoardPanel"/> goes on a wide <see cref="RunBoard"/>.</summary>
    public enum RunBoardPlacement {
        /// <summary>The right rail: panels stacked top to bottom beside the work area (default).</summary>
        Rail = 0,

        /// <summary>The insight row: panels side by side under the running work.</summary>
        Insights = 1
    }

    /// <summary>The board's own panels and charts, to turn off ones a run has no use for.</summary>
    [Flags]
    public enum RunBoardParts {
        /// <summary>No built-in panel.</summary>
        None = 0,

        /// <summary>Results: a stacked bar of the outcomes so far with a legend of counts and percentages.</summary>
        Results = 1,

        /// <summary>Failed by severity: one bar per <see cref="Styling.Severity"/> of the failed items.</summary>
        Severity = 2,

        /// <summary>Slowest so far: the finished items that took longest.</summary>
        Slowest = 4,

        /// <summary>Fix first: the problems, worst outcome and severity first.</summary>
        FixFirst = 8,

        /// <summary>Pass rate so far: a line of the share of finished items that passed, from the first to the latest.</summary>
        PassRate = 16,

        /// <summary>Time per item: a scatter of each finished item's duration in the order it finished, coloured by outcome.</summary>
        TimePerItem = 32,

        /// <summary>The header chart: a histogram of the durations of finished items.</summary>
        Durations = 64,

        /// <summary>The strip of cells coloured by outcome: one per item, or the worst of a few neighbours when a long run does not fit.</summary>
        Cells = 128,

        /// <summary>Every built-in part (default).</summary>
        All = Results | Severity | Slowest | FixFirst | PassRate | TimePerItem | Durations | Cells
    }

    /// <summary>
    /// A titled, boxed panel on a <see cref="RunBoard"/>: any widget, in the right rail or the insight row. The board fits
    /// panels into its height by <see cref="Priority"/>: lower priorities shrink to <see cref="MinHeight"/> first, then drop
    /// out whole, so a panel is never cut or shown without its title.
    /// </summary>
    public sealed class RunBoardPanel {
        private readonly IWidget? _content;
        private readonly Func<RunSnapshot, IWidget>? _build;

        /// <summary>Creates a panel that shows a widget the host keeps up to date.</summary>
        /// <param name="title">The literal title, drawn in the top border.</param>
        /// <param name="content">The widget.</param>
        public RunBoardPanel(string title, IWidget content) {
            Title = title ?? string.Empty;
            _content = content ?? throw new ArgumentNullException(nameof(content));
        }

        /// <summary>Creates a panel built for each frame from the run's state.</summary>
        /// <param name="title">The literal title, drawn in the top border.</param>
        /// <param name="build">Builds the widget from the snapshot the frame draws.</param>
        public RunBoardPanel(string title, Func<RunSnapshot, IWidget> build) {
            Title = title ?? string.Empty;
            _build = build ?? throw new ArgumentNullException(nameof(build));
        }

        /// <summary>The literal title, drawn in the top border.</summary>
        public string Title { get; }

        /// <summary>Literal text on the right of the top border (a count, a time), or null for none.</summary>
        public string? Caption { get; set; }

        /// <summary>Where the panel goes on a wide board (default the right rail). Narrower boards place panels by priority.</summary>
        public RunBoardPlacement Placement { get; set; }

        /// <summary>
        /// How much the panel matters next to the others (default 50). The built-in panels use Results 95, Fix first 80,
        /// Failed by severity 70, Pass rate 60, Time per item 55 and Slowest so far 40.
        /// </summary>
        public int Priority { get; set; } = 50;

        /// <summary>Where the panel is drawn among the others in its place (default 100: after the built-in panels, which use 10 to 50).</summary>
        public int Order { get; set; } = 100;

        /// <summary>
        /// The fewest content rows the panel is shown with, for content that reads in part, such as a list; or 0 (default)
        /// to show the whole content or nothing. With less room the panel drops out.
        /// </summary>
        public int MinHeight { get; set; }

        /// <summary>The most content rows the panel takes (default 0: as many as its content measures).</summary>
        public int MaxHeight { get; set; }

        /// <summary>The widget a static panel shows, or null for one built per frame.</summary>
        public IWidget? Content => _content;

        internal IWidget Resolve(RunSnapshot snapshot) => _content ?? _build!(snapshot);
    }
}
