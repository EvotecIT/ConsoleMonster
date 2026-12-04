using System;
using System.IO;
using ConsoleMonster.Commands;
using ConsoleMonster.Output;

// Parsing converts enums, durations and lists and draws help without reflection over members; prove it after trimming.
internal static class CommandsSmoke {
    private enum Mode { Fast, Thorough }

    [Flags]
    private enum Rights { None = 0, Read = 1, Write = 2 }

    internal static void Run() {
        var domain = new Argument<string>("domain");
        var mode = new Option<Mode>("--mode") { DefaultValue = Mode.Fast };
        var timeout = new Option<TimeSpan>("--timeout");
        var tags = new ListOption<int>("--tag") { Separator = ',' };
        var modes = new Option<Mode[]>("--also") { Separator = ',' };
        var rights = new Option<Rights>("--rights");
        string seen = string.Empty;
        var scan = new Command("scan", "Checks a domain.") { domain, mode, timeout, tags, modes, rights };
        scan.SetAction(context => { seen = context.GetValue(domain) + "|" + context.GetValue(mode) + "|" + context.GetValue(timeout).TotalSeconds + "|" + string.Join("+", context.GetValue(tags)) + "|" + string.Join("+", context.GetValue(modes)) + "|" + (int)context.GetValue(rights); });
        var output = new StringWriter();
        var app = new CommandApp("dnscheck") { scan };
        app.Output = new WriterTarget(output, 80);
        app.ErrorOutput = new WriterTarget(new StringWriter(), 80);
        app.HandleCancelKey = false;

        if (app.Run(new[] { "scan", "example.org", "--mode", "thorough", "--timeout", "1m", "--tag", "1,2", "--also", "fast,thorough", "--rights", "read,write" }) != ExitCode.Success
            || seen != "example.org|Thorough|60|1+2|Fast+Thorough|3") {
            throw new InvalidOperationException("The native command line did not convert its values: " + seen);
        }
        if (app.Run(new[] { "scan", "--help" }) != ExitCode.Success || !output.ToString().Contains("--mode <fast|thorough>", StringComparison.Ordinal)) {
            throw new InvalidOperationException("Native command help is missing the enumeration's values.");
        }
        if (app.Run(new[] { "scan", "example.org", "--mode", "slow" }) != ExitCode.Usage) {
            throw new InvalidOperationException("The native command line accepted an unknown enumeration value.");
        }
    }
}
