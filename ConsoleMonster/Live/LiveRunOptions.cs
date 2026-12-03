using System;
using PowerForge.Fluent;

namespace ConsoleMonster.Live {
    /// <summary>Display settings for a single-use <see cref="LiveRun"/>. Configure these before creating the run.</summary>
    [Fluent]
    public sealed class LiveRunOptions {
        /// <summary>The literal run name.</summary>
        public string Title { get; set; } = "Run";
        /// <summary>Allow live rendering when supported by the terminal; false selects append-only output.</summary>
        public bool Live { get; set; } = true;
        /// <summary>
        /// How the live run is drawn: <see cref="RunLayout.Dashboard"/> (default) is a bounded dashboard under the finished
        /// items in the normal screen; <see cref="RunLayout.Board"/> takes the whole screen for a <see cref="Widgets.RunBoard"/>
        /// (the alternate screen, so finished items reach the scrollback when the run ends). Append-only output is the same for both.
        /// </summary>
        public RunLayout Layout { get; set; }
        /// <summary>Maximum percentage of terminal height used by the dashboard, default 40. Header and problems share the available rows on very short terminals.</summary>
        public double HeightPercent { get; set; } = 40;
        /// <summary>Show category progress when spare height is available.</summary>
        public bool ShowGroups { get; set; } = true;
        /// <summary>Enable p/f/g/? keyboard controls when input is available. Default false.</summary>
        public bool InteractiveKeys { get; set; }
        /// <summary>Show a short throughput trend next to the rate.</summary>
        public bool ShowTrend { get; set; }
        /// <summary>In append-only mode, emit progress after this many completions. Zero disables the count trigger.</summary>
        public int ProgressEvery { get; set; } = 25;
        /// <summary>In append-only mode, emit progress at this interval even while items are slow. Zero disables the time trigger.</summary>
        public TimeSpan ProgressInterval { get; set; } = TimeSpan.FromSeconds(10);
        /// <summary>
        /// Whether the run prints a summary to scrollback when it completes (default true). False leaves the end of the run to
        /// the host, which can print its own from <see cref="LiveRun.Snapshot"/> after <see cref="LiveRun.Complete"/>.
        /// </summary>
        public bool ShowSummary { get; set; } = true;
        /// <summary>
        /// Builds the summary printed when the run completes from its final snapshot, in place of the built-in
        /// <see cref="Widgets.RunSummary"/>. Null (default) keeps the built-in summary. Ignored when <see cref="ShowSummary"/> is false.
        /// </summary>
        [NoFluent]
        public Func<RunSnapshot, Layout.IWidget>? Summary { get; set; }
        /// <summary>Optional report location included in the final summary.</summary>
        public string? ReportPath { get; set; }
        /// <summary>Optional monotonic run clock for an embedding host or deterministic capture.</summary>
        [NoFluent]
        public Func<TimeSpan>? Clock { get; set; }
        /// <summary>Exclusive configuration for this run's target, output, theme and capture. Do not share it with another session. The run sets inline mode, cooperative cancellation, ten frames per second, height limit and final summary.</summary>
        public LiveSessionOptions? Session { get; set; }
    }
}
