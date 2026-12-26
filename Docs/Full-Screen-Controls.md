# Composed full-screen controls

`ConsoleApp` owns input and rendering. Retained controls keep their state when
focus moves, a tab changes, a dialog opens or a child process takes the terminal.
The controls are in the core package and use the same APIs on .NET Framework
4.7.2, .NET Standard 2.0 and .NET 10.

## Data grids

Create a listing, then embed a named `DataGrid`. Each instance owns its cursor,
viewport, prefix search and marks. `Selection` contains original objects; a row's
`Id` identifies it across refreshes independently of that object or its position.

```csharp
var listing = Ui.Grid().Title("Files");
listing.Column("Name").Column("Size");
listing.Row(new GridRow(file, file.Name,
    new DataGridCell(async cancellation =>
        (object?)await ReadSizeAsync(file, cancellation))) { Id = file.FullName });

using var left = Ui.DataGrid().Key("Left").Grid(listing).Build();
using var right = Ui.DataGrid().Key("Right").Grid(otherListing).Build();
var panels = Ui.LayoutRegions().Add("left", left).Add("right", right);
ConsoleApp.Run(panels);
```

Set column widths and priorities on `TableColumn` to control narrowing. The grid
measures at most 128 sample rows and the visible page. Only visible lazy cells
start work. Their factories run on workers, receive cancellation and show `…`
until completion. A failed cell retains its placeholder and exposes `Error`.
Use a fresh cell when its value changes. Pending values do not start work merely
because the user searches, marks or sorts a listing.

Call `grid.SetRows(rows)` with unique, non-null identities to refresh a listing.
Surviving marks and the focused identity are retained. `SearchPrefix`,
`MarkPattern`, `UnmarkPattern` and `InvertMarks` operate independently per grid.
Patterns use the shared `GlobPattern` grammar, including `*`, `?`, character
classes, exclusions and semicolon-separated alternatives; matching ignores case. Marks survive a filter, and
selection returns marked objects in sort order even when some are filtered out.
Call `RefreshRows` explicitly if newly completed cell values should affect an
existing filter or sort.

`Show-ConsoleGrid` uses this same control. Its substring filter, sort, column
chooser, details, original-object output and line fallback keep their contracts.
PowerShell can embed a prepared listing with
`New-ConsoleDataGrid -Key Left -Grid $listing`; use `-NoQuickSearch` when the app
registry owns printable keys.

Embed a listing prepared by the application's .NET model through the constructor:

```powershell
Show-ConsoleApp -Content {
    New-ConsoleDataGrid -Key Left -Grid $listing
}
```

See [PowerShell conventions](PowerShell-Conventions.md) for the module's assembly
load context when passing .NET objects to a cmdlet.

## Registry keys and footer

`ConsoleAppOptions.HandleInput` routes a normalized event to the app registry
before the focused control. Modal input and cancellation take precedence.
Release host gestures that belong to the registry:

```csharp
var options = new ConsoleAppOptions();
options.Keys.NextFocus = null;
options.Keys.CancelAction = null;
options.Keys.Actions = null;
options.Keys.Palette = null;
options.HandleInput = (state, input) => commands.Dispatch(input);
```

Ctrl+C cancels active work and otherwise exits the app. If a different gesture
is desired, set `Keys.CancelAction`, for example to Escape. The default gestures
remain Tab/Shift+Tab for focus, F6 for cancellation, F8 for action buttons and
Ctrl+K for the palette.

Supply `ConsoleAppOptions.Footer` with a `FooterBar` whose `HintsSource` reads
the current registry context. `new KeyHint(keys, label, available)` dims an
unavailable entry. `FixedSlots = true` retains all entries in their positions
and shortens labels to fit. The registry supplies F-key or Alt+number labels and
routes both gestures to the same command; changing focus changes its context.

## Child terminal and last output

Attach one `TerminalHandoff` to the app options and invoke it on the app thread:

```csharp
var terminal = new TerminalHandoff();
var options = new ConsoleAppOptions { TerminalHandoff = terminal, SignalKeys = false };
options.HandleInput = (state, input) => {
    if (input.Is(ConsoleKey.F4)) {
        var child = new TerminalChildOptions { FileName = editor, WorkingDirectory = folder };
        child.Arguments.Add(path);
        int exitCode = terminal.SuspendForChild(child);
        RefreshPanels();
        return true;
    }
    if (input.Is(ConsoleKey.O, KeyModifiers.Control)) {
        terminal.ShowOutput();
        return true;
    }
    return false;
};
ConsoleApp.Run(panels, options: options);
```

The host leaves its alternate screen, pauses drawing and mouse reporting, and
relays the physical terminal to a child ConPTY on Windows or a controlling Unix
PTY. The child receives terminal input, colours and window-size changes. Its
exit code is returned. Startup failure, timeout and cancellation restore the app
before escaping; the focused controls and their values stay intact.

`LastOutput` retains at most `OutputCapacity` characters in memory. No child
input or command history is recorded. `ShowOutput` displays the last terminal
screen until a key is pressed, then redraws the app. Handoff requires physical
TTY input and output; scripted or redirected runs fail clearly.

`SignalKeys = false` keeps Ctrl+C and Ctrl+backslash as app input. Enable signal
keys only when the app needs the terminal to generate those signals. The child
uses its own terminal modes independently of this setting.

## Tabs and regions

`Ui.Tabs().Add("Files", files).Add("Output", output)` keeps stable subtrees and
mounts only the active tab. The strip draws the labels with the active one
underlined above a rule, which is heavier under the active label so the open tab
still shows without colour or in ASCII. The strip is a focus stop before the
first tab's inputs (Shift+Tab reaches it; initial focus still goes to the first
input): ←/→, Home/End and the number keys 1–9 switch tabs while it has focus, and
the footer lists them. Ctrl+PageUp/PageDown switch tabs from anywhere inside, and
a click on a label opens that tab and focuses its content. Tab and Shift+Tab keep
moving focus. Labels wider than the row scroll to keep the active one in view,
with ‹ and › (`<` and `>` in ASCII) marking the hidden ones. Each tab remembers
its last focused input. Hidden inputs are excluded from keyboard traversal and
pointer hit testing.

`LayoutRegions` places regions side by side at `NarrowBelow` columns and above.
Below that width it shows the region containing focus, or `ActiveRegion` when
none owns focus. `Activate(key)` shows a region and requests its first enabled
input; `Swap(first, second)` exchanges existing subtrees and retains their state.
Configure the set of inputs before starting the app.

PowerShell composes the same pages with title/content records inside
`New-ConsoleTabs -SelectedIndex 0 -Content { @{ Title = 'Files'; Content = $files } }`,
where `$files` is the page's widget.

Give the tabs a key (`new Tabs("Pages")` in C#, `-Key Pages` in PowerShell) and the
active tab's title becomes their value in app state; `-OnChange` runs when the user
switches. In C#, `Tabs.Add(TabOptions)` takes a tab's settings in one object, and the
fluent `.Tab(title, c => …)` builds a tab's content in place.

```powershell
New-ConsoleTabs -Key Pages -OnChange { $State.Status = "Showing $Value" } -Content {
    @{ Title = 'Files'; Content = $files }
    @{ Title = 'Output'; Content = $output }
}
```

## Folding, panes and find

`Collapsible` is a section with a header row: ▸/▾ in the Full tier, ►/▼ in Basic
and `+`/`-` in ASCII. Enter, Space, Left/Right and a click on the header fold and
unfold it, and its value in app state is whether it is expanded. While it is
collapsed the header shows `Summary` ("Examples (2)") and the inputs inside it
leave the focus order, like an inactive tab. An `Accordion` groups sections and
keeps one open; while a header has focus, `+` expands every section and `-`
folds them all, and the footer lists both keys.

```powershell
New-ConsoleAccordion -Content {
    New-ConsoleCollapsible -Key Synopsis -Expanded -Content { 'Gets the processes running on the computer.' }
    New-ConsoleCollapsible -Key Examples -Summary '(2)' -Content { 'Get-Process -Name pwsh' }
}
```

`Splitter` puts two panes side by side, or top and bottom with `Vertical`. Drag
the divider with the mouse, or press Ctrl+Shift+Left/Right (Ctrl+Shift+Up/Down
when vertical) while an input in either pane has focus and leaves those keys
free. Text editing takes precedence; dragging remains available. Give it a `Key` inside a
screen stack and the screen keeps its ratio, also when a binding rebuilds the
splitter. PowerShell uses `New-ConsoleSplitter -First { … } -Second { … }`. A
vertical splitter is as tall as its panes' content; add `-Fill` to give it the
remaining height instead.

`LogViewport`, `TextArea` and the document pager have a find bar. Press `/` in a
log or the pager (Ctrl+F in a text area, where `/` is typing) and type: every
match is highlighted, the bar shows "2 of 5", Enter and Shift+Enter move to the
next and previous match, and Escape closes the bar. In a log or the pager the
matches stay highlighted after the bar closes, so `n` and `N` keep moving, and a
second Escape clears them. A query with a capital letter matches case. In PowerShell, `New-ConsoleLogRegion` inside
`Show-ConsoleApp` content makes the `LogViewport` (C# `Ui.LogViewport()` or `new LogViewport(key)`), and
`Watch-ConsoleLog` has the same find bar.

## Charts you can explore

`ChartView` puts a chart in an app as an ordinary focusable control. Left/Right or a
click moves a crosshair along X, and the row above the plot reads every shown series
at that point; the app footer repeats the values as plain text, for screen readers and
the ASCII tier. A number key or a click on a legend entry hides or shows that series.
`+` and `-` or the wheel zoom along X, Shift+Left/Right or a drag pans, and Home shows
the whole range again. The value in app state is the index of the point under the
crosshair. Drawing the same chart outside an app, and its exports, are unchanged.

Every form takes the same settings: `Key`, `Chart`, `PointLabels` (a label per point, such
as a time), `Height` (10 rows by default, readout and legend included) and
`LinkKey`. The point under the crosshair is `SelectedIndex`.

Selections link through app state. Every control that implements `ILinkedSelection`
takes a `LinkKey`: `DataGrid` (the row's position in the listing), `ChartView`
(the point under the crosshair), `Select` and `MultiSelect` (the highlighted choice's
position). When the user moves one, the app writes its position to that state key, and
every control with the same key follows when it can show that position (a shorter list or
a filtered-out row ignores it); a callback that writes the key moves them all the same way. The controls never refer to each other, so any two of them link, and a
custom `InputControl` that implements `ILinkedSelection` joins in.

```powershell
$samples = 1..30 | ForEach-Object { [pscustomobject]@{ Minute = $_; Cpu = 40 + ($_ % 7) * 6 } }
$chart = New-ConsoleChart -Type Line -Unit '%' -Series @(@{ Key = 'cpu'; Values = $samples.Cpu })
Show-ConsoleApp -Content {
    New-ConsoleDataGrid -Key Samples -InputObject $samples -Property Minute, Cpu -Height 8 -LinkKey Minute
    New-ConsoleChartView -Key Load -Chart $chart -LinkKey Minute
}
```

```csharp
var samples = new Grid("Samples").Column("Minute").Column("Cpu");
var chart = new LineChart { Unit = "%" };
for (int minute = 1; minute <= 30; minute++) {
    double cpu = 40 + minute % 7 * 6;
    samples.Row(minute, minute, cpu);
    chart.Add("cpu", cpu);
}
ConsoleApp.Run(new Rows(
    new DataGrid("Samples", samples) { Height = 8, LinkKey = "Minute" },
    new ChartView("Load", chart) { LinkKey = "Minute" }));
```

```csharp
ConsoleApp.Run(Ui.Rows().Content(c => {
    c.DataGrid(grid => grid.Key("Samples").Grid(samples).Height(8).LinkKey("Minute"));
    c.ChartView(view => view.Key("Load").Chart(chart).LinkKey("Minute"));
}));
```

The crosshair, legend toggles, zoom and pan are not tied to one chart type. `Chart` is a
`ChartPlot`: points along X, each series' value at a point, zoom levels as fractions of
the X domain, and a drawing that reports which column shows which point and where each
legend entry is. A `LineChart` converts to its plot implicitly, so it is passed as is;
implement `ChartPlot` to explore another chart the same way.

With `ConsoleMonster.Graphics`, `chart.ToChartPlot()` explores a ChartForgeX line chart
(`-Chart $chart` in PowerShell takes it directly). Zoom and pan select scenes from the
X zoom levels ChartForgeX prepares once per size and theme, so navigating does not run
the chart or its formatters again. Series can be hidden when ChartForgeX can prepare a
visibility view for the chart, which needs every series added with its own `ChartSeriesId`;
otherwise the number keys and legend clicks leave every series shown.
## Forms and background operations

`AppDialogs.Show` opens a `FormDialog<T>` inside the running host. Its content
is an ordinary input subtree. The result mapper and optional validator run on
the app thread. Cancel is the initial button unless `DefaultAccept` or
`InitialFocus` chooses another target. Tab stays inside the form; Escape cancels
and restores the underlying focus. Ctrl+Enter accepts from a field. In terminals
that send Ctrl+Enter as plain Enter, Tab to the affirmative button and press Enter.

```csharp
var dialogs = new AppDialogs();
var form = Ui.Dialog().Title("Destination")
    .Content(c => c.Add(Ui.TextInput().Key("Path").Value("backup").Build()))
    .InitialFocus("Path").Build();
// From an app-thread command, with options.Dialogs = dialogs:
dialogs.Show(form, answer => {
    if (answer.Accepted) { destination = answer.Value!.Get<string>("Path"); }
});
```

`New-ConsoleDialog` builds the same named-value form for PowerShell; construction
does not start another input loop. C# callers can use `FormDialog<T>` directly
when a domain-specific result is preferable to `AppState`.

Set `AppCommand.ProgressDialog` (PowerShell: `New-ConsoleCommand
-ProgressDialog`) to show the existing action worker in a cancellable dialog.
Report immutable `AppProgress` values through `AppActionContext.Report`.
Updates coalesce; they do not create an unbounded queue. Background closes the
progress overlay while work continues. Completion, cancellation and failure
show a final summary. `Summarize(new AppOperationSummary(...))` can include
failed items and an explicit retry command; retry runs that command, so the
backend decides which failed items are safe to repeat. Skip closes the summary.
The host never silently replays a whole partially completed operation.

Attach an `AppActions` service through `ConsoleAppOptions.Actions` when the
registry creates an operation after a dialog result. On the app thread,
`actions.Invoke(command)` captures selection and uses the same confirmation,
worker, progress and summary path as a registered shortcut. It returns false
while another operation or modal is active. `actions.Cancel()` requests
cooperative cancellation. PowerShell passes the same service with
`Show-ConsoleApp -Actions`. This lets an `ICommanderHost.Start` implementation
adapt its backend operation without another worker or synthetic input.
Long summaries scroll with Alt+PageUp/PageDown or the mouse wheel while their
Retry/Skip buttons retain focus.

## Dates, trees and logs

`New-ConsoleTreeSelect` and `Ui.TreeSelect()` embed the same lazy object explorer
used by `Show-ConsoleObject`, including traversal budgets and safe member access.
The standalone explorer retains its value/path output contracts.

`New-ConsoleSelect -Radio` presents the existing scalar selector as radio choices;
`New-ConsoleToggle` remains the checkbox presentation.

`DatePicker`, `New-ConsoleDatePicker`, `DatePrompt` and `Read-ConsoleDate` share
the static calendar's Gregorian month geometry, culture labels, ISO weeks and
marked days. Scalar answers are midnight `DateTime` values with unspecified
kind. Range answers are one inclusive `DateRange`. Arrows move without committing;
Space anchors a range and Enter commits it. Shift+arrows also extend a range.
Wheel changes month; dragging beyond the month navigates at most four times per
second. Minimum, maximum and unavailable days reject invalid commits visibly,
including an unavailable interior day. Unattended prompts require a valid default.

`LogViewport` (what `New-ConsoleLogRegion` makes inside `Show-ConsoleApp` content) retains a capped `LogRegion` with severity, elapsed time, an optional source tag
and literal messages. Each tag has its own column and a colour that stays the same for that source.
`Filter` (`new LogFilter(tag, level, text)`) shows one source, a minimum level or matching text;
hidden lines stay in the history and come back when the filter changes, and a new filter returns the view to the
newest matching line. The view follows new lines.
Up/PageUp or `Pause()` stop following: the rows on screen stay still and a `⏸ Paused · 3 new`
line counts what arrived. End or `Follow()` jumps back to the newest line, and Left/Right scroll
long lines. Set `Border = BoxStyle.None` when the viewport sits inside a `Panel`, so it is framed
once; the viewport then draws no label or focus marker of its own. `CopyText()` returns retained messages for an app-owned copy/export action. `Write` is safe
from a worker thread, and inside a running app the viewport also takes live `write` events
addressed to its key, the route `Write-ConsoleLogEntry -WidgetId <key> -Tag <source>` uses. The
full-screen `Watch-ConsoleLog` view runs on the same follow, pause and filter model. No terminal
output bypasses the live frame.

## Text editor

`TextEditor` (`New-ConsoleTextEditor`, `Ui.TextEditor()`) edits a whole text in place: configuration, scripts, notes. Its
value is in app state under its key, with `\n` between lines. The app decides when and where to save.

```powershell
$path = './service.json'
$appOptions = @{
    KeyBinding = [ordered]@{
        'Ctrl+S' = 'save', { param($State) Set-Content -Path $path -Value $State.Text -NoNewline }
    }
    Content = {
        New-ConsoleTextEditor -Key Text -Label $path -Value (Get-Content -Path $path -Raw) -Syntax json -LineNumbers
    }
}
Show-ConsoleApp @appOptions
```

| Key | Action |
|---|---|
| Tab, Shift+Tab | Indents to the next stop (`IndentSize`, 4); leaves the editor |
| Shift with the arrows, a drag | Selects; typing replaces the selection |
| Ctrl+A | Selects everything |
| Ctrl+Z, Ctrl+Y | Undoes and redoes, a word at a time |
| Ctrl+F | Finds; Enter and Shift+Enter move between matches |
| F6 or Ctrl+H | Replaces |
| Ctrl+G | Goes to a line |
| Alt+C or Ctrl+Insert, Ctrl+X | Copies, cuts |

`Syntax` takes the languages of `CodeView`; `Highlighter` in C# takes your own. `ReadOnly` keeps moving, selecting and
finding. An edit past `MaxLength` is refused, never cut. The footer shows the line and column, with a star after a change.
In C#, `Insert`, `GoToLine`, `Undo`, `Redo`, `IsModified` and `MarkSaved` drive the same editor from code. `cmon edit` is
built on it. The [configuration editor demo](../Website/examples/gallery/config-editor) checks JSON while you type.

## The mouse

Where the terminal reports the mouse, it works wherever the keyboard does, and every pointer action has a key:

| Pointer | Does what this key does |
|---|---|
| Click a footer hint | Presses its key. A hand-built hint names its key with `new KeyHint("f5", "refresh", new KeyChord(ConsoleKey.F5))`; PowerShell footer hints (`@{ F5 = 'refresh' }`) use their key text. |
| Click a breadcrumb in a `HeaderBar` | Returns to that screen, as Escape does one step at a time. |
| Click or drag a `ScrollView` scroll bar | Scrolls there (the bar appears when the content is taller than the view). |
| Click a `Toggle` | Space. |
| Click a form field, a page button, a review action or a dialog's Yes/No | The arrows to focus it, then Space or Enter there: a toggle flips, a choice or text area opens, a button runs. A blocked Run explains itself as Enter does. |
| Click in a `TextInput` or text area; drag | Places the caret; selects, as Shift with the arrows does. Typing replaces the selection. |
| Double-click a row in a `DataGrid`, `TreeSelect` or list `Select` | Enter, so an `open` binding on the input opens the row. |
| Click a `DataGrid` column header | F3 sorts by the next column, F4 reverses; a second click on the same header reverses. |
| Click a diagram node, step line or use-case line | Up/Down and d (focus and details), n/b to that step, p to play or pause. |
| Right-click | The Menu key or Shift+F10: a context menu listing what the keys reach now (the focused input's bindings, the screen's and the app's), each with its key. |

Standalone prompts, menus, the palette, `Show-ConsoleGrid`, `Show-ConsoleObject`, forms and the document pager take
clicks on their footer hints and lists, the wheel and double-clicks the same way; `Show-ConsoleHelp` pages with the
wheel or a click. An inline prompt or app takes the mouse on Windows only, where its position on the screen can be read
without a terminal query. `Show-ConsoleApp -NoMouse` (`ConsoleAppOptions.Mouse = false`) turns it off for one app;
`InteractiveOptions.Mouse = false` or `CONSOLEMONSTER_NOMOUSE=1` turns it off everywhere and leaves selection and
scrollback to the terminal. Recordings, exports and redirected or CI output never enable mouse reporting.

Run `dotnet run --project ConsoleMonster.Examples --framework net10.0 --
fullscreen-controls` for the service-browser and operations-calendar example.
It uses fictional records and does not modify files or services. At 80 columns
the two regions are side by side; below that only the focused region is shown.
Below its configured 40-by-12 minimum, the host asks for a larger window.

## Outline, breadcrumb and history

These are the parts the document viewer is built from, and they work in any app.

`Outline` lists headings to jump between: settings groups, the sections of a long
form, a table of contents. Entries have a level (deeper ones are indented) and
can lead to a control. The current entry is marked, and `SelectedIndex` lets a
scrolling view make the outline follow the reader; the selection follows it
until the outline has focus. Up/Down, Home/End, Page Up/Down and the wheel move
the selection, and Enter or a click opens it: the entry becomes current (its
title is the outline's value, so `Changed` and `-OnChange` report it), and its `Target` is focused,
which scrolls a surrounding `ScrollView` to it, and unfolded when it is a
`Collapsible`.

`Breadcrumb` shows a path such as `Settings › Network › Proxy`. Give it
segments, or point `Outline` at an outline and it shows the headings around the
outline's current entry after any `Ancestors`. Leading segments give way to
an ellipsis on narrow rows. It is a focus stop that initial focus skips:
Left/Right choose a segment and Enter or a click opens it, which makes it the
value and, when it follows an outline, opens that heading there.

`NavigationHistory<T>` keeps back and forward lists of whatever a place is for
your app: call `Visit(current)` before leaving for a new place, and `TryBack` and
`TryForward` with the current place to return. It is a plain .NET type, used the same
way from PowerShell: `$history = [ConsoleMonster.Interactive.NavigationHistory[string]]::new()`.

```powershell
$proxy = New-ConsoleCollapsible -Key Proxy -Expanded -Content { New-ConsoleTextInput -Key ProxyServer -Label 'Server' }
$dns = New-ConsoleCollapsible -Key DNS -Content { New-ConsoleTextInput -Key DnsServers -Label 'Servers' }
$sections = New-ConsoleOutline -Key Sections -SelectedIndex 0 -Items ([pscustomobject]@{ Title = 'Proxy'; Target = $proxy }), ([pscustomobject]@{ Title = 'DNS'; Target = $dns })
Show-ConsoleApp -Content {
    New-ConsoleBreadcrumb -Key Where -Ancestors 'Settings', 'Network' -Outline $sections
    New-ConsoleSplitter -Ratio 0.25 -First { $sections } -Second { $proxy; $dns }
}
```

The same in C# with object initializers:

```csharp
var sections = new Outline("Sections")
{
    Items = { new OutlineItem("Proxy") { Target = proxy }, new OutlineItem("DNS") { Target = dns } },
    SelectedIndex = 0
};
var where = new Breadcrumb("Where") { Ancestors = { "Settings", "Network" }, Outline = sections };
```

And with the fluent builder:

```csharp
Outline sections = Ui.Outline().Key("Sections").SelectedIndex(0)
    .Item(new OutlineItem("Proxy") { Target = proxy })
    .Item(new OutlineItem("DNS") { Target = dns })
    .Build();
Breadcrumb where = Ui.Breadcrumb().Key("Where").Ancestor("Settings").Ancestor("Network")
    .Outline(sections).Build();
```

The names match across the three: `-Items`/`Items`/`Item`, `-SelectedIndex`/`SelectedIndex`,
`-Segments`/`Segments`/`Segment`, `-Ancestors`/`Ancestors`/`Ancestor` and `-Outline`/`Outline`.
`OnChange` (PowerShell) and `Changed` (C#) report an opened entry or segment. The `settings-tabs` gallery
demo shows all three forms in a settings app with tabs.
## Documents

The viewer is a composition of the parts above: a `Splitter` with an `Outline`
beside the text, a `Breadcrumb` following that outline as the pinned row, the
`Tabs` strip, `Collapsible` header rows and a `NavigationHistory` for links.

`WidgetPager.TryShow` opens Markdown with headings (`MarkdownConsole.Show`,
`Show-Console -View Markdown`) and command help (`Show-ConsoleHelp`, and `help`
with `Enable-ConsoleFormatting -Include Help`) in a document viewer when the
terminal is interactive and the document is taller than the screen. Other content
scrolls as a plain page, and redirected, CI and non-interactive output prints the
whole document as before.

- An outline of the headings sits beside the text in a `Splitter` from 72 columns
  (`o` shows or hides it). It follows the reading position; ↑/↓ and Enter, or a
  click, jump to a heading. Drag the divider or press Ctrl+Shift+←/→ to resize it.
- The row above the text shows the current section with the headings around it,
  for example `Parameters › -Path`. Clicking it returns to that heading.
- Headings fold like `Collapsible`: Enter folds the current section (or follows the
  selected link), ←/→ fold and unfold it, and a click on a heading toggles it.
- `/` finds text. Folded sections holding a match open, and fold again when the
  query stops matching inside them.
- `]` and `[` select the next and previous link. Enter or a click follows it:
  `#anchor` links jump to their heading, and Alt+←/→ (or Backspace) go back and
  forward.
- Ctrl+K lists the sections, and for help the parameters and examples, so going
  to `-Path` is Ctrl+K, a few letters and Enter.
- Help opens with a card holding the synopsis and the module, version and
  `-WhatIf` badges, then tabs for Overview (syntax, description, inputs, outputs,
  notes), Parameters (one folded row per parameter with its type, default and
  summary), Examples (each folded under its title) and Related. The number keys,
  Ctrl+PageUp/PageDown, the focused strip's ←/→ and a click switch tabs, and Tab
  moves between the strip, the outline and the text. Related command names open
  their own help in the viewer.
