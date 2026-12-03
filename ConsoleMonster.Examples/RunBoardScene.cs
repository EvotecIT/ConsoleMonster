using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Examples {
    /// <summary>
    /// Deterministic full-screen run boards shared by golden tests and website frames: a security assessment (six groups,
    /// 300 checks) and a release pipeline (stages and packages). Data is illustrative.
    /// </summary>
    public static class RunBoardScene {
        /// <summary>The scenes: <c>assessment</c> and <c>release</c>.</summary>
        public static IReadOnlyList<string> Scenes { get; } = new[] { "assessment", "release" };

        private static readonly string[] Areas = { "Identity", "Privileged access", "Mail flow", "Devices", "Collaboration", "Audit and logging" };

        private static readonly string[] Checks = {
            "Administrators sign in with phishing-resistant methods", "Legacy authentication is blocked for every user",
            "Guest invitations are limited to approved domains", "Break-glass accounts are excluded from conditional access",
            "Global administrators number between two and four", "Privileged roles are assigned just in time",
            "External forwarding of mail is disabled", "Mailbox auditing is enabled for every mailbox",
            "Devices must be compliant before they reach company data", "Disk encryption is enforced on managed laptops",
            "Anonymous sharing links expire within thirty days", "Teams meetings require the lobby for external users",
            "Audit log search is turned on", "Sign-in logs are retained for at least ninety days",
            "Self-service password reset requires two methods", "Application consent requires an administrator"
        };

        /// <summary>Creates the security assessment: 300 checks over six areas, the last area skipped, eight workers busy.</summary>
        /// <param name="final">Whether every check has finished.</param>
        /// <returns>The tracker.</returns>
        public static RunTracker Assessment(bool final = false) {
            TimeSpan clock = TimeSpan.Zero;
            int[] sizes = { 82, 46, 54, 48, 38, 32 };
            List<RunItem> items = new List<RunItem>();
            for (int area = 0; area < Areas.Length; area++) {
                for (int i = 0; i < sizes[area]; i++) {
                    int n = items.Count;
                    RunItem item = new RunItem(Checks[(n * 7 + area) % Checks.Length], "ORN." + (area + 1) + "." + (i + 1), Areas[area]) {
                        Severity = (Severity)((n * 5 + area) % 4)
                    };
                    items.Add(item);
                }
            }
            RunTracker tracker = new RunTracker(items, () => clock);
            int skippedFrom = items.Count - sizes[5];
            int finishTo = final ? skippedFrom : 168;
            for (int i = 0; i < finishTo; i++) {
                clock = TimeSpan.FromSeconds(i * 0.62 + Math.Sin(i * 0.31) * 1.4 + 2);
                tracker.StartItem(i, "collecting");
                StatusKind outcome = i % 11 == 3 || i % 17 == 5 || (i < 36 && i % 4 == 1) ? StatusKind.Fail : i % 23 == 7 ? StatusKind.Error : i % 19 == 2 ? StatusKind.Warn : i % 29 == 11 ? StatusKind.Investigate : StatusKind.Pass;
                double seconds = 0.12 + (i * 37 % 23) / 9.0 + (i % 13 == 0 ? 4.5 : 0) + (i % 31 == 0 ? 9 : 0);
                string? detail = outcome == StatusKind.Fail ? "3 accounts do not meet the requirement" : outcome == StatusKind.Error ? "The directory did not answer within 30 seconds" : outcome == StatusKind.Warn ? "Configured, but only for some users" : null;
                tracker.FinishItem(i, outcome, detail, TimeSpan.FromSeconds(seconds));
                tracker.Snapshot();
            }
            for (int i = skippedFrom; i < items.Count; i++) { tracker.FinishItem(i, StatusKind.Skip, "Not licensed for this tenant"); }
            if (!final) {
                for (int i = 168; i < 176; i++) {
                    clock = TimeSpan.FromSeconds(104 + (i - 168) * 0.35);
                    tracker.StartItem(i, i % 2 == 0 ? "evaluating" : "collecting");
                }
                clock = TimeSpan.FromSeconds(110);
            } else {
                clock = TimeSpan.FromSeconds(171);
                tracker.Complete();
            }
            return tracker;
        }

        private static readonly string[] Packages = { "Orion.Core", "Orion.Data", "Orion.Web", "Orion.Cli", "Orion.Agent", "Orion.Docs" };
        private static readonly string[] Steps = { "Restore", "Build", "Unit tests", "Integration tests", "Pack", "Sign", "Publish" };

        /// <summary>Creates the release pipeline: seven steps for each of six packages (one lane each), mid-way through the tests.</summary>
        /// <param name="final">Whether every step has finished.</param>
        /// <returns>The tracker.</returns>
        public static RunTracker Release(bool final = false) {
            TimeSpan clock = TimeSpan.Zero;
            List<RunItem> items = new List<RunItem>();
            foreach (string step in Steps) {
                foreach (string package in Packages) { items.Add(new RunItem(step, package, package)); }
            }
            RunTracker tracker = new RunTracker(items, () => clock);
            int finishTo = final ? items.Count : 20;
            for (int i = 0; i < finishTo; i++) {
                clock = TimeSpan.FromSeconds(i * 4.1 + 1);
                tracker.StartItem(i, "running");
                StatusKind outcome = i == 15 ? StatusKind.Fail : i == 13 ? StatusKind.Warn : StatusKind.Pass;
                double seconds = (i / 6) switch { 0 => 3.2 + i % 3, 1 => 11.5 + i % 4 * 2.5, 2 => 6 + i % 5 * 3.1, _ => 18 + i % 3 * 6 };
                tracker.FinishItem(i, outcome, outcome == StatusKind.Fail ? "2 of 418 tests failed: OrderTotals_Rounding, CsvExport_Quoting" : outcome == StatusKind.Warn ? "12 tests skipped on this platform" : null, TimeSpan.FromSeconds(seconds));
                tracker.Snapshot();
            }
            if (final) {
                clock = TimeSpan.FromSeconds(260);
                tracker.Complete();
            } else {
                for (int i = 20; i < 24; i++) { clock = TimeSpan.FromSeconds(84 + (i - 20) * 1.5); tracker.StartItem(i, "testing"); }
                clock = TimeSpan.FromSeconds(96);
            }
            return tracker;
        }

        /// <summary>The board for a scene, as a host would configure it.</summary>
        /// <param name="scene"><c>assessment</c> or <c>release</c>.</param>
        /// <param name="final">Whether the run has finished.</param>
        /// <returns>The board.</returns>
        public static RunBoard Board(string scene, bool final = false) {
            if (scene == "release") {
                RunBoard release = new RunBoard(Release(final)) {
                    Title = "Orion release", Version = "v4.2.0", Subtitle = "main · 6 packages", ItemsLabel = "steps", Workers = 4,
                    Wordmark = new Logo("ORION"), Stages = Stages(final, new[] { "Restore", "Build", "Test", "Pack and sign", "Publish" }, final ? 5 : 2)
                };
                release.Panel(new RunBoardPanel("Build", new KeyValueList().Add("Commit", "4f2c9e1 Ship the export queue").Add("Branch", "main").Add("Agent", "build-07 · 8 cores")) { Order = 0, Priority = 85 });
                release.Panel(new RunBoardPanel("Artifacts", Artifacts(final)) { Order = 60, Priority = 45 });
                release.Link("ctrl+c stops after the current step").Link("Logs", "https://ci.example.com/orion/builds/2041");
                return release;
            }
            RunBoard board = new RunBoard(Assessment(final)) {
                Title = "Orion assessment", Version = "v2.4.0", Subtitle = "contoso.com · read-only", ItemsLabel = "checks", Workers = 8,
                Wordmark = new Logo("ORION"), Stages = Stages(final, new[] { "Discover", "Collect", "Evaluate", "Report" }, final ? 4 : 2)
            };
            board.Panel(new RunBoardPanel("Target", Target()) { Caption = "3 of 4 connected", Order = 0, Priority = 85, MinHeight = 3 });
            board.Panel(new RunBoardPanel("Changes since last run", Changes()) { Caption = "23 hours ago", Order = 45, Priority = 45 });
            board.Panel(new RunBoardPanel("Severity × effort", snapshot => Effort(snapshot)) { Placement = RunBoardPlacement.Insights, Order = 30, Priority = 50, MinHeight = 5 });
            board.Link("Report", "https://orion.example.com/reports/contoso").Link("Docs", "https://orion.example.com/docs");
            return board;
        }

        private static Phases Stages(bool final, string[] names, int current) {
            Phases phases = new Phases("run-board-stages");
            for (int i = 0; i < names.Length; i++) {
                phases.Set(names[i], i < current ? StatusKind.Pass : i == current && !final ? StatusKind.Running : final ? StatusKind.Pass : StatusKind.Pending);
            }
            return phases;
        }

        private static IWidget Target() => new KeyValueList()
            .Add("Tenant", "Contoso Ltd · contoso.com")
            .Add("Account", "auditor@contoso.com · delegated")
            .Add("Directory", "connected", StatusKind.Pass)
            .Add("Mail", "connected", StatusKind.Pass)
            .Add("Devices", "connected", StatusKind.Pass)
            .Add("Collaboration", "not licensed", StatusKind.Skip);

        private static IWidget Changes() => new KeyValueList()
            .Add("Last run", "Mon 09:42 · 291 checks")
            .Add("New failures", "4", StatusKind.Fail)
            .Add("Fixed since", "9", StatusKind.Pass)
            .Add("Unchanged", "155");

        private static IWidget Artifacts(bool final) {
            KeyValueList list = new KeyValueList();
            foreach (string package in Packages.Take(3)) { list.Add(package + ".4.2.0.nupkg", final ? "signed" : "waiting", final ? StatusKind.Pass : StatusKind.Pending); }
            return list;
        }

        // Failed checks by severity and the effort to fix them: the quick wins are top left.
        private static IWidget Effort(RunSnapshot snapshot) {
            string[] efforts = { "Low", "Medium", "High" };
            Severity[] severities = { Severity.Critical, Severity.High, Severity.Medium, Severity.Low };
            Table table = new Table { Border = TableBorder.None }.Column("effort →").Column("Low", HorizontalAlignment.Right).Column("Medium", HorizontalAlignment.Right).Column("High", HorizontalAlignment.Right);
            RunItemSnapshot[] failed = snapshot.Items.Where(i => i.Status == StatusKind.Fail).ToArray();
            foreach (Severity severity in severities) {
                TableCell[] cells = new TableCell[efforts.Length + 1];
                cells[0] = new TableCell("[muted]" + severity + "[/]");
                for (int c = 0; c < efforts.Length; c++) {
                    int count = failed.Count(i => i.Severity == severity && i.Index % 3 == c);
                    string role = count == 0 ? "muted" : severity <= Severity.High && c == 0 ? "fail" : "text";
                    cells[c + 1] = new TableCell("[" + role + "]" + (count == 0 ? "·" : count.ToString(System.Globalization.CultureInfo.InvariantCulture)) + "[/]");
                }
                table.Row(cells);
            }
            return table;
        }

        /// <summary>Renders a board at a terminal size.</summary>
        /// <param name="scene"><c>assessment</c> or <c>release</c>.</param>
        /// <param name="width">Terminal columns.</param>
        /// <param name="height">Terminal rows.</param>
        /// <param name="theme">The theme.</param>
        /// <param name="final">Whether the run has finished.</param>
        /// <param name="depth">The colour tier.</param>
        /// <returns>The screen.</returns>
        public static CellBuffer Frame(string scene, int width, int height, ITheme theme, bool final = false, ColorDepth depth = ColorDepth.TrueColor) {
            TerminalProfile profile = TerminalProfile.Fixed(width, height, depth, depth == ColorDepth.None ? GlyphTier.Ascii : GlyphTier.Full);
            RenderContext context = new RenderContext(profile, theme, tick: 4);
            CellBuffer screen = new CellBuffer(width, height);
            Board(scene, final).Render(new Region(screen), context);
            return screen;
        }
    }
}
