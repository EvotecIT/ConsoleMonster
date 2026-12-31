using System;
using System.Collections.Generic;
using System.Diagnostics;
using ConsoleMonster.Styling;

namespace ConsoleMonster.TestRuns {
    /// <summary>
    /// The state of a test run, fed with events from a test framework adapter (discovery, container start, test start, test
    /// end, container end, run end) on any thread, and read by <see cref="TestRunView"/> and <see cref="TestRunSummary"/>
    /// through consistent snapshots. It knows nothing about a specific framework.
    /// </summary>
    public sealed class TestRun {
        private readonly object _gate = new object();
        private readonly Func<TimeSpan> _clock;
        private readonly List<TestContainerState> _containers = new List<TestContainerState>();
        private readonly Dictionary<string, TestContainerState> _byKey = new Dictionary<string, TestContainerState>(StringComparer.OrdinalIgnoreCase);
        private readonly List<TestRecord> _failures = new List<TestRecord>();
        private readonly List<TestRecord> _slowest = new List<TestRecord>();
        private readonly List<double> _durations = new List<double>();
        private readonly List<StatusKind> _outcomes = new List<StatusKind>();
        private readonly List<TestGroupState> _groups = new List<TestGroupState>();
        private readonly Dictionary<string, TestGroupState> _groupsByName = new Dictionary<string, TestGroupState>(StringComparer.OrdinalIgnoreCase);
        private readonly List<TestReasonCount> _reasons = new List<TestReasonCount>();
        private readonly List<TestRecord> _investigations = new List<TestRecord>();
        private TimeSpan? _currentStarted;
        private int? _total;
        private int _passed;
        private int _failed;
        private int _skipped;
        private int _inconclusive;
        private int _notRun;
        private int _errors;
        private int _investigate;
        private Severity? _worstSeverity;
        private bool _hasSeverity;
        private bool _grouped;
        private string? _currentContainer;
        private IReadOnlyList<string>? _currentBlocks;
        private string? _currentName;
        private TimeSpan? _finished;
        private string? _incompleteReason;

        /// <summary>Creates a run.</summary>
        /// <param name="clock">The run clock (elapsed time since the run started); null uses a stopwatch started now.</param>
        public TestRun(Func<TimeSpan>? clock = null) {
            if (clock == null) {
                Stopwatch watch = Stopwatch.StartNew();
                clock = () => watch.Elapsed;
            }
            _clock = clock;
        }

        /// <summary>How many slowest tests snapshots keep (default 5).</summary>
        public int SlowestCount { get; set; } = 5;

        /// <summary>The run clock.</summary>
        public TimeSpan Elapsed => _clock();

        /// <summary>Discovery finished: the number of tests that will run.</summary>
        /// <param name="total">The planned test count.</param>
        public void Discovered(int total) {
            lock (_gate) {
                _total = Math.Max(0, total);
            }
        }

        /// <summary>A container is known before it runs (a test file found up front, or discovered): it shows as queued.</summary>
        /// <param name="key">A unique key (the file path).</param>
        /// <param name="name">The display name (the file name).</param>
        /// <param name="file">The full path, or null.</param>
        /// <param name="tests">The tests it will run, or 0 when not known yet.</param>
        public void ContainerQueued(string key, string name, string? file, int tests = 0) {
            lock (_gate) {
                TestContainerState container = Container(key, name);
                container.File ??= file;
                if (tests > 0 && container.Status == StatusKind.Pending) {
                    container.Tests = tests;
                }
            }
        }

        /// <summary>A container (a test file or script block) starts.</summary>
        /// <param name="key">A unique key (the file path).</param>
        /// <param name="name">The display name (the file name).</param>
        /// <param name="file">The full path, or null.</param>
        /// <param name="tests">The tests it will run, or 0 when unknown.</param>
        public void ContainerStarted(string key, string name, string? file, int tests) {
            lock (_gate) {
                TestContainerState container = Container(key, name);
                container.File = file;
                container.Tests = Math.Max(0, tests);
                container.Status = StatusKind.Running;
                container.Started = _clock();
                _currentContainer = key;
            }
        }

        /// <summary>A test starts.</summary>
        /// <param name="container">The container key.</param>
        /// <param name="blocks">The enclosing blocks, outermost first.</param>
        /// <param name="name">The test name.</param>
        public void TestStarted(string container, IReadOnlyList<string>? blocks, string name) {
            lock (_gate) {
                Container(container, null).Current = name;
                _currentContainer = container;
                _currentBlocks = blocks ?? new string[0];
                _currentName = name;
                _currentStarted = _clock();
            }
        }

        /// <summary>
        /// A test ended (or, with <see cref="TestRecord.IsBlockFailure"/>, a block failed outside a test). Failures and
        /// errors with a message are listed; a failed test without a message (it failed because its block did) is only
        /// counted. A record with a <see cref="TestRecord.Group"/> is also counted under that group, and skipped or not-run
        /// records are counted by their reason.
        /// </summary>
        /// <param name="record">The record.</param>
        public void TestFinished(TestRecord record) {
            if (record == null) {
                throw new ArgumentNullException(nameof(record));
            }
            lock (_gate) {
                TestContainerState container = Container(record.Container, null);
                // Once one record names a group, the others count under their container's name.
                _grouped |= !string.IsNullOrEmpty(record.Group);
                TestGroupState group = Group(string.IsNullOrEmpty(record.Group) ? container.Name : record.Group!);
                if (record.IsBlockFailure) {
                    // A failed setup or teardown fails its file and its group without counting as a test.
                    container.BlockFailures++;
                    group.BlockFailures++;
                    _failures.Add(record);
                    TrackSeverity(record, container, group);
                    return;
                }
                switch (record.Status) {
                    case StatusKind.Pass:
                        _passed++;
                        container.Passed++;
                        group.Passed++;
                        break;
                    case StatusKind.Fail:
                        _failed++;
                        container.Failed++;
                        group.Failed++;
                        if (!string.IsNullOrEmpty(record.Message)) {
                            _failures.Add(record);
                        }
                        break;
                    case StatusKind.Error:
                        _errors++;
                        container.Errors++;
                        group.Errors++;
                        if (!string.IsNullOrEmpty(record.Message)) {
                            _failures.Add(record);
                        }
                        break;
                    case StatusKind.Investigate:
                        _investigate++;
                        container.Investigate++;
                        _investigations.Add(record);
                        group.Investigate++;
                        break;
                    case StatusKind.Skip:
                        _skipped++;
                        container.Skipped++;
                        group.Skipped++;
                        CountReason(record);
                        break;
                    case StatusKind.Warn:
                        _inconclusive++;
                        container.Inconclusive++;
                        group.Inconclusive++;
                        break;
                    default:
                        _notRun++;
                        container.NotRun++;
                        group.NotRun++;
                        CountReason(record);
                        break;
                }
                if (Timed(record.Status)) {
                    container.Duration += record.Duration;
                    group.Duration += record.Duration;
                    _durations.Add(record.Duration.TotalMilliseconds);
                    AddSlowest(record);
                }
                TrackSeverity(record, container, group);
                if (string.Equals(container.Current, record.Name, StringComparison.Ordinal)) {
                    container.Current = null;
                }
                if (string.Equals(_currentContainer, record.Container, StringComparison.OrdinalIgnoreCase) && string.Equals(_currentName, record.Name, StringComparison.Ordinal)) {
                    _currentName = null;
                    _currentBlocks = null;
                }
                // Pending (a result word the run does not know) shows as skipped in the outcome grid.
                _outcomes.Add(record.Status == StatusKind.Pending ? StatusKind.Skip : record.Status);
            }
        }

        private void TrackSeverity(TestRecord record, TestContainerState container, TestGroupState group) {
            if (!record.Severity.HasValue) {
                return;
            }
            _hasSeverity = true;
            // A block failure is a failure whatever status its record carries.
            if (record.IsBlockFailure || TestOutcomes.CarriesFinding(record.Status)) {
                Severity severity = record.Severity.Value;
                _worstSeverity = TestOutcomes.Worst(_worstSeverity, severity);
                container.WorstSeverity = TestOutcomes.Worst(container.WorstSeverity, severity);
                group.WorstSeverity = TestOutcomes.Worst(group.WorstSeverity, severity);
            }
        }

        // Tests that ran take time; skipped and not-run ones do not.
        private static bool Timed(StatusKind status) =>
            status == StatusKind.Pass || status == StatusKind.Fail || status == StatusKind.Warn || status == StatusKind.Error || status == StatusKind.Investigate;

        private TestGroupState Group(string name) {
            if (!_groupsByName.TryGetValue(name, out TestGroupState? group)) {
                group = new TestGroupState(name);
                _groupsByName[name] = group;
                _groups.Add(group);
            }
            return group;
        }

        private void CountReason(TestRecord record) {
            string? reason = !string.IsNullOrEmpty(record.ReasonCode) ? record.ReasonCode : record.Reason;
            if (string.IsNullOrEmpty(reason)) {
                return;
            }
            StatusKind status = record.Status == StatusKind.Skip ? StatusKind.Skip : StatusKind.NotRun;
            foreach (TestReasonCount existing in _reasons) {
                if (existing.Status == status && string.Equals(existing.Reason, reason, StringComparison.OrdinalIgnoreCase)) {
                    existing.Count++;
                    return;
                }
            }
            _reasons.Add(new TestReasonCount(status, reason!) { Count = 1 });
        }

        /// <summary>A container ended.</summary>
        /// <param name="key">The container key.</param>
        public void ContainerFinished(string key) {
            lock (_gate) {
                TestContainerState container = Container(key, null);
                container.Finished = _clock();
                container.Current = null;
                container.Status = TestOutcomes.Of(container.Failed, container.BlockFailures, container.Errors, container.Investigate, container.Inconclusive, container.Passed, container.Skipped, container.NotRun);
                if (string.Equals(_currentContainer, key, StringComparison.OrdinalIgnoreCase)) {
                    _currentName = null;
                    _currentBlocks = null;
                }
            }
        }

        /// <summary>The run ended; the clock stops.</summary>
        public void Finished() => Finished(null);

        /// <summary>Ends the run, preserving partial counts and an optional explanation for a missing outcome.</summary>
        internal void Finished(string? incompleteReason) {
            lock (_gate) {
                _finished ??= _clock();
                _incompleteReason ??= incompleteReason;
                _currentName = null;
                _currentBlocks = null;
            }
        }

        /// <summary>A consistent copy of the state, for rendering on another thread.</summary>
        /// <returns>The snapshot.</returns>
        public TestRunSnapshot Snapshot() {
            lock (_gate) {
                List<TestContainerState> containers = new List<TestContainerState>(_containers.Count);
                foreach (TestContainerState container in _containers) {
                    containers.Add(container.Clone());
                }
                List<TestRecord> slowest = new List<TestRecord>(_slowest);
                List<TestGroupState> groups = _grouped ? _groups.ConvertAll(group => group.Clone()) : new List<TestGroupState>();
                List<TestReasonCount> reasons = _reasons.ConvertAll(reason => reason.Clone());
                return new TestRunSnapshot(_total, _passed, _failed, _skipped, _inconclusive, _notRun, containers, new List<TestRecord>(_failures), slowest,
                    new List<double>(_durations), _currentName, _currentBlocks, _currentContainer, _finished ?? _clock(), _finished.HasValue,
                    new List<StatusKind>(_outcomes), _currentName != null ? _currentStarted : null, _incompleteReason,
                    _errors, _investigate, groups, reasons, _worstSeverity, _hasSeverity, new List<TestRecord>(_investigations));
            }
        }

        private TestContainerState Container(string key, string? name) {
            string k = key ?? string.Empty;
            if (!_byKey.TryGetValue(k, out TestContainerState? container)) {
                container = new TestContainerState(k, name ?? Text.DisplayPath.FileName(k)) { Order = _containers.Count };
                _byKey[k] = container;
                _containers.Add(container);
            } else if (name != null) {
                container.Name = name;
            }
            return container;
        }

        private void AddSlowest(TestRecord record) {
            int index = 0;
            while (index < _slowest.Count && _slowest[index].Duration >= record.Duration) {
                index++;
            }
            if (index >= SlowestCount) {
                return;
            }
            _slowest.Insert(index, record);
            if (_slowest.Count > SlowestCount) {
                _slowest.RemoveAt(_slowest.Count - 1);
            }
        }
    }
}
