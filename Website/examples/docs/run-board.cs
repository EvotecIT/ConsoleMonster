using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

// A security assessment on the full-screen run board: 300 checks in six areas, eight at a time, with the host's own
// panels beside the built-in ones. The checks are simulated (a seeded random outcome and a short sleep), so the
// program runs anywhere in about half a minute; replace Check with real work. Invented tenant, checks and results.
string[] areas =
{
    "Identity", "Privileged access", "Mail flow", "Devices", "Collaboration", "Audit and logging"
};
int[] sizes = { 82, 46, 54, 48, 38, 32 };
string[] checks =
{
    "Administrators sign in with phishing-resistant methods",
    "Legacy authentication is blocked for every user",
    "Guest invitations are limited to approved domains",
    "Break-glass accounts are excluded from conditional access",
    "Global administrators number between two and four",
    "Privileged roles are assigned just in time", "External forwarding of mail is disabled",
    "Mailbox auditing is enabled for every mailbox",
    "Devices must be compliant before they reach company data",
    "Disk encryption is enforced on managed laptops",
    "Anonymous sharing links expire within thirty days",
    "Teams meetings require the lobby for external users"
};
List<RunItem> items = new List<RunItem>();
for (int area = 0; area < areas.Length; area++)
{
    for (int i = 0; i < sizes[area]; i++)
    {
        string name = checks[(items.Count * 7 + area) % checks.Length];
        string id = "ORN." + (area + 1) + "." + (i + 1);
        Severity severity = (Severity)((items.Count * 5 + area) % 4);
        items.Add(new RunItem(name, id, areas[area]) { Severity = severity });
    }
}

Phases stages = new Phases("stages");
string[] stageNames = { "Discover", "Collect", "Evaluate", "Report" };
foreach (string stage in stageNames) { stages.Set(stage); }

LiveRunOptions options = new LiveRunOptions
{
    Title = "Orion assessment",
    Layout = RunLayout.Board
};
using LiveRun run = new LiveRun(items, options);
RunBoard board = run.Board!;
board.Version = "v2.4.0";
board.Subtitle = "contoso.com · read-only";
board.ItemsLabel = "checks";
board.Workers = 8;
board.Wordmark = new Logo("ORION");
board.Stages = stages;
board.Panel(new RunBoardPanel("Target", new KeyValueList()
    .Add("Tenant", "Contoso Ltd · contoso.com")
    .Add("Account", "auditor@contoso.com · delegated")
    .Add("Directory", "connected", StatusKind.Pass)
    .Add("Mail", "connected", StatusKind.Pass)
    .Add("Collaboration", "not licensed", StatusKind.Skip))
{ Caption = "2 of 3 connected", Order = 0, Priority = 85 });
board.Panel(new RunBoardPanel("Changes since last run", new KeyValueList()
    .Add("Last run", "Mon 09:42 · 291 checks")
    .Add("New failures", "4", StatusKind.Fail)
    .Add("Fixed since", "9", StatusKind.Pass))
{ Caption = "23 hours ago", Order = 45, Priority = 45 });
board.Link("Report", "https://orion.example.com/reports/contoso");

// The board is on screen now: stage changes go through the run, which applies them between frames.
PhasesHandle track = stages.Handle(run.Dispatcher);
track.Complete("Discover");
track.Complete("Collect");
track.Start("Evaluate");
int skippedFrom = items.Count - sizes[5];
for (int i = skippedFrom; i < items.Count; i++)
{
    run.Finished(i, StatusKind.Skip, "Not licensed for this tenant");
}
int next = -1;

// Each worker takes the next check until none is left or Ctrl+C cancels the run.
Task[] workers = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
{
    while (!run.Cancellation.IsCancellationRequested)
    {
        int i = Interlocked.Increment(ref next);
        if (i >= skippedFrom) { break; }
        run.Started(i, i % 2 == 0 ? "evaluating" : "collecting");
        (StatusKind outcome, string? detail) = Check(i);
        run.Finished(i, outcome, detail);
    }
})).ToArray();
Task.WaitAll(workers);
track.Complete("Evaluate",
    run.Cancellation.IsCancellationRequested ? StatusKind.Skip : StatusKind.Pass);
track.Complete("Report");
run.Complete();

// The simulated check: a short wait and a seeded outcome, so every run finds the same things.
static (StatusKind Outcome, string? Detail) Check(int index)
{
    Random random = new Random(index);
    Thread.Sleep(60 + random.Next(900) + (index % 13 == 0 ? 1500 : 0));
    if (index % 11 == 3 || index % 17 == 5) { return (StatusKind.Fail, "3 accounts do not meet the requirement"); }
    if (index % 23 == 7) { return (StatusKind.Error, "The directory did not answer within 30 seconds"); }
    if (index % 19 == 2) { return (StatusKind.Warn, "Configured, but only for some users"); }
    return (StatusKind.Pass, null);
}
