---
title: App parts, one by one
description: Explore panes, folding sections, outlines, tabs, linked charts, trees, documents and searchable logs in small PowerShell, C# and C# fluent apps.
slug: app-parts
order: 41
group: apps
summary: "Panes, folding sections, outlines, tabs, linked charts, trees, documents, the text editor and the find bar, each on its own."
apis: [New-ConsoleSplitter, New-ConsoleAccordion, New-ConsoleCollapsible, New-ConsoleOutline, New-ConsoleBreadcrumb, New-ConsoleTabs, New-ConsoleChartView, New-ConsoleTreeSelect, New-ConsoleDocumentViewer, New-ConsoleTextEditor, New-ConsoleLogRegion]
chips: [Apps, Mouse, PowerShell, C#]
card: app-chartview
---

The [incident workbench](/demos/incident-workbench/) and the other app demos are built from a handful of parts. Here each part is a whole app on its own, in PowerShell, C# and C# fluent, with the screen it drew after the keys or clicks in its caption. Every part works with the keyboard and the mouse, lists its keys in the footer, and keeps its value in app state under its `Key`, so a binding or a callback can read it.

## Try it

Pick a part, then a language. The frame under the code is what that program drew; the three languages draw the same cells.

{{< cm-try key="parts" scenarios="Splitter:app-splitter|Accordion:app-accordion|Outline:app-outline|Tabs:app-tabs|ChartView:app-chartview|TreeSelect:tree|DocumentViewer:app-document|Find bar:app-find" project="AppParts" >}}

## How each part works

### Splitter

Two panes side by side, or top and bottom with `-Vertical` (`Vertical = true`). Drag the divider, or press Ctrl+Shift+Left/Right while an input in either pane has focus. With a `Key`, app state holds the first pane's share, so a screen keeps its ratio when a binding rebuilds it. The frame is after `drag:24,2,36,2`.

```powershell
New-ConsoleSplitter -Key Panes -Ratio 0.3 -First {
    New-ConsolePanel -Title Servers -Content { New-ConsoleSelect -Key Server -Choices WEB01, SQL01, FS01 }
} -Second {
    New-ConsolePanel -Title Notes -Content { 'WEB01 serves the public site.' }
}
```

### Accordion and Collapsible

A `Collapsible` is a section with a header row; Enter, Space or a click folds it, and its value is whether it is open. While it is folded the header shows its `Summary`, and the inputs inside leave the focus order. An `Accordion` keeps one section open, and `+` and `-` open or fold them all. The frame is after Tab and Enter: Parameters opens and Synopsis folds.

```powershell
New-ConsoleAccordion -Content {
    New-ConsoleCollapsible -Key Synopsis -Expanded -Content { 'Lists servers and their roles.' }
    New-ConsoleCollapsible -Key Parameters -Summary '(2)' -Content { '-Name    server name or wildcard' }
}
```

### Outline and Breadcrumb

An `Outline` lists entries with levels; Enter or a click makes an entry current, and an entry with a `Target` opens that control. A `Breadcrumb` given the outline shows where you are, after its `Ancestors`. The frame is after Down, Down, Enter: Linux is current and the breadcrumb reads Guide › Install › Linux.

```powershell
$sections = New-ConsoleOutline -Key Sections -SelectedIndex 0 -Items @(
    'Install'
    @{ Title = 'Linux'; Level = 2 }
)
New-ConsoleBreadcrumb -Key Where -Ancestors 'Guide' -Outline $sections
```

### Tabs

Pages under a strip of titles. Left/Right or Ctrl+PageDown/PageUp change page, a number key opens that page, and a click on a title opens it. Each page keeps its own state and focus while another page is showing, and the value of `Key` is the active page's title. The frame is after a click on Disks.

```powershell
New-ConsoleTabs -Key Page -Content {
    @{ Title = 'Overview'; Content = { 'SQL01 · Database · Warsaw' } }
    @{ Title = 'Disks'; Content = { 'C:  41% used'; 'D:  97% used' } }
}
```

### ChartView with LinkKey

`ChartView` puts a line chart in an app as a focusable control: Left/Right or a click moves the crosshair and the row above the plot reads every series there, a number key or a click on the legend hides a series, `+`/`-` or the wheel zoom and Home shows the whole range. Give a chart and a `DataGrid` the same `LinkKey` and moving one moves the other: the state key holds the position of the selected point or row. The frame is after Down four times in the grid; the crosshair followed to 09:20.

```powershell
New-ConsoleDataGrid -Key Samples -InputObject $samples -LinkKey Sample
New-ConsoleChartView -Key Cpu -Chart $chart -PointLabels $times -LinkKey Sample -Height 9
```

### TreeSelect

An object tree inside an app, with the explorer's budgets and safe member access. Right expands and Left folds, typing filters the open branches, and Enter or a double-click opens a row as its own tree; Backspace goes back. Its value is the selected node, whose `Path` the line under the tree prints. The frame is after Right, Down×4, Right, `sql`, a double-click on SQL11 and Down twice. The [interactive page](/interactive/#tree) plays the whole run.

```powershell
New-ConsoleTreeSelect -Key Tree -Label Servers -InputObject $estate -RootPath '$estate' -Height 10
New-ConsoleBinding -Content {
    param($State)
    New-ConsoleText -Text "Selected: $($State.Tree.Path)"
}
```

### DocumentViewer

Put a runbook, release notes or a settings guide next to the controls that use it. The viewer keeps the current heading path pinned while you read. Its outline appears beside the text when there is room. Press Alt+Down or Alt+Up to move between panes, and Tab to move to the next control in the app. In macOS Terminal, turn on **Use Option as Meta key** for your profile to send Alt+Up and Alt+Down. [Apple Terminal profile settings](https://support.apple.com/guide/terminal/trmlkbrd/mac)

Use Left/Right to fold or unfold a heading, or click it. With named parts, use the number keys or click a tab. When the tab strip has focus, Left/Right moves through every part. Use `[` and `]` to select anchor links, Enter to follow them, and Alt+Left/Right to retrace the visit. The frame is after Alt+Up to the outline, Down twice and Enter: the pinned path reads Service health › Verification.

```powershell
Show-ConsoleApp -Content {
    New-ConsoleDocumentViewer -Key Runbook -Label 'Recovery' -Markdown $runbook -Height 12
    New-ConsoleButton -Key Refresh -Label 'Refresh status'
}
```

Pass a widget with `-Widget`, or supply `-Parts` with an ordered dictionary from tab title to Markdown text or widget. In C#, construct `DocumentViewer` with the widget or a sequence of `DocumentViewerPart` objects. Use `MarkdownConsole.Parse(markdown)` from the Markdown add-on when starting from text. In fluent C#, set `Widget` or `Parts` on `Ui.DocumentViewer()` or in a `ContentBuilder.DocumentViewer(...)` block. The state value and change callback report the current heading title, with null for unheaded content.

### TextEditor

`New-ConsoleTextEditor` (`TextEditor` in C#, `Ui.TextEditor()` in fluent C#) edits a whole text in place, with colours for its language, line numbers, undo and redo, find and replace, and selection. Its value is `$State.Text` here, so the app decides when and where to save.

```powershell
Show-ConsoleApp -KeyBinding ([ordered]@{
    'Ctrl+S' = 'save', { param($State) Set-Content -Path ./service.json -Value $State.Text -NoNewline }
}) -Content {
    New-ConsoleTextEditor -Key Text -Label service.json -Value (Get-Content ./service.json -Raw) -Syntax json -LineNumbers
}
```

Tab indents, so Shift+Tab leaves the editor. Ctrl+Z and Ctrl+Y undo and redo, Ctrl+F finds, F6 replaces, Ctrl+G goes to a line and Alt+C copies. `-ReadOnly` keeps moving, selecting and finding. The [configuration editor demo](/demos/config-editor/) checks JSON while you type.

### Link an outline or tree

Set `-LinkKey` on `New-ConsoleOutline` or `New-ConsoleTreeSelect` to share a position with another control. Use `LinkKey` in C# and on the corresponding fluent definition. An outline shares the highlighted entry's zero-based position in declaration order. Enter or a click opens the entry and updates its title in app state. A tree shares the position in its expanded subtree before filtering. The tree follows a linked position when that node is visible. Use lists with corresponding positions, since expanding branches and drilling into a subtree can change what a tree position identifies.

### The find bar

`LogViewport`, a multiline text input and the document pager have a find bar. Press `/` in a log or the pager, or Ctrl+F in a text input where `/` is typing, then type: every match is highlighted and the bar counts them. Enter and Shift+Enter move to the next and previous match and Escape closes the bar; in a log or the pager the matches stay highlighted, so `n` and `N` keep moving, and a second Escape clears them. A query with a capital letter matches case. The frame is after `/`, `timeout` and Enter.

```powershell
Show-ConsoleApp -Content {
    New-ConsoleLogRegion -WidgetId deploy.log -NoElapsed -Height 8 -Content { $lines }
}
```

For grids and selectors, opt in with `New-ConsoleDataGrid -Find`, `New-ConsoleSelect -Find` (also with `-Multiple`), or `New-ConsoleTreeSelect -Find`. Set `Find = true` on the C# controls or their fluent definitions. Use `/` or Ctrl+F to open the bar and Enter or Shift+Enter to move between matches. Escape or moving focus closes the bar. A second Escape clears the query. Typing clears the retained query and goes to the control's quick search, filter or hotkeys. In a grid with quick search disabled (`-NoQuickSearch` or `QuickSearch = false`), or in the document viewer, `n` and `N` repeat the retained query.

Each matching row counts once. Grid find searches every column configured to be shown, including columns clipped by the terminal width. Choice find searches enabled, visible items by label, badge or description and moves the highlight without committing a choice. Tree find searches names and displayed values in the current filtered, expanded view.

Inside `Show-ConsoleApp` content, `New-ConsoleLogRegion` makes the retained, scrollable log (`LogViewport` in C#, `Ui.LogViewport()` in fluent C#), and `Write-ConsoleLogEntry -WidgetId deploy.log` adds lines while the app runs. `Watch-ConsoleLog` and a multiline text input (`New-ConsoleTextInput -Multiline`) have the same find bar.

## Variations

- Put any part inside another: a splitter of an outline and an accordion is the incident workbench's runbook, and tabs hold whole screens.
- Pin a value at start: `-Ratio`, `-Expanded`, `-SelectedIndex` and `-Value` (or the C# properties of the same names) set the opening state.
- Read the parts from code: each `Key` is a field of `$State` in a binding or callback, so a line can follow the selected tab, outline entry or tree node.
- Turn the mouse off for one app with `Show-ConsoleApp -NoMouse`; every pointer action still has its key.

Put the parts together in the [incident workbench](/demos/incident-workbench/), [chart and table](/demos/chart-table/), [help sections](/demos/help-sections/) and [settings tabs](/demos/settings-tabs/) demos. The [log tail demo](/demos/log-tail/) uses the text input's find bar after a live run.

## Next

- [Forms and dialogs](/docs/forms-and-dialogs/): ask several questions at once and confirm before acting.
- [Help, errors and progress](/docs/help-and-defaults/): PowerShell help, errors and progress drawn by ConsoleMonster.
- [Test, record and drive apps](/docs/testing/): run any of these parts on a headless terminal.
