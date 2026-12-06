// Show a summary of settings as aligned key and value pairs in a panel.
using ConsoleMonster;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

// Layout: plain pairs first; a status adds a mark to its value.
KeyValueList pairs = new KeyValueList()
    .Add("Application", "Orders API")
    .Add("Version", "4.2.1")
    .Add("Environment", "staging")
    .Add("Region", "westeurope")
    .Add("Health check", "passing", StatusKind.Pass)
    .Add("Migration", "waiting for approval", StatusKind.Warn);
Panel summary = new Panel(pairs, "Deployment");

// Behaviour: print once.
Terminal.Write(summary);
