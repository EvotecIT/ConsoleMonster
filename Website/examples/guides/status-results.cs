// Show check results as status lines: a symbol and colour per result, the name, then a detail.
using ConsoleMonster;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

// Data: invented nightly checks; nothing is queried or changed.
var checks = new Check[]
{
    new("Backups completed", StatusKind.Pass, "02:10 · 41 GB"),
    new("Certificates", StatusKind.Pass, "next expiry in 64 days"),
    new("Disk space", StatusKind.Warn, "sql01 at 81%"),
    new("Replication", StatusKind.Fail, "dc02 last synced 3 h ago"),
    new("Patch window", StatusKind.Skip, "not scheduled tonight")
};

// Layout: one line per check, with its status and detail.
StatusList list = new StatusList();
foreach (var check in checks)
    list.Add(check.Name, check.Result, check.Note);

// Behaviour: print once.
Terminal.Write(list);

record Check(string Name, StatusKind Result, string Note);
