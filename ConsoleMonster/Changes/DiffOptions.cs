using System;
using System.Collections.Generic;
using ConsoleMonster.Data;
using PowerForge.Fluent;

namespace ConsoleMonster.Changes {
    /// <summary>Options for <see cref="ObjectDiff"/>.</summary>
    [Fluent]
    public sealed class DiffOptions {
        /// <summary>The members whose values identify an object (like Compare-Object -Property for matching). Empty: Id, Name, Key...</summary>
        public IList<string> Key { get; } = new List<string>();

        /// <summary>A function that returns an object's key, instead of <see cref="Key"/>.</summary>
        [Fluent("KeyBy")]
        public Func<object, object?>? KeySelector { get; set; }

        /// <summary>The members to compare, or empty for all of them.</summary>
        public IList<string> Properties { get; } = new List<string>();

        /// <summary>Members (or paths such as <c>Address.City</c>, with <c>*</c> wildcards) left out of the comparison.</summary>
        public IList<string> Ignore { get; } = new List<string>();

        /// <summary>
        /// How deep nested objects are compared property by property (default 3). A change below that is reported as a change
        /// of the object at this depth.
        /// </summary>
        public int Depth { get; set; } = 3;

        /// <summary>Whether unchanged objects are listed too (they are always counted).</summary>
        public bool IncludeUnchanged { get; set; }

        /// <summary>Turns a host wrapper into the value to compare (for example a PowerShell object around a dictionary), or null.</summary>
        [Fluent("UnwrapBy")]
        public Func<object, object>? Unwrap { get; set; }

        /// <summary>How long getters may stall in one comparison before slow members stop being read (default 2 seconds).</summary>
        public TimeSpan TimeBudget { get; set; } = TimeSpan.FromSeconds(2);

        /// <summary>Compare string values and match keys with ordinal case sensitivity. Default false.</summary>
        public bool CaseSensitive { get; set; }

        /// <summary>The baseline column's zero-based <see cref="int"/> index or unique <see cref="string"/> name. Null selects the first column; numeric strings remain names.</summary>
        public object? Baseline { get; set; }

        /// <summary>Comparison-only transforms keyed by exact property path (case-insensitive lookup). Display keeps original values.</summary>
        public IDictionary<string, Func<object?, object?>> Normalize { get; } = new Dictionary<string, Func<object?, object?>>(StringComparer.OrdinalIgnoreCase);

        // The stall guard of the comparison in progress, and the field cache shared by every read in it.
        internal Values.ShapeBudget? Budget { get; set; }

        internal Values.ShapeOptions? Shape { get; set; }

        // Member paths skipped in the current comparison because reading them stalled.
        internal List<string> NotCompared { get; } = new List<string>();

        internal int Skips { get; private set; }

        internal void Skip(string label) {
            Skips++;
            if (!NotCompared.Contains(label)) { NotCompared.Add(label); }
        }

        // The comparison below Depth in progress, or null.
        internal DeepComparison? Deep { get; private set; }

        private System.Diagnostics.Stopwatch? _deepClock;

        internal DeepComparison StartDeep(int depth) {
            _deepClock ??= new System.Diagnostics.Stopwatch();
            _deepClock.Start();
            return Deep = new DeepComparison(depth, _deepClock, TimeBudget);
        }

        internal void EndDeep() {
            Deep = null;
            _deepClock?.Stop();
        }

        internal void Reset() {
            // Each comparison has its own stall guard and field cache (options may be reused).
            Budget = new Values.ShapeBudget(TimeBudget, int.MaxValue);
            Shape = null;
            NotCompared.Clear();
            Deep = null;
            _deepClock = null;
        }

        /// <summary>Member sources tried before reflection (PowerShell objects, dictionaries, JSON).</summary>
        public IList<IMemberSource> Sources { get; } = new List<IMemberSource>();
    }

    // The bound of one comparison below DiffOptions.Depth: levels, values, and the time all of them share.
    internal sealed class DeepComparison {
        private const int MaximumLevels = 12;
        private const int MaximumValues = 1000;
        private readonly int _start;
        private readonly System.Diagnostics.Stopwatch _clock;
        private readonly TimeSpan _time;
        private int _values;

        internal DeepComparison(int start, System.Diagnostics.Stopwatch clock, TimeSpan time) {
            _start = start;
            _clock = clock;
            _time = time;
        }

        internal bool Incomplete { get; private set; }

        internal bool TryEnter(int depth) {
            if (depth - _start < MaximumLevels && ++_values <= MaximumValues && (_time <= TimeSpan.Zero || _clock.Elapsed <= _time)) { return true; }
            Incomplete = true;
            return false;
        }
    }

}
