using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Commands;
using ConsoleMonster.Interactive;
using ConsoleMonster.Output;

namespace ConsoleMonster.CLI.Applications {
    internal static class PickCommand {
        internal static Command Create() {
            var values = new ListArgument<string>("choices") { Optional = true, Description = "Choices, or pipe one choice per line." };
            var filter = new Option<string>("--filter") { Description = "Print the first line containing this text, ignoring case." };
            var first = new Option<bool>("--first") { Description = "Print the first nonempty item without prompting. cmon asks only in a terminal; in CI jobs, scheduled tasks and services use this or --filter." };
            var command = new Command("pick", "Select one item and print just its value.") { values, filter, first };
            command.Examples.Add(new CommandExample("git branch --format='%(refname:short)' | cmon pick"));
            command.SetAction(async ctx => {
                var items = new List<string>();
                foreach (string value in ctx.GetValue(values)) { Add(items, value); }
                if (items.Count == 0 && Console.IsInputRedirected) {
                    // A redirected console pipe may block synchronously until the next write.
                    await Task.Run(() => ReadItems(items, ctx.CancellationToken), ctx.CancellationToken)
                        .WaitAsync(ctx.CancellationToken).ConfigureAwait(false);
                }
                if (items.Count == 0) { throw new ArgumentException("Supply choices or pipe one nonempty item per line."); }
                string? answer;
                if (ctx.ParseResult.IsGiven(filter)) {
                    string match = ctx.GetValue(filter);
                    answer = items.FirstOrDefault(value => value.Contains(match, StringComparison.OrdinalIgnoreCase));
                    if (answer == null) { return ExitCode.Failure; }
                } else if (ctx.GetValue(first)) {
                    answer = items[0];
                } else if (InteractiveOptions.Default.ResolveMode() == InteractionMode.Rich) {
                    if (!Pick(items, null, ctx.CancellationToken, out answer)) { return ExitCode.Cancelled; }
                } else if (OpenTerminal() is ControllingTerminal terminal) {
                    // Standard input or output carries data here, as in $(cmon pick), so the question goes to the terminal itself.
                    using (terminal) {
                        if (!Pick(items, new InteractiveOptions { Target = terminal }, ctx.CancellationToken, out answer)) { return ExitCode.Cancelled; }
                    }
                } else {
                    answer = await ChooseLine(items, ctx.CancellationToken).ConfigureAwait(false);
                    if (answer == null) { return ExitCode.Cancelled; }
                }
                var writer = ctx.App.Output?.Writer;
                if (writer == null) { Console.WriteLine(answer); }
                else { writer.Write(answer + "\n"); writer.Flush(); }
                return ExitCode.Success;
            });
            return command;
        }

        private static bool Pick(List<string> items, InteractiveOptions? options, CancellationToken token, out string? answer) =>
            new SelectPrompt<string>("Pick an item", items) { ShowSummary = false }.TryShow(out answer, options, token);

        // The terminal behind redirected standard streams, or null when there is none, nobody can answer, or it cannot draw the picker.
        private static ControllingTerminal? OpenTerminal() {
            if (InteractiveOptions.Default.IsNonInteractive || !(Console.IsInputRedirected || Console.IsOutputRedirected)) { return null; }
            // CI does not acquire console input, not even to look at it.
            if (Terminal.GetCurrentProfile().IsContinuousIntegration) { return null; }
            ControllingTerminal? terminal = ControllingTerminal.TryOpen();
            if (terminal == null) { return null; }
            TerminalProfile profile = terminal.Profile;
            if (profile.Mode == OutputMode.Interactive && profile.SupportsVirtualTerminal && !profile.IsAccessible) { return terminal; }
            terminal.Dispose();
            return null;
        }

        private static void Add(List<string> items, string line) {
            if (string.IsNullOrWhiteSpace(line)) { return; }
            if (line.Length > 8192 || items.Count >= 50000) { throw new InvalidDataException("Pick accepts 50,000 lines of up to 8,192 characters."); }
            if (line.Any(c => char.IsControl(c) && c != '\t')) { throw new InvalidDataException("Choices must be plain text without control characters."); }
            items.Add(line);
        }

        private static async Task ReadItems(List<string> items, CancellationToken token) {
            using var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8, true);
            var buffer = new char[8192];
            var source = new StringBuilder();
            int count;
            while ((count = await input.ReadAsync(buffer.AsMemory(), token)) != 0) {
                if (source.Length + count > 4 * 1024 * 1024) { throw new InvalidDataException("Pick accepts up to 4,194,304 characters."); }
                source.Append(buffer, 0, count);
            }
            using var lines = new StringReader(source.ToString());
            while (lines.ReadLine() is string line) { Add(items, line); }
        }

        // Numbered lines for terminals that cannot draw the picker, and for screen readers. The question goes to standard error,
        // so standard output holds only the answer.
        private static async Task<string?> ChooseLine(List<string> items, CancellationToken token) {
            const string unavailable = "Picking needs a terminal. Use --filter or --first in automation.";
            if (Console.IsErrorRedirected || Terminal.GetCurrentProfile().IsContinuousIntegration || InteractiveOptions.Default.IsNonInteractive) {
                throw new InvalidOperationException(unavailable);
            }
            StreamReader? tty = null;
            if (Console.IsInputRedirected) {
                try {
                    string device = OperatingSystem.IsWindows() ? @"\\.\CONIN$" : "/dev/tty";
                    tty = new StreamReader(new FileStream(device, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), Console.InputEncoding);
                } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) {
                    throw new InvalidOperationException(unavailable, ex);
                }
            }
            using (tty) {
                TextReader reader = tty ?? Console.In;
                var shown = items;
                int start = 0;
                while (true) {
                    token.ThrowIfCancellationRequested();
                    int end = Math.Min(start + 15, shown.Count);
                    for (int i = start; i < end; i++) { Console.Error.WriteLine($"{i + 1,4}  {shown[i]}"); }
                    Console.Error.Write($"Pick  ({shown.Count})  number, /filter, n/p page, Enter cancel > ");
                    string? input = await Task.Run(reader.ReadLine, token).WaitAsync(token);
                    if (string.IsNullOrWhiteSpace(input)) { return null; }
                    if (input.StartsWith("/", StringComparison.Ordinal)) {
                        string text = input.Substring(1);
                        shown = items.Where(s => s.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
                        start = 0;
                    } else if (input == "n" && end < shown.Count) { start = end; }
                    else if (input == "p") { start = Math.Max(0, start - 15); }
                    else if (int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index >= 1 && index <= shown.Count) {
                        return shown[index - 1];
                    }
                }
            }
        }
    }
}
