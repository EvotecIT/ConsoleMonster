namespace ConsoleMonster.Localization {
    public sealed partial class WidgetLabels {
        /// <summary>The badge word for <see cref="Styling.StatusKind.Error"/>.</summary>
        public string StatusError { get; set; } = "ERROR";

        /// <summary>The badge word for <see cref="Styling.StatusKind.Investigate"/>.</summary>
        public string StatusInvestigate { get; set; } = "INVESTIGATE";

        /// <summary>The badge word for <see cref="Styling.StatusKind.NotRun"/>.</summary>
        public string StatusNotRun { get; set; } = "NOT RUN";

        /// <summary>Items that could not run to a verdict: <c>{0} errored</c>.</summary>
        public string ErrorCount { get; set; } = "{0} errored";

        /// <summary>Items that need a human look: <c>{0} to investigate</c>.</summary>
        public string InvestigateCount { get; set; } = "{0} to investigate";

        /// <summary>The error column of a test summary.</summary>
        public string TestsErrorColumn { get; set; } = "Error";

        /// <summary>The investigate column of a test summary.</summary>
        public string TestsInvestigateColumn { get; set; } = "Investigate";

        /// <summary>The not-run column of a test summary.</summary>
        public string TestsNotRunColumn { get; set; } = "Not run";

        /// <summary>The worst-severity column of a test summary.</summary>
        public string TestsSeverityColumn { get; set; } = "Severity";

        /// <summary>The title of a test summary grouped by the records' group.</summary>
        public string TestsResults { get; set; } = "Results";

        /// <summary>The first column of a test summary grouped by the records' group.</summary>
        public string TestsGroup { get; set; } = "Group";

        /// <summary>The label before the report path at the end of a test summary.</summary>
        public string TestsReport { get; set; } = "Report";

        /// <summary>The outcome of a run with errors and no failures.</summary>
        public string TestsErrored { get; set; } = "Tests with errors";

        /// <summary>The outcome of a run with results to investigate.</summary>
        public string TestsInvestigate { get; set; } = "Tests to investigate";

        /// <summary>The header status of a finished run with errors.</summary>
        public string TestsStatusErrored { get; set; } = "errors";

        /// <summary>The heading of the results to investigate after the failures.</summary>
        public string TestsToInvestigate { get; set; } = "To investigate";

        /// <summary>The header status of a finished run with results to investigate.</summary>
        public string TestsStatusInvestigate { get; set; } = "to investigate";

        /// <summary>The header status of a finished run whose tests were all skipped.</summary>
        public string TestsStatusSkipped { get; set; } = "skipped";

        /// <summary>The header status of a finished run in which no test ran.</summary>
        public string TestsStatusNotRun { get; set; } = "not run";
    }
}
