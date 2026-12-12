using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Commands;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Monitoring {
    internal static class DashboardCommand {
        internal static Command Create() {
            var once = MonitorView.Once();
            var command = new Command("dashboard", "Show host uptime, working sets and cumulative CPU time. Refreshes every two seconds until Ctrl+C.") { once };
            command.Examples.Add(new CommandExample("cmon dashboard --once"));
            command.SetAction(context => {
                MonitorView.Show("System dashboard", context.GetValue(once), Render, context.CancellationToken);
                return ExitCode.Success;
            });
            return command;
        }

        private static IWidget Render(IReadOnlyList<ProcessSnapshot> rows) {
            TimeSpan uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
            var body = new Rows { Gap = 1 };
            body.Add(TextBlock.Plain($"Uptime {uptime.Days}d {uptime.Hours}h {uptime.Minutes}m   Available CPUs {Environment.ProcessorCount}   Processes {rows.Count}"));
            body.Add(Chart(rows, "Largest working sets (MiB)", row => row.WorkingSet / 1048576d, ThemeToken.Series1));
            body.Add(Chart(rows, "Cumulative CPU time (seconds)", row => row.CpuTime?.TotalSeconds, ThemeToken.Series2));
            return body;
        }

        private static IWidget Chart(IReadOnlyList<ProcessSnapshot> rows, string heading, Func<ProcessSnapshot, double?> measure, ThemeToken role) {
            var chart = new BarChart { Role = role, ShowTrack = true };
            foreach (var item in rows.Select(row => new { Row = row, Value = measure(row) })
                         .Where(item => item.Value.HasValue).OrderByDescending(item => item.Value).ThenBy(item => item.Row.Id).Take(5)) {
                chart.Add($"{item.Row.Id} {item.Row.Name}", item.Value.GetValueOrDefault());
            }
            IWidget data = chart.Items.Count > 0 ? chart : TextBlock.Plain("No measurements available.");
            return new Rows(TextBlock.FromMarkup("[accent]" + heading + "[/]"), data);
        }
    }
}
