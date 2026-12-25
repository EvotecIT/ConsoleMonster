using System;
using PowerForge.Fluent;

namespace ConsoleMonster.Hosting {
    /// <summary>
    /// What the dashboard shows of the application's own metrics and activities; see
    /// <see cref="ConsoleDashboardOptions.ShowTelemetry"/>. The name filters take one or more patterns separated by <c>;</c>,
    /// with <c>*</c> and <c>?</c> as wildcards and <c>!</c> before a pattern to leave names out
    /// (<c>Orders.*;!Orders.Internal</c>). <c>*</c> alone takes everything.
    /// </summary>
    [Fluent]
    public sealed class ConsoleTelemetryOptions {
        /// <summary>The default of <see cref="Meters"/> and <see cref="ActivitySources"/>: everything except what .NET and its libraries report about themselves.</summary>
        internal const string ApplicationOnly = "!System.*;!Microsoft.*;!Experimental.*";

        /// <summary>Whether counters, gauges and histograms are shown (default true).</summary>
        public bool ShowMetrics { get; set; } = true;

        /// <summary>Whether recent activities are shown as a waterfall (default true). When false, nothing listens to activities, so the application creates none for the dashboard.</summary>
        public bool ShowActivities { get; set; } = true;

        /// <summary>Whether the busiest histogram is drawn as a bar chart when the terminal is tall enough (default true).</summary>
        public bool ShowDistribution { get; set; } = true;

        /// <summary>The meters to record, by name. The default leaves out <c>System.*</c>, <c>Microsoft.*</c> and <c>Experimental.*</c>; use <c>*</c> for all.</summary>
        public string Meters { get; set; } = ApplicationOnly;

        /// <summary>The instruments to record, by name (default <c>*</c>).</summary>
        public string Instruments { get; set; } = "*";

        /// <summary>The activity sources to record, by name. The default leaves out <c>System.*</c>, <c>Microsoft.*</c> and <c>Experimental.*</c>; use <c>*</c> for all.</summary>
        public string ActivitySources { get; set; } = ApplicationOnly;

        /// <summary>The most metric rows shown (default 10).</summary>
        public int MetricRows { get; set; } = 10;

        /// <summary>The most activity rows shown (default 8).</summary>
        public int ActivityRows { get; set; } = 8;

        /// <summary>
        /// The most tag combinations kept per instrument (default 20). Counters and histograms count further ones into a
        /// row named "other tags"; gauges and observable instruments leave them out and say so.
        /// </summary>
        public int MaxTagCombinations { get; set; } = 20;

        /// <summary>The most metric series (an instrument with one tag combination) kept in all (default 500). Instruments published after that many others are not recorded.</summary>
        public int MaxSeries { get; set; } = 500;

        /// <summary>How many finished activities are kept (default 500); the oldest leave first. Up to 100 recent failures stay besides.</summary>
        public int MaxActivities { get; set; } = 500;

        /// <summary>How often rates are computed and observable instruments are read (default one second, at least 100 ms).</summary>
        public TimeSpan SampleInterval { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Whether a plain text summary of the run is written when the host stops and the dashboard was not drawn (default
        /// false: without an interactive terminal nothing is recorded or written).
        /// </summary>
        public bool PlainSummary { get; set; }
    }
}
