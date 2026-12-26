# Interactive applications

Use `ConsoleApp` to place editable controls and dependent displays in an ordinary layout. A named input writes its
value into `AppState`. An `AppBinding` builds a new display from that state after an edit, so a query can update a table
and its matching count without waiting for Enter.

The [live-filter C# example](../ConsoleMonster.Examples/Showcases/LiveFilterApp.cs) demonstrates this with six synthetic
hosts. The query matches literal text in the host name, role, site or status, ignoring case. Type `sql` to reduce the
inventory to SQL01 and SQL02. Backspace broadens the result again. The count and table stay below the input at both
120 and 60 columns. The input fills the available width while the table keeps its content width.

## PowerShell

The [PowerShell example](../Website/examples/app/live-filter.ps1) uses `Show-ConsoleApp`, `New-ConsoleTextInput` and
`New-ConsoleBinding`. Its scriptblock filters native objects and passes them to the ordinary `New-ConsoleTable`
builder. Bindings run on the owning PowerShell input thread and receive `$State` as a hashtable.

```powershell
Import-Module ConsoleMonster

$hosts = @(
    [pscustomobject] @{ Host = 'WEB01'; Role = 'Web'; Status = 'Pass' }
    [pscustomobject] @{ Host = 'SQL01'; Role = 'Database'; Status = 'Pass' }
    [pscustomobject] @{ Host = 'SQL02'; Role = 'Database'; Status = 'Fail' }
)

Show-ConsoleApp -Content {
    New-ConsoleTextInput -Key Query -Label Query -Placeholder 'Host name'
    New-ConsoleBinding -Content {
        param($State)
        $query = [string] $State.Query
        $matching = @($hosts | Where-Object {
            $_.Host.IndexOf($query, [StringComparison]::OrdinalIgnoreCase) -ge 0
        })
        "$($matching.Count) of $($hosts.Count) hosts"
        $matching | New-ConsoleTable -Property Host, Role, Status -StatusProperty Status -Expand
    }
}
```

Run the complete six-host example from the repository root after importing the module:

```powershell
./Website/examples/app/live-filter.ps1
```

## C#

Build the stable input once. Put the count and table in a binding so they read the same query snapshot. The example
uses the existing typed table and status presenter; the shared input control supplies editing, focus and the caret.

```csharp
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;
using ConsoleMonster.Examples.Showcases;

IWidget layout = new Rows(
    new TextInput("Query") {
        Label = "Query",
        Placeholder = "Host, role, site or status"
    },
    new AppBinding(state => LiveFilterApp.Results(state.Get<string>("Query", string.Empty)))) {
    Gap = 1
};

AppState state = ConsoleApp.Run(layout);
string finalQuery = state.Get<string>("Query", string.Empty);
```

`LiveFilterApp.Results` is the example's count-and-table factory. In your application, replace it with a builder over
your own data. Keep editable controls in the stable outer layout and build display widgets inside the binding.

To run the complete example from a console application referencing the examples project:

```csharp
AppState state = LiveFilterApp.Run();
```

Under `dotnet watch` the bindings are rebuilt after a code edit and the state is kept. See
[Hot reload](CSharp-Quick-Start.md#hot-reload) for what an edit can change and when an app restarts.

## Screens, keys and the overlay layer

An app with more than one screen declares them once. Adjacent `New-ConsoleScreen` commands (or an `AppScreens` in C#)
make a screen stack: the first screen is where the app starts, assigning a key to `$State.Screen` (or calling
`Push`) opens a screen, and Escape or Backspace returns when the focused input does not use them. Inputs inside a
screen keep their values while other screens show, and each screen remembers its focused input. A header bar without
crumbs of its own shows the open screens, so the path is never wired by hand.

Keys are declared once, where they apply: on the focused input, on a screen or on the app. A key goes to the focused
input's bindings, then the input, then the current screen, then the app. The footer is built from the same list, so it
shows exactly the keys that work: a binding hidden by a nearer one with the same key is not listed, and while a
dropdown is open the footer shows its keys. `'1-12'` in PowerShell, or `KeyBinding.Numbered` in C#, opens numbered
items: `5` opens item 5 at once, `1` waits for a second digit (`1` `2` opens 12) or Enter. Letter and digit keys also
work on other keyboard layouts: `q` matches the Q key on a Cyrillic layout and `1` the 1 key on a French one.

```powershell
Import-Module ConsoleMonster

$jobs = @(
    [pscustomobject]@{ Name = 'nightly-backup'; Status = 'Pass'; Schedule = 'Nightly' }
    [pscustomobject]@{ Name = 'web-deploy'; Status = 'Running'; Schedule = 'Hourly' }
    [pscustomobject]@{ Name = 'sql-index'; Status = 'Fail'; Schedule = 'Weekly' }
)

Show-ConsoleApp -Title 'Job monitor' -Content {
    New-ConsoleScreen -Key overview -Title Overview -KeyBinding ([ordered]@{
        '1-3' = 'open', { param($Number, $State) $State.Job = $Number; $State.Screen = 'job' }
    }) -Content {
        $jobs | New-ConsoleTable -Property Name, Status, Schedule -StatusProperty Status
    }
    New-ConsoleScreen -Key job -Title { $jobs[$State.Job - 1].Name } -Content {
        New-ConsoleBinding -Content { $jobs[$State.Job - 1] | New-ConsoleKeyValue }
        New-ConsoleSelect -Key Schedule -Choices 'Hourly', 'Nightly', 'Weekly' -Dropdown
    }
}
```

The same app in C# uses `AppScreens`, `AppScreen` and `KeyBinding`:

```csharp
AppState state = new AppState();
AppScreens screens = new AppScreens();
screens.Add(new AppScreen("overview", "Overview", new AppBinding(_ => Overview())) {
    Bindings = { KeyBinding.Numbered("open", () => jobs.Count, number => { state["Job"] = number; screens.Push("job"); }) }
});
screens.Add(new AppScreen("job", "Job", new Rows(new AppBinding(s => Detail(s)), schedule)) {
    TitleSource = s => jobs[s.Get("Job", 1) - 1].Name
});
ConsoleApp.Run(new Rows().Add(new HeaderBar("Job monitor"), LayoutSize.Fixed(1)).Add(screens, LayoutSize.Fraction()), state);
```

The [job monitor showcase](../ConsoleMonster.Examples/Showcases/JobMonitor.cs) is the complete program: twelve jobs
fed by a background producer, a diagram or card view of one job, a restart confirmation, a settings screen with a
dropdown and a live log. Run it with `dotnet run --project ConsoleMonster.Examples -- jobs`.

Dropdowns, dialogs and toasts draw on the app's overlay layer. The content is painted first and records where each
control was arranged; the layer then paints the open dropdown list below its control (above it when there is no room
below), the open dialog over a dimmed body, and a toast in the footer row. `New-ConsoleSelect -Dropdown` (or
`Select.Dropdown`) shows one row and opens its list on Enter, Space, Down or a click; Escape, Tab or a click elsewhere
closes it. `AppDialogs.Show(FormDialog<T>, ...)` opens a dialog and `AppDialogs.Show(Toast)` a toast; closing a dialog
returns to the input that had focus. The layer idea comes from SharpConsoleUI; ConsoleMonster does not add windows or
compositing.

## Below the prompt

`Inline` runs the same app below the cursor in the normal screen. It takes only the rows its content needs, up to the
height of the window or `HeightPercent` of it, so earlier output stays in view. Taller content is cut there with the
focused input in view. Lists, grids and a read-only text editor scroll with the keyboard; plain text in a scroll view
needs the mouse, which inline apps have on Windows only. Lists, menus and dialogs make room for themselves while
they are open. Lines written meanwhile appear above the app, or in its log or action output when it has one.

```powershell
$answer = Show-ConsoleApp -Inline -PassThru -Content {
    New-ConsoleTextEditor -Key Message -Label 'Change note' -Syntax markdown -Height 6
}
$answer.Message
```

```csharp
AppState state = ConsoleApp.Run(new TextEditor("Message") { Label = "Change note", Syntax = "markdown", Height = 6 },
    options: new ConsoleAppOptions { Inline = true });
string note = state.Get<string>("Message", string.Empty);
```

When the app ends its rows are cleared. `KeepView` leaves the last view and any action output in the scrollback instead, without the key hints.
`LiveMode.Inline` in `ConsoleAppOptions.Live` means the same as `Inline`. The mouse works on Windows, where the position of
the app on the screen can be read; elsewhere every action has its key. The
[change note demo](../Website/examples/gallery/change-note) is a complete inline app.

## Keyboard and empty results

Typing and Backspace update the query immediately. Tab moves to the next input, Shift+Tab moves back, and Escape
closes the application. This example has one editable input, so Tab returns to that input. The shared editor also
handles caret movement; moving the caret leaves the query and results unchanged.

A query with no matches shows `0 of 6 hosts`, the table headings and a message to broaden the query with Backspace.
Queries use literal substring matching: brackets, asterisks and other characters are ordinary text.

## Capture and non-interactive output

Use `ScriptedInput` and `ScreenCapture` to exercise the same compiled application without a physical terminal:

```csharp
using ConsoleMonster.Export;
using ConsoleMonster.Input;
using ConsoleMonster.Styling;

ScreenCapture capture = new ScreenCapture(60, 24);
using (ScriptedInput input = new ScriptedInput("\"sql\" Escape")) {
    AppState state = LiveFilterApp.Run(new InteractiveOptions {
        Input = input,
        Capture = capture,
        Mode = InteractionMode.Rich,
        Theme = Theme.Light
    });
    string text = ConsoleExporter.ToText(capture.LastFrame!);
}
```

The capture includes the initial inventory and the final filtered state. Intermediate rendering may coalesce several
edits, while the final state contains the complete query. Use the first and last frames for deterministic snapshots.

To run the whole app as a terminal would show it (live session, log panel, footer, dialogs), to record it as a GIF, or
to drive it from a browser or an agent, use the headless driver: see [Headless-Driver.md](Headless-Driver.md).

For one initialized frame in CI or redirected output, set `Mode = InteractionMode.Snapshot` in the app's
`InteractiveOptions`, or use `Show-ConsoleApp -Mode Snapshot` in PowerShell. `CONSOLEMONSTER_SNAPSHOT=1` selects the same behaviour when no input source is supplied. `CONSOLEMONSTER_INPUT` supplies scripted keys for an unchanged app. Explicit input wins. This draws once without reading input. A running interactive application
requires interactive input or an explicitly supplied input source.

Applications use a full-screen live session unless [`Inline`](#below-the-prompt) is set. C# hosts configure the session
through `ConsoleAppOptions.Live`.

Text-area edits and programmatic value changes are safe between renderer frames. Navigation uses the current text
and the latest layout width, so callbacks can clear or replace a field before the next key is read.
If the renderer or output fails, `Show-ConsoleApp` reports the failure and does not emit a successful partial state.
`ConsoleApp.Run` and `RunAsync` propagate the original exception after session cleanup. Windows output mode is saved
before first-use capability detection and restored on normal exit, startup failure and cancellation.

## Website frames

The site generator compiles and calls `LiveFilterApp.Run`; it does not maintain a separate mock screen. It writes
initial and filtered frames in both themes at widths 120 and 60. Its existing PowerShell host runner captures the
native script on PowerShell 7 and Windows PowerShell 5.1, then the renderer compares the terminal cells with C#.

From the repository root, after building the module for the capture hosts:

```powershell
dotnet run --project Website/tools/SiteFrames -c Release -- capture Website app
dotnet run --project Website/tools/SiteFrames -c Release -- render Website
```

The generated app bundle is `Website/static/frames/app/live-filter.json`, with example sources and parity results in
`Website/data/app.json`. Generate these files through SiteFrames when updating the example.

For a focused local review without regenerating website assets, choose a scratch output directory:

```powershell
dotnet run --project Website/tools/SiteFrames -c Release -- app-review Website ./artifacts/app-review
```

This produces `app-review.json` and eight pairs of `.txt` and `.html` files named
`live-filter-{initial|filtered}-{120|60}-{dark|light}`. The HTML comes from `ConsoleExporter` and preserves the captured
cells for viewport and theme review.
