using ConsoleMonster.Dumping;

// Each row appears when its check finishes, and every item still reaches the loop.
int failed = 0;
await foreach (Check check in RunChecks().Dump("Checks")) {
    if (check.Status == "Fail") { failed++; }
}
$"{failed} failed".Dump();

static async IAsyncEnumerable<Check> RunChecks() {
    Check[] checks = [
        new("DNS", "Pass", 42),
        new("Certificate", "Warn", 118),
        new("Backup", "Fail", 187),
        new("Disk space", "Pass", 23)
    ];
    foreach (Check check in checks) {
        await Task.Delay(check.Milliseconds);
        yield return check;
    }
}

record Check(string Name, string Status, int Milliseconds);
