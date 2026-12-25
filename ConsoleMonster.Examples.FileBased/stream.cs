#!/usr/bin/env dotnet
#:package ConsoleMonster@*

// dotnet run stream.cs
using ConsoleMonster.Dumping;

// The table grows as each check finishes, and every item still reaches the loop.
int failed = 0;
await foreach (Check check in RunChecks().Dump("Checks")) {
    if (check.Status == "Fail") { failed++; }
}
Console.WriteLine($"{failed} failed");

static async IAsyncEnumerable<Check> RunChecks() {
    (string Name, string Status)[] checks = [("DNS", "Pass"), ("Certificate", "Warn"), ("Backup", "Fail"), ("Disk space", "Pass")];
    foreach ((string name, string status) in checks) {
        await Task.Delay(300);
        yield return new Check(name, status, Random.Shared.Next(20, 200));
    }
}

record Check(string Name, string Status, int Milliseconds);
