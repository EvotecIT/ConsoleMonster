// Show nested data as a tree, with a status and a detail on any node.
using ConsoleMonster;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

// Layout: the title is the root; Add returns the new node, so its children hang from it.
Tree tree = new Tree("[bold]contoso.example[/]");

TreeNode warsaw = tree.Add("Warsaw", StatusKind.Pass, "2 servers");
warsaw.Add("dc01", StatusKind.Pass, "domain controller");
warsaw.Add("fs01", StatusKind.Pass, "file server");

TreeNode berlin = tree.Add("Berlin", StatusKind.Warn, "3 servers");
berlin.Add("dc02", StatusKind.Fail, "replication 3 h behind");
berlin.Add("sql01", StatusKind.Warn, "disk at 81%");
berlin.Add("web01", StatusKind.Pass, "web server");

TreeNode lisbon = tree.Add("Lisbon", null, "planned");
lisbon.Add("no servers yet");

// Behaviour: print once.
Terminal.Write(tree);
