using System;
using System.Linq;
using ConsoleMonster.Commands;
using ConsoleMonster.Live.Tails;
using ConsoleMonster.Rendering;

namespace ConsoleMonster.CLI.Monitoring {
    internal static class TailCommand {
        internal static Command Create() {
            var file = new Argument<string>("file") { Description = "A local log file." };
            var lines = new Option<int>("--lines") {
                DefaultValue = 10, Description = "Read the last 0 to 10000 completed lines before filtering (default 10)."
            }.Validate(value => value is < 0 or > 10000 ? "Lines must be between 0 and 10000." : null);
            var filter = new Option<string?>("--filter") { Description = "Keep lines containing this literal text, ignoring case." };
            var follow = new Option<bool>("--follow") { Description = "Follow new lines interactively. Use / to find and q to quit. Redirected output gets one snapshot." };
            var command = new Command("tail", "Show the last complete lines of a log file.") { file, lines, filter, follow };
            command.Examples.Add(new CommandExample("cmon tail service.log --follow --filter timeout"));
            command.SetAction(context => {
                var profile = Terminal.GetCurrentProfile();
                bool live = context.GetValue(follow) && MonitorView.CanWatch(profile);
                int history = context.GetValue(lines);
                using var source = new FileLogTail(context.GetValue(file), history, context.CancellationToken);
                var options = new LogTailOptions {
                    Live = live, Count = live ? 0 : 1, Capacity = Math.Max(1000, history),
                    Filter = context.GetValue(filter), HandleCancelKey = false
                };
                ConsoleLogTail.Run(() => source.ReadAvailable().Select(Clean).ToArray(), options, context.CancellationToken);
                return ExitCode.Success;
            });
            return command;
        }

        // Clean before fallback glyphs can replace ESC with '?' and leave the rest of the sequence visible.
        private static TailedLogEntry Clean(TailedLogEntry entry) {
            string text = TextSanitizer.Clean(entry.Text);
            return ReferenceEquals(text, entry.Text) ? entry : LogLineParser.Parse(text);
        }
    }
}
