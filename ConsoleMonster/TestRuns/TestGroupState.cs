using System;
using ConsoleMonster.Styling;

namespace ConsoleMonster.TestRuns {
    /// <summary>
    /// One group of a test run (the <see cref="TestRecord.Group"/> its records named, such as a product or an area): the
    /// counts per outcome, the time its tests took and the worst severity among the records that did not pass.
    /// </summary>
    public sealed class TestGroupState {
        internal TestGroupState(string name) {
            Name = name;
        }

        /// <summary>The group name.</summary>
        public string Name { get; }

        /// <summary>Tests passed.</summary>
        public int Passed { get; internal set; }

        /// <summary>Tests failed.</summary>
        public int Failed { get; internal set; }

        /// <summary>Tests that could not run to a verdict.</summary>
        public int Errors { get; internal set; }

        /// <summary>Tests to investigate.</summary>
        public int Investigate { get; internal set; }

        /// <summary>Tests inconclusive.</summary>
        public int Inconclusive { get; internal set; }

        /// <summary>Tests skipped.</summary>
        public int Skipped { get; internal set; }

        /// <summary>Tests not run.</summary>
        public int NotRun { get; internal set; }

        /// <summary>Setup or teardown failures outside a test (not counted as tests).</summary>
        public int BlockFailures { get; internal set; }

        /// <summary>Tests that ended.</summary>
        public int Done => Passed + Failed + Errors + Investigate + Inconclusive + Skipped + NotRun;

        /// <summary>The sum of its test durations.</summary>
        public TimeSpan Duration { get; internal set; }

        /// <summary>The worst severity among its records that did not pass, or null when none had one.</summary>
        public Severity? WorstSeverity { get; internal set; }

        /// <summary>The outcome: fail, error, investigate, warn (inconclusive), skip or not run (nothing ran), or pass.</summary>
        public StatusKind Status => TestOutcomes.Of(Failed, BlockFailures, Errors, Investigate, Inconclusive, Passed, Skipped, NotRun);

        internal TestGroupState Clone() => (TestGroupState)MemberwiseClone();
    }
}
