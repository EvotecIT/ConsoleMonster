---
title: Interactive apps
description: Build a live inventory filter with a named text input, shared application state and a table that updates after every edit.
slug: interactive-apps
order: 40
search_terms: [tui, terminal ui, dropdown, keyboard shortcuts, hotkeys]
group: apps
card: app-live-filter-filtered-60
apis: [Show-ConsoleApp, New-ConsoleTextEditor, ConsoleApp, AppState, AppBinding]
chips: [Inputs, Live filtering]
summary: "Named inputs update shared state and redraw dependent widgets after every edit."
---

A named input and a binding turn an ordinary layout into an interactive application. This one filters six synthetic hosts: type `sql` in Query and the count and table narrow to SQL01 and SQL02. Nothing is queried.

## Try it

{{< cm-try key="live-filter" ids="app-live-filter-initial-60,app-live-filter-filtered-60" project="HostFilter" caption="The program before typing and after `sql`, at 60 columns. The count drops from six hosts to two." >}}

Query has focus when the application opens. Type to filter, Backspace broadens the query and Escape quits. Matching is literal and case-insensitive across host, role, site and status; a query with no matches keeps the column headers and explains why the table is empty. Tab and Shift+Tab move between controls when a layout has more than one input.

## How it works

The input has a name, and that name is the key in the application's state. The binding runs after every edit, reads the current value and builds the widgets that depend on it:

<div class="cm-lang" data-lang="powershell">

```powershell
New-ConsoleTextInput -Key Query -Label Query -Placeholder 'Host, role, site or status'
New-ConsoleBinding -Content {
    param($State)
    $matches = @(& $matchingHosts $State)
    "[bold]$($matches.Count)[/] of $($hosts.Count) hosts"
    $matches | New-ConsoleTable -Property Host, Role, Site, Status -StatusProperty Status -NoHeaderSeparator
}
```

</div>
<div class="cm-lang" data-lang="csharp">

```csharp
new TextInput("Query") {
    Label = "Query",
    Placeholder = "Host, role, site or status"
},
new AppBinding(state => Results(state.Get<string>("Query", string.Empty)))
```

</div>
<div class="cm-lang" data-lang="csharp-fluent">

```csharp
c.TextInput(textInput => textInput.Key("Query")
    .Label("Query")
    .Placeholder("Host, role, site or status"));
c.Binding(binding => binding.ContentBy(state => Results(state.Get<string>(
    "Query", string.Empty))));
```

</div>

- **State.** `New-ConsoleTextInput -Key Query` stores the text in `$State.Query`; in C#, `TextInput("Query")` (or `.Key("Query")` in a fluent chain) writes it to `AppState`, and `state.Get<string>("Query", string.Empty)` reads it.
- **Dependent widgets.** The count and the table come from one snapshot of the query, so they always agree. The input stays where it is while the binding rebuilds what is below it, and the Status column uses the built-in status presenter.
- **The loop.** `Show-ConsoleApp` and `ConsoleApp.Run` drive the live renderer: keys go to the focused control, the binding runs, the screen redraws only the cells that changed. The layout itself is ordinary composition (`New-ConsoleRows` or `Rows`).
- **The result.** `ConsoleApp.Run` returns the final state when the application ends; in PowerShell, `Show-ConsoleApp -PassThru` returns the named values.

## On a wide terminal

The input stretches to the width of the terminal; the table keeps its natural width. This is the same program at 120 columns:

{{< cm-frame ids="app-live-filter-initial-120,app-live-filter-filtered-120" script="false" caption="The same program at 120 columns. Both widths are rendered in light and dark, and the saved Windows PowerShell 5.1 and PowerShell 7 output is checked against the C# program cell by cell." >}}

## Below the prompt

An app does not have to take the whole window. With `-Inline` (`Inline = true` in `ConsoleAppOptions`) it runs below the cursor, as tall as its content, and earlier output stays in view. Lists and dialogs make room for themselves while they are open. The rows are cleared when the app ends; `-KeepView` leaves the last view in the scrollback, without the key hints. `-HeightPercent 40` limits the app to that share of the window. Taller content is cut there with the focused input in view. Lists, grids and a read-only `New-ConsoleTextEditor` (`TextEditor`) scroll with the keyboard; plain text in `New-ConsoleScrollView` (`ScrollView`) needs the mouse, which inline apps have on Windows only.

```powershell
$answer = Show-ConsoleApp -Inline -PassThru -Content {
    New-ConsoleTextEditor -Key Message -Label 'Change note' -Syntax markdown -Height 6
}
$answer.Message
```

The [change note demo](/demos/change-note/) is a complete inline app in PowerShell, C# and C# fluent.

## Screens and keys

An app with more than one screen declares each screen once with `New-ConsoleScreen` (`AppScreens` in C#). Assign a screen's key to `$State.Screen` to open it; Escape or Backspace goes back, the header shows where you are, and each screen keeps its own focused input. Keys are declared with `-KeyBinding` on a screen or on the app, and the footer is built from them, so it lists exactly the keys that work. `New-ConsoleSelect -Dropdown` opens its list over the content. `New-ConsoleCommand` defines an action once, with a label, a shortcut and an optional confirmation, and buttons, the command palette and grid rows can all run it. The [screens and keys example](/interactive/#screens) shows a small program in PowerShell and C#, with a recording of it running.

## The mouse

The mouse works wherever the keyboard does, and every pointer action also has a key, listed in the footer or in the context menu:

- Click a row, a tab, a toggle or a header (a `DataGrid` header sorts), and double-click a row in `DataGrid`, `TreeSelect` or a list `Select` to open it.
- Click a hint in the footer to press its key, and click a breadcrumb in the header to go back.
- Drag a scroll bar, or the divider of a `Splitter`; scroll the wheel over a list, or over a `ChartView` to zoom.
- Right-click, the Menu key or Shift+F10 opens a context menu of the keys that work at that moment.

`InteractiveOptions.Default.Mouse = false` or `CONSOLEMONSTER_NOMOUSE=1` turns the mouse off everywhere, and `Show-ConsoleApp -NoMouse` turns it off for one app. An inline app takes the mouse on Windows only, where its position on the screen can be read. Recordings, exports, CI and redirected output are unchanged. The [incident workbench](/demos/incident-workbench/) is a whole app driven by the mouse alone, and [the grid with the mouse](/interactive/#grid-mouse) shows `Show-ConsoleGrid` the same way.

## Redirected output and CI

An interactive application needs a keyboard. Without an interactive terminal, `Show-ConsoleApp` and `ConsoleApp.Run` report that prompting is unavailable, unless the caller asks for a static snapshot. Pass `-Mode Snapshot` to `Show-ConsoleApp` to print the first screen once and exit. In C#, pass `new ConsoleAppOptions { Interactive = new InteractiveOptions { Mode = InteractionMode.Snapshot } }` as the `options` argument of `ConsoleApp.Run`. A snapshot draws the layout once; it does not read a query.

## Next

- [App parts, one by one](/docs/app-parts/): panes, folding sections, tabs, linked charts, trees and searchable logs.
- [Forms and dialogs](/docs/forms-and-dialogs/): ask several questions at once and confirm before acting.
- [Test, record and drive apps](/docs/testing/): run an app on a headless terminal and check it against golden files.
