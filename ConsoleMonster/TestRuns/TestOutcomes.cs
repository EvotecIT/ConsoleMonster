using ConsoleMonster.Styling;

namespace ConsoleMonster.TestRuns {
    /// <summary>The outcome rules shared by runs, containers and groups, and the order of severities.</summary>
    internal static class TestOutcomes {
        // A verdict that something is wrong outranks a check that could not run, which outranks one that needs a look.
        // Nothing that ran and only not-run tests is not run; any skipped test makes it skipped.
        internal static StatusKind Of(int failed, int blockFailures, int errors, int investigate, int inconclusive, int passed, int skipped, int notRun) =>
            failed > 0 || blockFailures > 0 ? StatusKind.Fail
            : errors > 0 ? StatusKind.Error
            : investigate > 0 ? StatusKind.Investigate
            : inconclusive > 0 ? StatusKind.Warn
            : passed == 0 && skipped > 0 ? StatusKind.Skip
            : passed == 0 && notRun > 0 ? StatusKind.NotRun
            : StatusKind.Pass;

        // Whether a record's severity counts towards the worst severity: only records that did not pass carry a finding.
        internal static bool CarriesFinding(StatusKind status) =>
            status == StatusKind.Fail || status == StatusKind.Error || status == StatusKind.Investigate || status == StatusKind.Warn;

        internal static Severity? Worst(Severity? current, Severity candidate) =>
            current.HasValue && Rank(current.Value) <= Rank(candidate) ? current : candidate;

        // Lower is worse; no severity ranks after every severity.
        internal static int Rank(Severity? severity) => severity.HasValue ? Rank(severity.Value) : 9;

        // Lower is worse. Evidence gaps sit between the finding levels and plain information.
        private static int Rank(Severity severity) {
            switch (severity) {
                case Severity.Critical: return 0;
                case Severity.High: return 1;
                case Severity.Medium: return 2;
                case Severity.Low: return 3;
                case Severity.CouldNotEvaluate: return 4;
                case Severity.Info: return 5;
                case Severity.Unknown: return 6;
                case Severity.NotEvaluated: return 7;
                default: return 8;
            }
        }
    }
}
