using ConsoleMonster.Dumping;

Server[] servers = [
    new("web-01", 91, "Running"),
    new("web-02", 34, "Running"),
    new("sql-01", 88, "Degraded")
];

string[] busy = servers
    .Dump("All servers")
    .Where(server => server.Load > 80)
    .OrderByDescending(server => server.Load)
    .Dump("Busy")
    .Select(server => server.Name)
    .ToArray();

servers[2].Dump("One server");

record Server(string Name, int Load, string Status);
