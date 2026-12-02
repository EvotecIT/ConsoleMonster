using ConsoleMonster.Styling;

namespace ConsoleMonster.TestRuns {
    /// <summary>How many skipped or not-run records gave one reason (<see cref="TestRecord.ReasonCode"/>, else <see cref="TestRecord.Reason"/>).</summary>
    public sealed class TestReasonCount {
        internal TestReasonCount(StatusKind status, string reason) {
            Status = status;
            Reason = reason;
        }

        /// <summary><see cref="StatusKind.Skip"/> or <see cref="StatusKind.NotRun"/>.</summary>
        public StatusKind Status { get; }

        /// <summary>The reason code or sentence.</summary>
        public string Reason { get; }

        /// <summary>The records that gave it.</summary>
        public int Count { get; internal set; }

        internal TestReasonCount Clone() => (TestReasonCount)MemberwiseClone();
    }
}
