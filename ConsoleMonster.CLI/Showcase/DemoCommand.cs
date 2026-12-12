using System.Threading;
using ConsoleMonster.Changes;
using ConsoleMonster.Commands;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Markdown;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Showcase {
    internal static class DemoCommand {
        internal static Command Create() {
            var print = new Option<bool>("--static") { Description = "Print the gallery examples without opening an interactive screen." };
            var command = new Command("demo", "Explore ConsoleMonster components using sample data. Redirect output to print the examples.") { print };
            command.Examples.Add(new CommandExample("cmon demo --static"));
            command.SetAction(call => {
                if (!call.GetValue(print) && InteractiveOptions.Default.ResolveMode() == InteractionMode.Rich) {
                    Browse(new ConsoleAppOptions {
                        SignalKeys = true,
                        Live = new LiveSessionOptions { HandleCancelKey = false, CaptureConsole = false, TaskbarProgress = false }
                    }, call.CancellationToken);
                } else {
                    Terminal.Write(Snapshot());
                }
                return ExitCode.Success;
            });
            return command;
        }

        private static readonly (string Time, int Median, int Tail)[] Samples = {
            ("09:00", 41, 79), ("09:05", 43, 82), ("09:10", 48, 96), ("09:15", 70, 181),
            ("09:20", 92, 317), ("09:25", 68, 165), ("09:30", 47, 94), ("09:35", 39, 78)
        };

        // This is a local example. The controls only edit state owned by this app run.
        internal static AppState Browse(ConsoleAppOptions options, CancellationToken token) {
            var grid = new Grid("Request time (ms)").Column("Time").Column("P50").Column("P95");
            var chart = new ChartView("Latency", Trend()) { LinkKey = "Point" };
            foreach (var sample in Samples) {
                grid.Row(sample.Time, sample.Time, sample.Median, sample.Tail);
                chart.PointLabels.Add(sample.Time);
            }
            using var samples = new DataGrid("Samples", grid) { LinkKey = "Point" };
            var latency = new Rows(
                new TextBlock("Select a row to move the chart cursor. Focus the chart and use + or - to zoom."),
                new Columns(samples, chart) { Gap = 2 });
            var checklist = new Rows(
                new TextBlock("Try editing the release checklist. Changes last only until you exit."),
                new TextInput("Service", "Orders API") { Label = "Service" },
                new Toggle("Drained", true) { Label = "First node drained" },
                new Toggle("Healthy") { Label = "Health checks passed" },
                new Toggle("Restored") { Label = "Traffic restored" });
            var tabs = new Tabs("Example")
                .Add("Latency", latency)
                .Add("Capacity", Capacity())
                .Add("Settings", checklist)
                .Add("Runbook", new DocumentViewer("Notes", Runbook()) { Height = 14, Label = "Rollout" })
                .Add("Diff", Comparison());
            var gallery = new Rows(
                new HeaderBar("ConsoleMonster gallery") { HeaderRight = "Orders API / sample data" },
                new TextBlock("Ctrl+PgUp/PgDn switch tabs   Tab moves focus   Esc exits") { Role = ThemeToken.Muted },
                tabs);
            return ConsoleApp.Run(gallery, options: options, cancellationToken: token);
        }

        private static IWidget Snapshot() {
            var table = new Table().Column("Time").Column("P50 (ms)").Column("P95 (ms)");
            foreach (var sample in Samples) { table.Values(sample.Time, sample.Median, sample.Tail); }
            return new Rows(
                new TextBlock("ConsoleMonster gallery / Orders API / sample data") { Role = ThemeToken.Header },
                table, new Panel(Trend(), "Request time"), Capacity(), Runbook(), Comparison()) { Gap = 1 };
        }

        private static LineChart Trend() {
            var chart = new LineChart { Unit = " ms" };
            foreach (var sample in Samples) {
                chart.Add("P50", sample.Median);
                chart.Add("P95", sample.Tail);
            }
            return chart;
        }

        private static Panel Capacity() => new Panel(new BarChart {
            Unit = "%", Maximum = 100, ShowTrack = true, Warning = 75, Critical = 90
        }.Add("api-01", 38).Add("api-02", 79).Add("db-01", 94).Add("cache-01", 52), "CPU utilisation");

        private static MarkdownView Runbook() => MarkdownConsole.Parse("""
            # Orders runbook

            ## Before the rollout

            - [x] Drain the first node.
            - [ ] Check the error rate.

            ## Health checks

            ```powershell
            Get-Service -Name 'Orders*' | Select-Object Name, Status
            ```

            > [!NOTE]
            > Wait for three healthy checks before restoring traffic.

            ## Rollback

            Restore the previous release and check the queue.
            """);

        private static TextDiffView Comparison() => new TextDiffView(TextDiff.Compare(
            "service = orders\nreplicas = 2\ntimeout = 10s\n", "service = orders\nreplicas = 3\ntimeout = 15s\n",
            new TextDiffOptions { ReferenceLabel = "Running configuration", DifferenceLabel = "Proposed configuration" }));
    }
}
