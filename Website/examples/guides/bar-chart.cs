// Draw a bar per value, coloured where it crosses a warning or critical threshold.
using ConsoleMonster;
using ConsoleMonster.Widgets;

// Data: invented disk use per server, in percent of capacity.
var disks = new Disk[]
{
    new("fs01", 62),
    new("fs02", 81),
    new("sql01", 93),
    new("web01", 40),
    new("web02", 57)
};

// Layout: one bar per server; Maximum makes each bar a share of 100.
BarChart chart = new BarChart
{
    Unit = "%",
    Maximum = 100,
    Warning = 80,
    Critical = 90
};
foreach (var disk in disks)
    chart.Add(disk.Server, disk.Used);

// Behaviour: print once.
Terminal.Write(chart);

record Disk(string Server, int Used);
