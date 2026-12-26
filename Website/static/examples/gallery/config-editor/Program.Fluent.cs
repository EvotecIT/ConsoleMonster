// Edit a JSON configuration with colours, find and replace, and a check that runs as you type.
// All data is synthetic and inline; no file is read or written.
using System.Text.Json;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;
using ConsoleMonster;

// Data: fictional inputs kept in memory.
string json = string.Join("\n",
    "{",
    "  \"name\": \"orders\",",
    "  \"port\": 8080,",
    "  \"workers\": 4,",
    "  \"logging\": \"info\"",
    "}");

// Layout: construct the widgets shown on screen.
IWidget Check(string text)
{
    try
    {
        using JsonDocument settings = JsonDocument.Parse(text);
        string? name = settings.RootElement.GetProperty("name").GetString();
        int port = settings.RootElement.GetProperty("port").GetInt32();
        return port > 65535
            ? Ui.Markup("[fail]The port must be 65535 or lower.[/]")
            : Ui.Markup($"[pass]Ready:[/] {name} listens on port {port}.");
    }
    catch (Exception error)
        when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
    {
        return Ui.Markup("[warn]This is not valid JSON yet.[/]");
    }
}

Rows layout = Ui.Rows().Gap(1).Content(rowsContent =>
{
    rowsContent.TextEditor(textEditor => textEditor.Key("Text")
        .Value(json)
        .Label("service.json")
        .Syntax("json")
        .LineNumbers()
        .IndentSize(2)
        .Height(9));
    rowsContent.Binding(binding => binding.ContentBy(state => Check(state.Get<string>("Text",
        string.Empty))));
});

// Behaviour: Ctrl+F finds, F6 replaces, Ctrl+Z undoes; Escape exits the app.
ConsoleApp.Run(layout);
