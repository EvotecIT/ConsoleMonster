# C# quick start: Dump, single-file apps and hot reload

What to reach for in the first minutes with ConsoleMonster in C#, and where each part stops. The
[usage guide](Usage.md#c) covers widgets and dashboards.

## Set up a project

```terminal
dotnet new console --name QuickStart
cd QuickStart
dotnet add package ConsoleMonster
```

To try an example, replace the contents of `Program.cs` with it and run `dotnet run`. With the .NET 10 SDK you can skip
the project and use a [single file](#single-file-apps). `Dump` and hot reload need a version later than 3.2.2.

## Show any value with Dump

```csharp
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
```

`Dump` shows a value, with an optional title, and returns the same value. It extends every type, so it has a namespace of
its own and appears only after `using ConsoleMonster.Dumping;`.

| Value | Shown as |
| --- | --- |
| Objects of one shape | a table |
| One object, or objects of different shapes | the view `Show-Console` would choose, such as the inspector |
| Strings, numbers, dates and other single values | one plain line each, with every digit |
| An exception | the error view |
| A widget | itself |
| `null`, or an empty sequence | `null` or `(empty)` |

Output goes to `Terminal.Target`. During an inline live session it lands above the session. A full-screen session or app
owns the whole window, so the output waits in memory and shows after it closes; in one, avoid dumping long asynchronous
sequences.

- A dump shows up to 1,000 items and says how many it left out.
- A lazy sequence runs once for the dump and again for whatever follows it. Add `ToList()` before `Dump` when the query is
  slow or has side effects.
- A lazy sequence that changes and yields the same object again keeps each row of a table as it was. A tree or an
  inspector, such as for items of different types, shows that object as it is at the end.

## Asynchronous sequences

On .NET 10, `Dump` on an `IAsyncEnumerable<T>` is a table that grows while items arrive. Every item still reaches the loop:
```csharp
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
```

`await RunChecks().DumpAsync("Checks")` shows the rows when nothing else needs them.

- `Dump` is lazy here: nothing runs or shows until the sequence is enumerated.
- The first rows set the columns and their widths: 20 rows, or those that arrive within a quarter of a second. Longer
  values that come later are shortened to fit.
- Rows are only appended, never redrawn, so there is no item limit and redirected output reads the same.
- The table keeps the output and the terminal profile it opened with, also when `Terminal.Target` or the profile policy
  changes before the sequence ends.

## Single-file apps

With the .NET 10 SDK one file is enough. Save this as `app.cs` and run `dotnet run app.cs`:

```csharp
#:package ConsoleMonster@*
using ConsoleMonster.Dumping;

new[] { new Server("web-01", 91), new Server("sql-01", 34) }.Dump("Servers");

record Server(string Name, int Load);
```

[ConsoleMonster.Examples.FileBased](../ConsoleMonster.Examples.FileBased) has three to start from: `dump.cs`, `stream.cs`
and `reload.cs`.

Single-file apps build for native AOT by default. `dotnet run` still uses the normal runtime, but `dotnet publish app.cs`
makes a trimmed native executable, which changes two things:

- `Dump` keeps the public properties of the type the compiler sees: the value's type, or the item type of an array, list
  or sequence. Any other object, such as one held in an `object` variable or in a property, can lose its properties to
  trimming. It then shows its `ToString()` text, so records stay readable.
- Columns are in alphabetical order, because a native executable doesn't record the order of declaration.

`#:property PublishAot=false` publishes a normal app without either difference.
[Native AOT and trimming](Native-AOT-and-Loading.md#native-aot-and-trimming) has the details for the rest of the library.

## Hot reload

Under `dotnet watch`, a running live session, full-screen app or prompt redraws after a code edit and keeps its state: the
same widgets, app state, typed text and progress. This needs the net10.0 build.

```terminal
dotnet watch --quiet reload.cs
```

A single-file app also needs `#:property PublishAot=false`. Without it `dotnet watch` restarts the app after every edit,
because the native AOT default turns off the hook it uses.

Hot reload replaces methods. It doesn't run code again that already ran, so a layout built once at startup keeps its old
shape. Put the parts you want to edit where they are built for each frame:

```csharp
using LiveSession session = new(new ContextWidget(_ => View(finished, total)));

static IWidget View(int finished, int total) => new Panel(
    TextBlock.FromMarkup($"[bold]{finished}[/] of {total} checks finished"));
```

- In a live session, use a `ContextWidget` as above. Live widgets created inside one need `session.Register`.
- In a full-screen app, use an [`AppBinding`](Interactive-Apps.md#c). Every binding is rebuilt after an edit, also when its
  state didn't change.
- Typed tables read their items again, so an edited column selector shows at once. A table over a lazy sequence keeps the
  rows it already read.

### When state is lost or the screen is off

- **Edits that need a restart.** Some edits can't be applied to a running process, for example changing which variables a
  lambda captures. `dotnet watch` then restarts the app and its state starts over, or asks first. Save what must survive
  to a file.
- **Keyboard input.** On macOS with the 10.0.4xx SDK, `dotnet watch` reads the keyboard itself and typed keys don't reach
  the app. The display still updates. To try keys, use `dotnet run`.
- **Messages over the frame.** `dotnet watch` writes to the same terminal. ConsoleMonster draws once more a second after an
  edit to cover its message, but saving a file without a code change prints a line that nothing clears until those cells
  change. `--quiet` avoids most of it.
- **A binding that throws after an edit** ends the app, as it would without hot reload.
