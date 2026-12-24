using System;
using System.Collections.Generic;
using System.Threading;

namespace ConsoleMonster.Hosting {
    /// <summary>One row of a trace: an activity and how deep it is nested.</summary>
    internal readonly struct ActivityRow {
        internal ActivityRow(ActivityRecord activity, int depth) {
            Activity = activity;
            Depth = depth;
        }

        internal ActivityRecord Activity { get; }

        internal int Depth { get; }
    }

    /// <summary>A root activity with everything recorded below it, parents before children, in the order they started.</summary>
    internal sealed class ActivityTrace {
        internal ActivityTrace(List<ActivityRow> rows, DateTime now) {
            Rows = rows;
            Taken = now;
            Start = rows[0].Activity.Start;
            DateTime end = Start;
            foreach (ActivityRow row in rows) {
                Failed |= row.Activity.Failed;
                DateTime rowEnd = row.Activity.IsRunning ? now : row.Activity.End;
                Start = row.Activity.Start < Start ? row.Activity.Start : Start;
                end = rowEnd > end ? rowEnd : end;
                LastFinished = !row.Activity.IsRunning && row.Activity.End > LastFinished ? row.Activity.End : LastFinished;
            }
            Length = end - Start;
        }

        internal IReadOnlyList<ActivityRow> Rows { get; }

        internal DateTime Start { get; }

        internal TimeSpan Length { get; }

        internal DateTime LastFinished { get; }

        internal bool Failed { get; }

        /// <summary>When the trace was put together; a running activity is drawn up to here, however long the trace stays in view.</summary>
        internal DateTime Taken { get; }

        internal string RootName => Rows[0].Activity.RawName;
    }

    /// <summary>The last finished activities in a fixed ring; adding one is an interlocked increment and a write.</summary>
    internal sealed class ActivityLog {
        // A failure stays in view this long, even when newer activities keep arriving.
        private static readonly TimeSpan FailureStays = TimeSpan.FromSeconds(15);

        // A root that started this recently most likely finishes soon and is shown then, complete.
        private static readonly TimeSpan RunningShownAfter = TimeSpan.FromSeconds(1);

        private const int MaxFailures = 100;

        private readonly ActivityRecord?[] _ring;
        // Failures once more, so that they stay in view however many other activities finish meanwhile.
        private readonly ActivityRecord?[] _failures;
        private long _next;
        private long _nextFailure;

        internal ActivityLog(int capacity) {
            _ring = new ActivityRecord?[capacity];
            _failures = new ActivityRecord?[Math.Min(capacity, MaxFailures)];
        }

        internal void Add(ActivityRecord record) {
            Add(_ring, ref _next, record);
            if (record.Failed) {
                Add(_failures, ref _nextFailure, record);
            }
        }

        private static void Add(ActivityRecord?[] ring, ref long next, ActivityRecord record) {
            long position = Interlocked.Increment(ref next) - 1;
            Volatile.Write(ref ring[(int)(position % ring.Length)], record);
        }

        /// <summary>
        /// The traces worth showing, best first: recent failures, then the newest trace of each kind, then the rest by age.
        /// </summary>
        internal IReadOnlyList<ActivityTrace> Traces(int limit, DateTime now) {
            Dictionary<string, ActivityRecord> byKey = new Dictionary<string, ActivityRecord>(StringComparer.Ordinal);
            List<ActivityRecord> records = new List<ActivityRecord>(_ring.Length);
            for (int i = 0; i < _ring.Length; i++) {
                ActivityRecord? record = Volatile.Read(ref _ring[i]);
                if (record != null) {
                    records.Add(record);
                    byKey[record.Key] = record;
                }
            }
            HashSet<ActivityRecord> kept = new HashSet<ActivityRecord>(records);
            for (int i = 0; i < _failures.Length; i++) {
                ActivityRecord? record = Volatile.Read(ref _failures[i]);
                if (record != null && now - record.End < FailureStays && kept.Add(record)) {
                    records.Add(record);
                    byKey[record.Key] = record;
                }
            }
            List<ActivityRecord> roots = new List<ActivityRecord>();
            Dictionary<string, List<ActivityRecord>> children = new Dictionary<string, List<ActivityRecord>>(StringComparer.Ordinal);
            foreach (ActivityRecord record in records) {
                if (record.ParentKey != null && record.ParentKey != record.Key && byKey.ContainsKey(record.ParentKey)) {
                    Under(children, record.ParentKey, record);
                    continue;
                }
                ActivityRecord? open = record.OpenRoot;
                if (open == null || (!byKey.ContainsKey(open.Key) && record.RootHasFinished)) {
                    roots.Add(record);
                    continue;
                }
                // Its parent has not finished: show it below the running root (or the root, when that finished since).
                if (!byKey.ContainsKey(open.Key)) {
                    byKey[open.Key] = open;
                    roots.Add(open);
                }
                Under(children, open.Key, record);
            }
            List<ActivityTrace> traces = new List<ActivityTrace>(roots.Count);
            HashSet<string> placed = new HashSet<string>(StringComparer.Ordinal);
            foreach (ActivityRecord root in roots) {
                List<ActivityRow> rows = new List<ActivityRow>();
                Place(root, 0, children, placed, rows);
                if (rows.Count > 0 && !(root.IsRunning && now - root.Start < RunningShownAfter)) {
                    traces.Add(new ActivityTrace(rows, now));
                }
            }
            traces.Sort((a, b) => b.LastFinished.CompareTo(a.LastFinished));
            List<ActivityTrace> chosen = new List<ActivityTrace>(limit);
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            Take(trace => trace.Failed && now - trace.LastFinished < FailureStays && names.Add(trace.RootName));
            Take(trace => names.Add(trace.RootName));
            Take(trace => true);
            return chosen;

            void Take(Func<ActivityTrace, bool> wanted) {
                foreach (ActivityTrace trace in traces) {
                    if (chosen.Count >= limit) {
                        return;
                    }
                    if (!chosen.Contains(trace) && wanted(trace)) {
                        chosen.Add(trace);
                    }
                }
            }
        }

        private static void Under(Dictionary<string, List<ActivityRecord>> children, string key, ActivityRecord record) {
            if (!children.TryGetValue(key, out List<ActivityRecord>? list)) {
                children[key] = list = new List<ActivityRecord>();
            }
            list.Add(record);
        }

        // Without recursion: the depth is the application's. A record is placed once, so ids that form a loop end.
        private static void Place(ActivityRecord root, int depth, Dictionary<string, List<ActivityRecord>> children, HashSet<string> placed, List<ActivityRow> rows) {
            Stack<ActivityRow> open = new Stack<ActivityRow>();
            open.Push(new ActivityRow(root, depth));
            while (open.Count > 0) {
                ActivityRow row = open.Pop();
                if (!placed.Add(row.Activity.Key)) {
                    continue;
                }
                rows.Add(row);
                if (children.TryGetValue(row.Activity.Key, out List<ActivityRecord>? below)) {
                    // Pushed last to first, so the first to start comes off the stack first.
                    below.Sort((a, b) => b.Start.CompareTo(a.Start));
                    foreach (ActivityRecord child in below) {
                        open.Push(new ActivityRow(child, row.Depth + 1));
                    }
                }
            }
        }
    }
}
