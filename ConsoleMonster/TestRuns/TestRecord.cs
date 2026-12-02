using System;
using System.Collections.Generic;
using ConsoleMonster.Styling;
using PowerForge.Fluent;

namespace ConsoleMonster.TestRuns {
    /// <summary>
    /// One finished test of a <see cref="TestRun"/>: where it lives (container, blocks), how it ended, how long it took, and
    /// for a failure the message and the location. Test frameworks are mapped onto it by adapters (for example
    /// Invoke-ConsolePester for Pester). Assessment engines add a <see cref="Group"/> (the product or area a check belongs
    /// to), a <see cref="Severity"/> and, for checks that did not run, a <see cref="Reason"/>.
    /// </summary>
    [Fluent]
    public sealed class TestRecord {
        /// <summary>Creates a record.</summary>
        /// <param name="container">The container key (a test file, usually its full path).</param>
        /// <param name="name">The test name (expanded, as reported).</param>
        /// <param name="status">How it ended: Pass, Fail, Error (could not run to a verdict), Investigate, Skip, NotRun, Warn
        /// (inconclusive) or Pending (not reported).</param>
        public TestRecord(string container, string name, StatusKind status) {
            Container = container ?? string.Empty;
            Name = name ?? string.Empty;
            Status = status;
        }

        /// <summary>The container key.</summary>
        public string Container { get; }

        /// <summary>The test name.</summary>
        public string Name { get; }

        /// <summary>How the test ended.</summary>
        public StatusKind Status { get; }

        /// <summary>The enclosing blocks, outermost first (Describe, Context).</summary>
        public IReadOnlyList<string> Blocks { get; set; } = new string[0];

        /// <summary>How long the test took.</summary>
        public TimeSpan Duration { get; set; }

        /// <summary>The failure message, or null.</summary>
        public string? Message { get; set; }

        /// <summary>The file of the failing line (or of the test), or null.</summary>
        public string? File { get; set; }

        /// <summary>The failing line (or the test's first line), or 0 when unknown.</summary>
        public int Line { get; set; }

        /// <summary>The exception type of an error that is not an assertion (shown before the message), or null.</summary>
        public string? ErrorType { get; set; }

        /// <summary>
        /// How serious the finding is when the check fails, or null. A summary shows the worst severity among the records
        /// that did not pass.
        /// </summary>
        public Severity? Severity { get; set; }

        /// <summary>
        /// The group a summary counts the record under (a product, an area, a category), or null to count it under its
        /// container.
        /// </summary>
        public string? Group { get; set; }

        /// <summary>
        /// A stable code for why a check was skipped or not run (<c>NotApplicable</c>, <c>ServiceNotConnected</c>,
        /// <c>DryRun</c>), or null. Summaries count skipped and not-run records by this code.
        /// </summary>
        public string? ReasonCode { get; set; }

        /// <summary>A sentence for why a check was skipped or not run, or null. Summaries use it when there is no code.</summary>
        public string? Reason { get; set; }

        /// <summary>
        /// The status for a test framework's result word: Passed, Failed, Skipped, Inconclusive and NotRun (Pester, xUnit,
        /// NUnit and MSTest use these words), Error (or Errored, Timeout), Investigate and NotExecuted. Inconclusive is a
        /// warning; anything else is Pending.
        /// </summary>
        /// <param name="result">The result word.</param>
        /// <returns>The status.</returns>
        public static StatusKind ParseStatus(string? result) {
            switch ((result ?? string.Empty).Trim().ToLowerInvariant()) {
                case "passed":
                case "pass":
                    return StatusKind.Pass;
                case "failed":
                case "fail":
                    return StatusKind.Fail;
                case "error":
                case "errored":
                case "timeout":
                case "timedout":
                    return StatusKind.Error;
                case "investigate":
                    return StatusKind.Investigate;
                case "skipped":
                case "skip":
                case "ignored":
                    return StatusKind.Skip;
                case "notrun":
                case "not run":
                case "notexecuted":
                    return StatusKind.NotRun;
                case "inconclusive":
                    return StatusKind.Warn;
                default:
                    return StatusKind.Pending;
            }
        }
        /// <summary>Whether the record stands for a block or container that failed outside a test (setup, teardown, discovery).</summary>
        public bool IsBlockFailure { get; set; }
    }
}
