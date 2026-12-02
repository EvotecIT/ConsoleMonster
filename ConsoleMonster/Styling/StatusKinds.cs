namespace ConsoleMonster.Styling {
    /// <summary>Helpers for <see cref="StatusKind"/>: theme token mapping and lenient parsing.</summary>
    public static class StatusKinds {
        /// <summary>Returns the theme token that colours a status.</summary>
        /// <param name="status">The status.</param>
        /// <returns>The token.</returns>
        public static ThemeToken ToToken(this StatusKind status) {
            switch (status) {
                case StatusKind.Running:
                    return ThemeToken.Running;
                case StatusKind.Pass:
                    return ThemeToken.Pass;
                case StatusKind.Fail:
                    return ThemeToken.Fail;
                case StatusKind.Warn:
                    return ThemeToken.Warn;
                case StatusKind.Skip:
                    return ThemeToken.Skip;
                case StatusKind.Info:
                    return ThemeToken.Info;
                case StatusKind.Unknown:
                    return ThemeToken.Muted;
                case StatusKind.None:
                    return ThemeToken.Subtle;
                case StatusKind.Error:
                    // The evidence-gap role: the check could not reach a verdict, which is not the same as a failure.
                    return ThemeToken.Gap;
                case StatusKind.Investigate:
                    return ThemeToken.Warn;
                case StatusKind.NotRun:
                    return ThemeToken.Muted;
                default:
                    return ThemeToken.Pending;
            }
        }

        // Semantic status roles have the same meaning in gauges, chart items and presented cells.
        // Muted/subtle/series colours are decorative and do not imply an outcome.
        internal static bool TryFromToken(ThemeToken token, out StatusKind status) {
            switch (token) {
                case ThemeToken.Pass: status = StatusKind.Pass; return true;
                case ThemeToken.Fail: status = StatusKind.Fail; return true;
                case ThemeToken.Warn: status = StatusKind.Warn; return true;
                case ThemeToken.Skip: status = StatusKind.Skip; return true;
                case ThemeToken.Running: status = StatusKind.Running; return true;
                case ThemeToken.Info: status = StatusKind.Info; return true;
                case ThemeToken.Pending: status = StatusKind.Pending; return true;
                default: status = default; return false;
            }
        }

        /// <summary>
        /// Parses a status word leniently, including PowerShell's own words: pass/passed/ok/success/done/completed,
        /// fail/failed/failure, warn/warning, skip/skipped/na, run/running/active/busy, pending/queued/waiting,
        /// info/information/verbose/debug, error/errored, investigate/review and notrun/not run/notexecuted.
        /// </summary>
        /// <remarks>
        /// Every <see cref="StatusKind"/> name parses back to itself, so <c>Error</c> is <see cref="StatusKind.Error"/>
        /// (a check that could not reach a verdict) and a status sent as its name through a live update keeps its meaning.
        /// </remarks>
        /// <param name="text">The word.</param>
        /// <param name="status">The status.</param>
        /// <returns>Whether the word was recognised.</returns>
        public static bool TryParse(string? text, out StatusKind status) {
            switch ((text ?? string.Empty).Trim().ToLowerInvariant()) {
                case "unknown":
                    status = StatusKind.Unknown;
                    return true;
                case "none":
                    status = StatusKind.None;
                    return true;
                case "pass":
                case "passed":
                case "ok":
                case "success":
                case "succeeded":
                case "done":
                case "complete":
                case "completed":
                    status = StatusKind.Pass;
                    return true;
                case "fail":
                case "failed":
                case "failure":
                case "errors":
                case "failures":
                    status = StatusKind.Fail;
                    return true;
                case "warn":
                case "warning":
                case "warnings":
                    status = StatusKind.Warn;
                    return true;
                case "skip":
                case "skipped":
                case "skips":
                case "na":
                case "n/a":
                    status = StatusKind.Skip;
                    return true;
                case "error":
                case "errored":
                    status = StatusKind.Error;
                    return true;
                case "investigate":
                case "investigation":
                case "review":
                    status = StatusKind.Investigate;
                    return true;
                case "notrun":
                case "not run":
                case "notexecuted":
                case "not executed":
                    status = StatusKind.NotRun;
                    return true;
                case "run":
                case "running":
                case "active":
                case "busy":
                case "inprogress":
                    status = StatusKind.Running;
                    return true;
                case "pending":
                case "queued":
                case "waiting":
                case "notstarted":
                    status = StatusKind.Pending;
                    return true;
                case "info":
                case "information":
                case "informational":
                case "verbose":
                case "debug":
                    status = StatusKind.Info;
                    return true;
                default:
                    status = StatusKind.Pending;
                    return false;
            }
        }

        // Worst first: a verdict that something is wrong, a check that could not reach one, one that needs a look, a
        // warning, then work still going, and only then the quiet outcomes.
        private static readonly StatusKind[] WorstOrder = {
            StatusKind.Fail, StatusKind.Error, StatusKind.Investigate, StatusKind.Warn, StatusKind.Running, StatusKind.Pending,
            StatusKind.Pass, StatusKind.Skip, StatusKind.NotRun
        };

        // The worst of several outcomes in WorstOrder, or None when there are none it ranks.
        internal static StatusKind Worst(System.Collections.Generic.IEnumerable<StatusKind> states) {
            int best = int.MaxValue;
            foreach (StatusKind state in states) {
                int rank = System.Array.IndexOf(WorstOrder, state);
                best = System.Math.Min(best, rank < 0 ? WorstOrder.Length : rank);
            }
            return best < WorstOrder.Length ? WorstOrder[best] : StatusKind.None;
        }

        /// <summary>The words <see cref="TryParse"/> accepts, for argument completion: the canonical names first, then PowerShell's words.</summary>
        public static System.Collections.Generic.IReadOnlyList<string> Words { get; } = new[] {
            "Pass", "Fail", "Warn", "Skip", "Info", "Running", "Pending", "Investigate", "NotRun", "Error",
            "Success", "Ok", "Passed", "Errored", "Failed", "Failure", "Warning", "Skipped", "Information", "Verbose", "Debug"
        };

        /// <summary>A short upper-case status word using session-scoped labels, then the active profile's language, then <see cref="Localization.WidgetLabels.Current"/>.</summary>
        /// <param name="status">The status.</param>
        /// <returns>The word.</returns>
        public static string ToWord(this StatusKind status) => Localization.WidgetLabels.Scoped is Localization.WidgetLabels scoped
            ? scoped.StatusWord(status) : status.ToWord(Terminal.GetCurrentProfile());

        /// <summary>A status word in the render context's language.</summary>
        /// <param name="status">The status.</param><param name="context">The rendering context.</param><returns>The localized word.</returns>
        public static string ToWord(this StatusKind status, Canvas.RenderContext context) => context.Labels.StatusWord(status);

        /// <summary>A status word in the profile's language, or the current fallback labels when no language is set.</summary>
        /// <param name="status">The status.</param><param name="profile">The rendering profile.</param><returns>The localized word.</returns>
        public static string ToWord(this StatusKind status, Capabilities.TerminalProfile profile) =>
            (profile.Language == null ? Localization.WidgetLabels.Current : Localization.WidgetLabels.For(profile.Language)).StatusWord(status);

        /// <summary>The English status word (PASS, FAIL...), for logs and machine-read output.</summary>
        /// <param name="status">The status.</param>
        /// <returns>The word.</returns>
        public static string ToEnglishWord(this StatusKind status) {
            switch (status) {
                case StatusKind.Running:
                    return "RUN";
                case StatusKind.Pass:
                    return "PASS";
                case StatusKind.Fail:
                    return "FAIL";
                case StatusKind.Warn:
                    return "WARN";
                case StatusKind.Skip:
                    return "SKIP";
                case StatusKind.Info:
                    return "INFO";
                case StatusKind.Unknown:
                    return "UNKNOWN";
                case StatusKind.None:
                    return "NONE";
                case StatusKind.Error:
                    return "ERROR";
                case StatusKind.Investigate:
                    return "INVESTIGATE";
                case StatusKind.NotRun:
                    return "NOTRUN";
                default:
                    return "WAIT";
            }
        }
    }
}
