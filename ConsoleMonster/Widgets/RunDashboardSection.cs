using System;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;

namespace ConsoleMonster.Widgets {
    /// <summary>
    /// A section a host adds to a <see cref="RunDashboard"/> (any widget under a title), such as a score so far or a
    /// distribution of findings. The dashboard fits it into its height with its own parts by <see cref="Priority"/>: when
    /// the height runs out, lower priorities shrink first and then drop out.
    /// </summary>
    public sealed class RunDashboardSection {
        private readonly IWidget? _content;
        private readonly Func<RunSnapshot, IWidget>? _build;

        /// <summary>Creates a section that shows a widget the host keeps up to date.</summary>
        /// <param name="title">The literal title, or an empty string for none.</param>
        /// <param name="content">The widget.</param>
        public RunDashboardSection(string title, IWidget content) {
            Title = title ?? string.Empty;
            _content = content ?? throw new ArgumentNullException(nameof(content));
        }

        /// <summary>Creates a section built for each frame from the run's state.</summary>
        /// <param name="title">The literal title, or an empty string for none.</param>
        /// <param name="build">Builds the widget from the snapshot the frame draws.</param>
        public RunDashboardSection(string title, Func<RunSnapshot, IWidget> build) {
            Title = title ?? string.Empty;
            _build = build ?? throw new ArgumentNullException(nameof(build));
        }

        /// <summary>The literal title.</summary>
        public string Title { get; }

        /// <summary>
        /// How much the section matters next to the dashboard's own parts (default 50). The dashboard keeps the running work
        /// (90) and the category map (70) before a default section, and the group rows (30) and queued work (20) after it.
        /// </summary>
        public int Priority { get; set; } = 50;

        /// <summary>The most rows the section's content takes (default 0: as many as it measures).</summary>
        public int MaxHeight { get; set; }

        /// <summary>The widget a static section shows, or null for one built per frame.</summary>
        public IWidget? Content => _content;

        internal IWidget Resolve(RunSnapshot snapshot) => _content ?? _build!(snapshot);
    }
}
