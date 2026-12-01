using System;
using System.Collections.Generic;
using ConsoleMonster.Styling;

namespace ConsoleMonster.TestRuns {
    /// <summary>A consistent copy of a <see cref="TestRun"/> at one moment.</summary>
    public sealed class TestRunSnapshot {
        internal TestRunSnapshot(int? total, int passed, int failed, int skipped, int inconclusive, int notRun, IReadOnlyList<TestContainerState> containers,
            IReadOnlyList<TestRecord> failures, IReadOnlyList<TestRecord> slowest, IReadOnlyList<double> durations, string? currentName,
            IReadOnlyList<string>? currentBlocks, string? currentContainer, TimeSpan elapsed, bool isFinished, IReadOnlyList<StatusKind>? outcomes = null, TimeSpan? currentStarted = null, string? incompleteReason = null,
            int errors = 0, int investigate = 0, IReadOnlyList<TestGroupState>? groups = null, IReadOnlyList<TestReasonCount>? reasons = null, Severity? worstSeverity = null, bool hasSeverity = false, IReadOnlyList<TestRecord>? investigations = null) {
            Total = total;
            Passed = passed;
            Failed = failed;
            Skipped = skipped;
            Inconclusive = inconclusive;
            NotRun = notRun;
            Containers = containers;
            Failures = failures;
            Slowest = slowest;
            Durations = durations;
            CurrentName = currentName;
            CurrentBlocks = currentBlocks ?? new string[0];
            CurrentContainer = currentContainer;
            Elapsed = elapsed;
            IsFinished = isFinished;
            Outcomes = outcomes ?? new StatusKind[0];
            CurrentStarted = currentStarted;
            IncompleteReason = incompleteReason;
            Errors = errors;
            Investigate = investigate;
            Groups = groups ?? new TestGroupState[0];
            Reasons = reasons ?? new TestReasonCount[0];
            WorstSeverity = worstSeverity;
            HasSeverity = hasSeverity;
            Investigations = investigations ?? new TestRecord[0];
        }

        /// <summary>The results to investigate, in the order they ended.</summary>
        public IReadOnlyList<TestRecord> Investigations { get; }

        /// <summary>Tests that could not run to a verdict (<see cref="StatusKind.Error"/>).</summary>
        public int Errors { get; }

        /// <summary>Tests to investigate (<see cref="StatusKind.Investigate"/>).</summary>
        public int Investigate { get; }

        /// <summary>The groups the records named (<see cref="TestRecord.Group"/>) in the order they first appeared; empty when none did.</summary>
        public IReadOnlyList<TestGroupState> Groups { get; }

        /// <summary>Skipped and not-run records counted by reason, in the order each reason first appeared.</summary>
        public IReadOnlyList<TestReasonCount> Reasons { get; }

        /// <summary>The worst severity among the records that did not pass, or null.</summary>
        public Severity? WorstSeverity { get; }

        /// <summary>Whether any record had a severity, so a summary shows the severity column.</summary>
        public bool HasSeverity { get; }

        /// <summary>The outcome of every test that ended, in the order they ended (for an outcome grid).</summary>
        public IReadOnlyList<StatusKind> Outcomes { get; }

        /// <summary>When the running test started (run time), or null.</summary>
        public TimeSpan? CurrentStarted { get; }

        /// <summary>The planned test count, once discovery has finished.</summary>
        public int? Total { get; }

        /// <summary>Tests passed.</summary>
        public int Passed { get; }

        /// <summary>Tests failed.</summary>
        public int Failed { get; }

        /// <summary>Tests skipped.</summary>
        public int Skipped { get; }

        /// <summary>Tests inconclusive.</summary>
        public int Inconclusive { get; }

        /// <summary>Tests not run.</summary>
        public int NotRun { get; }

        /// <summary>Tests that ended, whatever the outcome.</summary>
        public int Done => Passed + Failed + Errors + Investigate + Skipped + Inconclusive + NotRun;

        /// <summary>Containers in the order they started.</summary>
        public IReadOnlyList<TestContainerState> Containers { get; }

        /// <summary>Failures with a message, and block failures, in the order they happened.</summary>
        public IReadOnlyList<TestRecord> Failures { get; }

        /// <summary>The slowest tests, slowest first.</summary>
        public IReadOnlyList<TestRecord> Slowest { get; }

        /// <summary>Durations of the tests that ran, in milliseconds.</summary>
        public IReadOnlyList<double> Durations { get; }

        /// <summary>The running test, or null.</summary>
        public string? CurrentName { get; }

        /// <summary>The running test's blocks.</summary>
        public IReadOnlyList<string> CurrentBlocks { get; }

        /// <summary>The running container's key, or null.</summary>
        public string? CurrentContainer { get; }

        /// <summary>The run time (fixed once the run finished).</summary>
        public TimeSpan Elapsed { get; }

        /// <summary>Whether the run finished.</summary>
        public bool IsFinished { get; }

        internal string? IncompleteReason { get; }

        /// <summary>Block failures (setup or teardown outside tests).</summary>
        public int BlockFailures {
            get {
                int count = 0;
                foreach (TestContainerState container in Containers) {
                    count += container.BlockFailures;
                }
                return count;
            }
        }

        /// <summary>The overall status: running, then fail, error, investigate, warn, skip, not run or pass.</summary>
        public StatusKind Status {
            get {
                if (!IsFinished) {
                    return StatusKind.Running;
                }
                if (IncompleteReason != null) {
                    return StatusKind.Fail;
                }
                return TestOutcomes.Of(Failed, BlockFailures, Errors, Investigate, Inconclusive, Passed, Skipped, NotRun);
            }
        }
    }

    /// <summary>One container (test file) of a test run.</summary>
    public sealed class TestContainerState {
        internal TestContainerState(string key, string name) {
            Key = key;
            Name = name;
        }

        /// <summary>The key (the file path).</summary>
        public string Key { get; }

        /// <summary>The display name.</summary>
        public string Name { get; internal set; }

        /// <summary>The full path, or null.</summary>
        public string? File { get; internal set; }

        /// <summary>The tests it plans to run (0 when unknown).</summary>
        public int Tests { get; internal set; }

        /// <summary>Tests passed.</summary>
        public int Passed { get; internal set; }

        /// <summary>Tests failed.</summary>
        public int Failed { get; internal set; }

        /// <summary>Tests that could not run to a verdict.</summary>
        public int Errors { get; internal set; }

        /// <summary>Tests to investigate.</summary>
        public int Investigate { get; internal set; }

        /// <summary>Tests skipped.</summary>
        public int Skipped { get; internal set; }

        /// <summary>Tests inconclusive.</summary>
        public int Inconclusive { get; internal set; }

        /// <summary>Tests not run.</summary>
        public int NotRun { get; internal set; }

        /// <summary>The worst severity among its records that did not pass, or null.</summary>
        public Severity? WorstSeverity { get; internal set; }

        /// <summary>Blocks that failed outside tests.</summary>
        public int BlockFailures { get; internal set; }

        /// <summary>The status: pending, running, then the outcome.</summary>
        public StatusKind Status { get; internal set; } = StatusKind.Pending;

        /// <summary>The running test, or null.</summary>
        public string? Current { get; internal set; }

        /// <summary>The sum of its test durations.</summary>
        public TimeSpan Duration { get; internal set; }

        /// <summary>When it started (run clock).</summary>
        public TimeSpan? Started { get; internal set; }

        /// <summary>When it finished (run clock).</summary>
        public TimeSpan? Finished { get; internal set; }

        /// <summary>Tests that ended.</summary>
        public int Done => Passed + Failed + Errors + Investigate + Skipped + Inconclusive + NotRun;

        internal int Order { get; set; }

        internal TestContainerState Clone() => (TestContainerState)MemberwiseClone();
    }
}
