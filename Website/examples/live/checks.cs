using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

// Nightly checks: six categories on six domain controllers, four at a time. Each result lands in the
// category x target map, coloured by the worst outcome. Invented targets, results and timings.
string[] categories = { "Replication", "DNS", "Kerberos", "Certificates", "Group Policy", "Time" };
string[] targets = { "dc01", "dc02", "dc03", "dc04", "dc05", "dc06" };
List<RunItem> items = new List<RunItem>();
foreach (string target in targets)
{
    foreach (string category in categories)
    {
        items.Add(new RunItem(category, target + ".corp.example", category));
    }
}

// What the checks find: everything else passes. dc06 is offline, so its checks are not run.
Dictionary<string, (StatusKind Outcome, string Message, Severity? Severity)> findings = new()
{
    ["Replication dc03"] = (StatusKind.Fail, "no inbound replication from dc05 for 4h", Severity.High),
    ["Certificates dc05"] = (StatusKind.Fail, "CA certificate expires in 9 days", Severity.Critical),
    ["DNS dc02"] = (StatusKind.Warn, "scavenging is disabled on 2 zones", null),
    ["Group Policy dc05"] = (StatusKind.Warn, "SYSVOL has 37 files in the DFSR backlog", null),
    ["Kerberos dc04"] = (StatusKind.Error, "WinRM did not answer within 30 s", null),
    ["Certificates dc01"] = (StatusKind.Investigate, "2 templates let the requester supply a name", null),
    ["Time dc03"] = (StatusKind.Skip, "the PDC emulator is checked from dc01", null)
};
SimulatedClock clock = new SimulatedClock();
RunTracker tracker = new RunTracker(items, clock.Read);
RunDashboard dashboard = new RunDashboard(tracker)
{
    Title = "Nightly checks",
    ShowMap = true,
    Workers = 4
};
LiveSessionOptions options = new LiveSessionOptions
{
    Clock = clock.Read,
    Summary = new RunSummary(tracker) { Title = "Nightly checks" }
};
using (LiveSession session = new LiveSession(dashboard, options))
{
    session.Run(Check);
}

// <more>
// Four workers take the checks in order; the simulated clock moves to whichever finishes next.
void Check(LiveSession session)
{
    const int Workers = 4;
    Queue<int> queue = new Queue<int>(Enumerable.Range(0, items.Count));
    List<(int Index, TimeSpan End)> running = new List<(int Index, TimeSpan End)>();
    while (queue.Count > 0 || running.Count > 0)
    {
        while (running.Count < Workers && queue.Count > 0)
        {
            int index = queue.Dequeue();
            tracker.StartItem(index, "collecting");
            running.Add((index, clock.Elapsed + Duration(index)));
        }

        (int Index, TimeSpan End) next = running.MinBy(r => r.End);
        while (clock.Elapsed < next.End)
        {
            TimeSpan slice = TimeSpan.FromTicks(Math.Min(TimeSpan.FromMilliseconds(250).Ticks,
                (next.End - clock.Elapsed).Ticks));
            session.Delay(slice);
            clock.Advance(slice);
        }

        running.Remove(next);
        RunItem item = items[next.Index];
        string key = item.Group + " " + item.Target.Split('.')[0];
        if (item.Target.StartsWith("dc06"))
        {
            tracker.FinishItem(next.Index, StatusKind.NotRun, "dc06 is offline");
        }
        else if (findings.TryGetValue(key, out var finding))
        {
            item.Severity = finding.Severity;
            tracker.FinishItem(next.Index, finding.Outcome, finding.Message, default,
                finding.Outcome == StatusKind.Error);
        }
        else
        {
            tracker.FinishItem(next.Index, StatusKind.Pass);
        }
    }

    tracker.Complete();
    session.Delay(TimeSpan.FromMilliseconds(1500));
}

// Checks take 0.8 to 3.3 seconds; an offline target answers at once.
TimeSpan Duration(int index) => items[index].Target.StartsWith("dc06")
    ? TimeSpan.FromMilliseconds(100)
    : TimeSpan.FromSeconds(0.8 + index * 7 % 11 * 0.25);
    // </more>
