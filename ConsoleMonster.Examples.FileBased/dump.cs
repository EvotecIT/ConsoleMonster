#!/usr/bin/env dotnet
#:package ConsoleMonster@*

// dotnet run dump.cs
using ConsoleMonster.Dumping;

Server[] servers = [
    new("web-01", 91, "Running", new("eu-west", 3)),
    new("web-02", 34, "Running", new("eu-west", 3)),
    new("sql-01", 88, "Degraded", new("us-east", 2)),
];

// Dump returns what it shows, so it fits inside a chain.
string[] busy = servers
    .Dump("All servers")
    .Where(server => server.Load > 80)
    .OrderByDescending(server => server.Load)
    .Dump("Busy")
    .Select(server => server.Name)
    .ToArray()
    .Dump("Names");

servers[0].Dump("One server");
new { Checked = servers.Length, Busy = busy.Length }.Dump("Summary");

record Region(string Code, int Zones);
record Server(string Name, int Load, string Status, Region Region);
