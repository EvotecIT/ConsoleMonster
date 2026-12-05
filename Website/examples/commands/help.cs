using ConsoleMonster.Commands;

// A small audit tool with one subcommand. Run without arguments, it shows the help for "audit scan",
// the page a user gets from "audit scan --help".
Option<string[]> servers = new Option<string[]>("--server", "-s") {
    Description = "Servers to scan, separated by commas.",
    ValueName = "name",
    Required = true,
    Separator = ','
};
Option<string> depth = new Option<string>("--depth", "-d") {
    Description = "How much to check on each server.",
    DefaultValue = "quick"
}.AcceptOnly("quick", "full");
Option<TimeSpan> timeout = new Option<TimeSpan>("--timeout") {
    Description = "How long to wait for one server, such as 30s or 2m.",
    DefaultValue = TimeSpan.FromSeconds(30),
    Group = "Connection"
};
Option<bool> dryRun = new Option<bool>("--dry-run") {
    Description = "List the checks without running them.",
    Group = "Connection"
};
Argument<string> report = new Argument<string>("report") {
    Description = "Where to save the report."
};

Command scan = new Command("scan",
    "Scans servers and writes a report.") { servers, depth, timeout, dryRun, report };
scan.Examples.Add(new CommandExample("audit scan -s DC1,DC2 --depth full report.html",
    "Two domain controllers, every check"));
scan.SetAction(context => 0);

CommandApp app = new CommandApp("audit", "Checks servers against the baseline.") { scan };
app.Version = "1.4.0";
return app.Run(args.Length > 0 ? args : new[] { "scan", "--help" });
