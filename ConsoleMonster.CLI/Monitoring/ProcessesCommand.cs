using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Commands;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Monitoring {
    internal static class ProcessesCommand {
        internal static Command Create() {
            var once = MonitorView.Once();
            var filter = new Option<string?>("--filter") { Description = "Match a name substring (case-insensitive) or an exact numeric PID." };
            var sort = new Option<string>("--sort") {
                DefaultValue = "memory", Description = "Order by working set (memory), cumulative CPU seconds (cpu) or process ID (pid)."
            }.AcceptOnly("memory", "cpu", "pid");
            var limit = new Option<int>("--limit") {
                DefaultValue = 15, Description = "Show 1 to 1000 processes (default 15)."
            }.Validate(value => value is < 1 or > 1000 ? "Limit must be between 1 and 1000." : null);
            var command = new Command("processes", "Inspect local processes. Refreshes every two seconds until Ctrl+C.") {
                once, filter, sort, limit
            };
            command.Examples.Add(new CommandExample("cmon processes --filter dotnet --sort cpu --once"));
            command.SetAction(context => {
                MonitorView.Show("Processes", context.GetValue(once),
                    rows => Render(rows, context.GetValue(filter), context.GetValue(sort), context.GetValue(limit)),
                    context.CancellationToken);
                return ExitCode.Success;
            });
            return command;
        }

        internal static IWidget Render(IReadOnlyList<ProcessSnapshot> rows, string? filter, string sort, int limit) {
            IEnumerable<ProcessSnapshot> matches = rows;
            if (!string.IsNullOrEmpty(filter)) {
                matches = int.TryParse(filter, NumberStyles.None, CultureInfo.InvariantCulture, out int id)
                    ? rows.Where(row => row.Id == id)
                    : rows.Where(row => row.Name.Contains(filter, StringComparison.OrdinalIgnoreCase));
            }
            var ordered = sort.ToLowerInvariant() switch {
                "pid" => matches.OrderBy(row => row.Id),
                "cpu" => matches.OrderByDescending(row => row.CpuTime).ThenBy(row => row.Id),
                _ => matches.OrderByDescending(row => row.WorkingSet).ThenBy(row => row.Id)
            };
            var table = new Table().Column("PID", HorizontalAlignment.Right).Column("Process")
                .Column("Working set (MiB)", HorizontalAlignment.Right).Column("CPU time (s)", HorizontalAlignment.Right);
            int count = 0;
            foreach (ProcessSnapshot row in ordered.Take(limit)) {
                table.PlainRow(row.Id.ToString(CultureInfo.InvariantCulture), row.Name,
                    (row.WorkingSet / 1048576d)?.ToString("F1", CultureInfo.InvariantCulture) ?? "-",
                    row.CpuTime?.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture) ?? "-");
                count++;
            }
            return count == 0 ? TextBlock.Plain("No matching processes.") : table;
        }
    }
}
