using System;
using System.Globalization;

namespace ConsoleMonster {
    public static partial class ContinuousIntegration {
        /// <summary>
        /// Moves the task's progress indicator: Azure Pipelines <c>##vso[task.setprogress value=42;]label</c>. GitHub Actions
        /// and GitLab CI have no progress command, and ordinary terminals draw their own progress, so elsewhere this does
        /// nothing. <see cref="ProgressHeartbeat"/> calls it with each line it writes.
        /// </summary>
        /// <param name="percent">The percentage done, 0 to 100.</param>
        /// <param name="label">What is in progress (the task's progress caption), or null.</param>
        /// <param name="write">Optional host stdout sink; receives the complete command line.</param>
        /// <returns>Whether a progress command was written.</returns>
        public static bool ReportProgress(int percent, string? label = null, Action<string>? write = null) {
            if (percent < 0 || percent > 100) { throw new ArgumentOutOfRangeException(nameof(percent)); }
            if (Provider != ContinuousIntegrationProvider.Azure) { return false; }
            lock (OutputGate) {
                Write("##vso[task.setprogress value=" + percent.ToString(CultureInfo.InvariantCulture) + ";]" + AzureEscape(SingleLine(label ?? string.Empty)), write);
            }
            return true;
        }
    }
}
