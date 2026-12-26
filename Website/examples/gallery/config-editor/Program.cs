// Edit a JSON configuration with colours, find and replace, and a check that runs as you type.
// All data is synthetic and inline; no file is read or written.
using System.Text.Json;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;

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
            ? TextBlock.FromMarkup("[fail]The port must be 65535 or lower.[/]")
            : TextBlock.FromMarkup($"[pass]Ready:[/] {name} listens on port {port}.");
    }
    catch (Exception error) when (error is JsonException or KeyNotFoundException
        or InvalidOperationException or FormatException)
    {
        return TextBlock.FromMarkup("[warn]This is not valid JSON yet.[/]");
    }
}

Rows layout = new Rows(
    new TextEditor("Text", json)
    {
        Label = "service.json",
        Syntax = "json",
        LineNumbers = true,
        IndentSize = 2,
        Height = 9
    },
    new AppBinding(state => Check(state.Get<string>("Text", string.Empty))))
{
    Gap = 1
};

// Behaviour: Ctrl+F finds, F6 replaces, Ctrl+Z undoes; Escape exits the app.
ConsoleApp.Run(layout);
