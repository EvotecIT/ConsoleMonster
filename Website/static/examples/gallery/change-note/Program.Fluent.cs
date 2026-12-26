// Write a change note below the command line, with the changed files still in view.
// All data is synthetic and inline; no repository is read or changed.
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;
using ConsoleMonster;

// Data: fictional inputs kept in memory.
var files = new ChangedFile[]
{
    new("src/Orders.cs", 42, 7),
    new("src/Prices.cs", 5, 5),
    new("docs/orders.md", 18, 0)
};

// Layout: construct the widgets shown on screen.
IWidget Advice(string note)
{
    int length = note.Split('\n')[0].Length;
    if (length == 0)
        return Ui.Markup("[muted]Start with a short title.[/]");
    return length > 50
        ? Ui.Markup($"[warn]The title has {length} characters. Keep it under 50.[/]")
        : Ui.Markup($"[pass]The title has {length} characters.[/]");
}

var table = Ui.Table(files)
    .Column(file => file.File)
    .Column(file => file.Added)
    .Column(file => file.Removed);
Rows layout = Ui.Rows().Content(rowsContent =>
{
    rowsContent.Add(table);
    rowsContent.TextEditor(textEditor => textEditor.Key("Note")
        .Label("Change note")
        .Syntax("markdown")
        .Height(6));
    rowsContent.Binding(binding => binding.ContentBy(state => Advice(state.Get<string>("Note",
        string.Empty))));
});

// Behaviour: the app takes only the rows it needs and leaves the note in the scrollback; Escape finishes.
ConsoleApp.Run(layout, options =>
{
    options.Inline().KeepView();
}, null);

record ChangedFile(string File, int Added, int Removed);
