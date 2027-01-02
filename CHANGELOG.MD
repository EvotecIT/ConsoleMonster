### Unreleased

#### Changed
- Your text keeps its characters. `Łódź 東京 🚀 ✅` stays like that on the screen and in every file, also in the classic console, in a scheduled task and with `CONSOLEMONSTER_GLYPHS=ascii`. The simpler sets still replace what ConsoleMonster draws itself: borders, marks and icons. A character that the console font lacks looks the way the console shows it. Only control characters and escape sequences are removed.
- Dates show their own time. A UTC value is followed by `UTC`, and a value with another offset by that offset, such as `+05:30`. Before, both were converted to local time without a word, so `LastWriteTimeUtc` looked the same as `LastWriteTime`. To see local time, pass `$_.LastWriteTimeUtc.ToLocalTime()`.
- Files and redirected output always have the date, not just `3 d ago`.
- Sizes look the same in tables, charts and the overview, such as `1,82 TB`, with the decimal sign of your culture. Before, a chart showed `397G` and the overview `1492.8 GiB`.
- Everyday views and `Show-Console` mask every value under a secret name as a whole, such as a number, a hashtable or the list in `{"passwords": ["a", "b"]}`, and do not read it. Counts of tokens, such as `max_tokens` or `TokensUsed`, stay readable when they are numbers. The variables pane of the script debugger masks numbers by the same rule. Before, a list showed the length of each value, and numbers and other collections were shown.
- An object inside a cell shows its names and values, such as `Cpu=2, Ram=4`, instead of one of its values or its type.
- `NaN` and infinity show as `NaN` and `∞` in tables, so they no longer look like a missing value.
- A default that the prompt itself would refuse, such as port 443 with `-Maximum 100` or an empty required text, is an error in a job where nobody can answer. The message names the problem. Before, the script went on with that value.
- `Compare-ConsoleObject` compares nested objects below `-Depth` by their values. Equal ones are no longer reported as changed, and a difference is one change under the name of the nested object. Values it cannot compare are listed as not compared.
- `New-ConsoleChart` refuses a missing sample in a line, scatter or sparkline chart and says how many are missing. Before, `-Values 1,$null,3` drew a zero and a line closed the gap. A histogram leaves missing samples out with a warning.
- Plain text output of `Export-ConsoleFrame` and `ToText` draws a chart with several lines the way a terminal without colours does, so each line has its own character and matches the legend. A chart with one line keeps its fine drawing, now also in terminals without colours.
- The first argument of `New-ConsoleChart`, `New-ConsoleKeyValue`, `New-ConsoleStatusList`, `New-ConsoleLanes`, `New-ConsoleCellMap`, `New-ConsoleSummaryBar` and `New-ConsoleDashboard` is the data, label or title, as in `New-ConsoleKeyValue @{ Port = 443 }` or `New-ConsoleDashboard 'Nightly' { ... }`. Before, it was the live name and the output was empty. Scripts that gave the name there need `-WidgetId`. `New-ConsoleProgress 'Packages'` still takes the live name first and now shows it as the label when there is no `-Label`.
- Status columns with word markers, such as `[SKIP]` in plain ASCII output, keep the value: `[SKIP] Stopped` or `[BUSY] Running`. Only a word that the marker repeats is left out.
- `Invoke-ConsoleRun { ... }` without any input runs the script block once. An empty pipeline still runs nothing.
- `-Height` of a panel or another widget inside `New-ConsoleColumns` is its height. Before, it became the width. In C#, `Fixed` still sets the width there.

#### Fixes
- `Show-ConsoleTable > file.txt`, `*>` and `6>` write the output to the file, for every `Show-*` command. `Write-ConsoleText` follows `*>` and `6>`, as `Write-Host` does. Before, a real console showed it on the screen and left the file empty.
- `New-ConsoleTable` that PowerShell 7 prints itself or sends to `Out-File` is fast for long tables. Before, 4,000 rows took about 40 seconds and 10,000 about five minutes; now it is a few seconds.
- HTML and text exports contain all columns of the table. Without `-Width`, the page is as wide as the table needs. Where columns still don't fit, the line below names all of them.
- A folder in a listing no longer turns the sizes into plain numbers and hides the total: `Get-ChildItem | Show-ConsoleTable Name, Length -ShowTotals`.
- A table with `-ShowTotals` says below which columns hold text and have no total, for example after `Import-Csv`.
- Totals and averages are exact for every mix of whole numbers, decimals and fractions, also at the limits of `[decimal]`.
- `Export-ConsoleFrame` has `-NoClobber`, `-WhatIf` and `-Confirm`.
- `3, 5, 2, 8 | New-ConsoleChart -Type Line` draws a line, and `-Type Histogram` chooses the ranges itself when `-Edges` is left out.
- Tab completes property names for `-Property`, `-GroupBy`, `-StatusProperty` and the chart parameters, and the names of the demos for `Get-ConsoleDemo -Slug`.
- `Show-ConsoleGrid` in a job or a file no longer groups the digits of ids.
- The Updates panel of `Show-ConsoleOverview` says `Not read in time` instead of ending with `…`.
- Groups use the exact value of a date, a number or a list. Before, two times in the same second, or two lists with the same first five items, became one group.
- Escape sequences in data no longer reach the terminal from the plain output of `Watch-ConsoleLog`, from questions without the full-screen view, or from the lines that `Invoke-ConsoleRun` and `Invoke-ConsolePester` print.
- Columns added to a table after its rows no longer make it fail.
- Two different values at the ends of a chart axis always have different labels.
- A dashboard with a full queue takes a row together with its group or not at all.
- Stopping a dashboard from its own clock or another callback no longer hangs.
- Recordings keep the status of a table cell and no longer hold removed regions in memory. `AutoRecord` with a name such as `run?` leaves other recordings alone.
- `Get-Process | Show-ConsoleTable Name, Id` shows those columns, as `Format-Table` does, and `New-ConsoleTable` too. Column hashtables also take `A`/`Align`, `F`/`Format` and `W`.
- `WarnAbove`, `FailAbove` and the other thresholds of a column colour numbers that `FormatString` formats too.
- A misspelled property name gives a warning with the closest name instead of a column of `-`. `-GroupBy` does too.
- `Invoke-ConsoleRun` and `Invoke-ConsoleDashboard -Parallel` give each item both as `$_` and to a `param($item)` block.
- `Invoke-ConsoleDashboard` and `Invoke-ConsoleRun -Parallel` warn about variables of your script that are empty in there, and name the `$using:` form to write.
- `Get-ChildItem -Recurse | New-ConsoleTree` shows files under their folders, and `-Depth` limits the levels.
- `New-ConsoleFacts` shows the properties of ordinary objects and hashtables instead of nothing.
- `3, 5, 2 | New-ConsoleChart` draws a bar for each number.
- `Write-ConsoleAnnotation` takes the message first, writes a notice without `-Level`, and accepts `Info` and `Success`.
- More parameters have the name you may know from another command: `-ForegroundColor` for `-Color`, `-Prompt` for `-Title` of the `Read-Console*` prompts, `-Kind` for the chart `-Type`, `-Status` for the `-Level` of annotations and log entries, and `-LabelProperty` and `-StatusProperty` for diagrams.
- Markup errors name the unknown word and its position, and show how to write literal brackets: `[[0]]`.
- Items piped to `Use-ConsoleProgress` give an error that shows where the loop goes.
- Widgets that fill the width no longer wrap by one character when PowerShell output goes to a file or pipe.
- One warning shows as `1 warning` everywhere.
- The help lists every key of a column hashtable, such as `WarnAbove`, and its examples are shorter and run as pasted.
- In CI, `cmon` and C# programs no longer write colour codes into a file, so `cmon explore settings.json > copy.json` stays valid JSON. CI logs keep their colours.
- Theme names work in every spelling everywhere: `HighContrast`, `high-contrast` or `colorblind`, in `Set-ConsoleTheme`, `Test-ConsoleTheme`, `cmon view --theme`, `cmon theme`, the settings and `CONSOLEMONSTER_THEME`. `cmon view --theme` also takes the catalogue schemes.
- `Export-ConsoleRecording` applies the trims to text, Markdown, asciicast and the final frame too, so output after the cut no longer ends up in those files. A clip that ends inside a full-screen program shows that program's last screen as text. In C#, `SessionRecording.Trim` gives the selected part.
- An asciicast export keeps the last character of a row that fills the whole width.
- A short clip from a long recording keeps its full frame rate and exports much faster.
- `Export-ConsoleRecording -Dashboard` writes the last screen for `-Format Text` or a `.txt` file. Before, it wrote HTML.
- `New-ConsoleTable -Live -GroupBy` shows the groups. Rows added later join theirs, also in a table that starts empty. A row without a value goes under `(none)`.
- `New-ConsoleTable -Live` applies `-CardsBelow`, `-RecordViewRows` and `-NoStableWidths`, and with `-Table` also the title, border, header and other display options, including `-ShowTotals:$false` and `-Wrap:$false`.
- A replayed live table sorts and formats numbers, dates and durations like the original run. Older recordings still play.
- A live table follows `SortColumn`, `SortDescending` and `MaxRows` when they change after the first render.
- `Show-Console -Title` works in the Markdown and Error views.
- A log region with `Wrap` and `ShowTimestamp` shows the end of long messages in its first render too.
- Large tables with `MaxRows`, live tables with `MaxRows` and long logs with timestamps redraw much faster.
- `FreePhysicalMemory`, `TotalVisibleMemorySize` and the other sizes that `Win32_OperatingSystem` and `Get-ComputerInfo` report in kilobytes show as `3.73 GB` instead of `3.73 MB`, also in bar charts.
- `New-ConsoleChart` labels rows without a `Name` property with their number instead of `System.Reflection.Missing`.
- Dates without a time, times, big numbers, patterns, script blocks and mail addresses show as one value in tables, the inspector and comparisons instead of a list of their properties.
- `Compare-ConsoleObject` notices different tuples, patterns and script blocks.
- Diagrams with more than 60 nodes or links, and those where no route between the boxes is found, show as a tree. Before, they took many seconds or failed.
- A tree with one collapsed or repeated node keeps the values of all its nodes in narrow windows, directly after their labels.
- Markdown export of a tree ends at a node that contains itself, and includes the value columns.
- Recordings, exports and players keep the row with the cursor when the window gets smaller, draw the lines of programs such as `dialog` and `mc` instead of letters, and repeat characters that a program asks to repeat.
- Highlighted code that already has colour codes no longer shows their remains, such as `[32m`.
- A menu closes completely while an action still runs or choices still load. A question that the action asks afterwards is cancelled instead of waiting forever.
- `Read-ConsoleForm -Preset` applies the preset in a job where nobody can answer. Before, the result had the defaults. Values that the app applied beforehand count too, also for choices that load.
- A number field for whole numbers refuses a default such as 1.5 there, and stepping a number stops at the largest possible value instead of failing.
- `Compare-ConsoleObject` with several key properties keeps items apart when a key contains `|`. Such a key shows in quotes, as in `"a|b"|c`.
- A test run no longer shows a finished test as running, and a run without a single executed test says `skipped` or `not run` instead of `passed`.
- Dates before 1900 work in cultures whose calendar doesn't cover them, such as `ar-SA`.
- Activity lists leave out a remaining time without end instead of failing, and draw thousands of activities much faster.
- A stacked bar shows the right shares for extremely large values.
- A GIF keeps an opening screen that has only coloured cells.
- Lists without a full-screen grid, including the one for screen readers, follow the filter, sort order and hidden columns of the grid.
- Grid values that load later move to their place in the sort order.
- Line prompts end with an error when the input ends before a required multiline answer. Before, they asked forever.
- Text prompts apply the maximum length in line and accessible mode too, a disabled choice can no longer be taken as the default, and a multiple choice that is shown again starts from its current default only.
- Custom validation of numbers and dates runs once per answer in line mode.
- A replay that is cancelled before it starts leaves an existing recording alone. `AutoRecordMaxBytes` counts bytes and covers all automatic recordings together when a session ends.
- `Markup.Interpolate` aligns and formats values that contain brackets.
- Very long lines with many colours, such as minified code, wrap much faster. Wide characters no longer spill over the edge of a clipped area or a shortened text.
- `cmon explore` and `cmon view` write a code file with long lines unchanged into a pipe or file. Before, long lines were wrapped, so redirected JSON was damaged.
- `Compare-ConsoleText` and `cmon diff` find the changed lines of large texts with many changes, instead of showing everything as removed and added. Very long lines no longer slow it down.
- Text that already has colour codes no longer leaves their remains, such as `[31m`, in terminals with a simpler character set.
- A subtotal covers its whole group when `MaxRows` cuts the group.
- Titles and captions with several lines show all of them, joined by a space.
- `New-ConsoleKeyValue` formats numbers and dates in the culture of the presentation, and shows a missing value as missing.
- `Compare-ConsoleObject` warns when no object has a property that `-Key` or `-CompareProperty` names.
- `New-ConsoleSummaryBar -NoElapsed` hides the time left too, and a bar that was just created no longer shows a made-up one.
- `New-ConsoleFlow` takes numbers as steps.
- `Export-ConsoleFrame` refuses extensions such as `.gif` and `.pdf`, which it can't write, unless `-Format` names the content.
- A damaged JSON Lines file is reported with its line, and a CSV file with the row that doesn't match its header and a hint when it uses semicolons.
- `Show-Console -View Json` points to `-View Code` for a file that isn't valid JSON.
- `New-ConsoleChart` names the parameters as you type them when a chart doesn't support one, and says what a sparkline or histogram needs instead of a hashtable.
- Live tables keep rows whose date keys differ only in milliseconds. Before, they became one row. `Update-Console -RemoveRow -Key` takes such a date too.
- Totals and averages of very small numbers, such as `1e-10`, are no longer shown as `0`.
- Live tables sort typed cells by their value, and redirected output includes that value instead of leaving it blank.
- Redirected output of a live table or log with a filter contains only what the filter shows.
- Very narrow progress bars and stacked bars leave out a percentage, count or total that does not fit. Before, `87%` could show as `7%`.
- `New-ConsoleChart -Type Stacked` keeps records with the same label, as `A` and `A (2)`.
- Line, scatter and inline trend charts place points correctly when the values span more than about `1.8e308`.
- Sparklines with negative values show their trend. Heights start at the lowest shown value.
- Pasting into a one-line prompt keeps the spaces at the end of the text. Only the line break is dropped.
- On Linux and macOS, a pasted line ending that arrives in two parts counts as one Enter.
- CI annotations and group titles no longer contain colour codes.
- Bar and stacked charts with thousands of records are built much faster.
- A live session that fails to start, for example because another one is running, leaves earlier recordings alone. Before, it emptied or deleted them.
- Recordings that skip delays keep the console lines written during a full-screen session.
- Recordings of a region inside another region include the last change.
- A live widget that is shown in two regions, or moved from one to another, keeps receiving updates when one of them is cleared.
- A fast replay waits while the update queue is full. Before, it left out events without a word.
- Records that one process writes to a log file at the same time no longer get lost. On Windows, several processes can also start and write the same log file together without damaging it.
- Recordings of a live table keep rows given as a list or any other collection.
- Typing in a multi-line text box stays fast in long texts. Before, a few thousand characters made each key slow.
- `MaxLength` of a multi-line text box no longer cuts an emoji in half.
- Shift+F3, and F3 with Ctrl or Alt, work in terminals that send them as `ESC[1;2R`.
- Holding a key on Windows while the program is busy counts every repeat, not only the first 32.
- After a terminal reset, recordings and players show the cursor again and no longer carry on a link or the mouse mode from before.
- A stacked bar with more segments than cells gives the cells to the largest shares. Before, a share of 99.8% could disappear. A legend that is too narrow leaves out percentages or counts instead of cutting them, and a cut line chart legend ends with an ellipsis.
- Table totals and averages keep small numbers next to very large ones, also when whole numbers and fractions are mixed, and an average of very large numbers no longer becomes a dash.
- Live tables sort every mix of number types by value, such as 2 before `[uint16]10`.
- `New-ConsoleChart` keeps the `Status` and `MissingText` of `ChartItem` objects.
- `New-ConsoleTable -Live -ShowTotals` shows totals in a table that starts without rows.
- A labelled sparkline with more values than columns keeps a short spike.
- `-Maximum` of a line or scatter chart holds when it is below all values, and a chart without values yet keeps its fixed limits.
- Axis labels of line, scatter and histogram charts show more digits when two of them would read the same, such as `10000` and `10001` instead of `10k` twice. Labels that do not fit are left out. Before, a narrow chart could cut `10000` to `1000`.
- `New-ConsoleRows`, `New-ConsoleColumns` and `New-ConsoleDashboard` refuse a negative `-Gap`, which wrote content over its neighbour.
- `-Gradient` keeps the bold text, backgrounds and links of `-Markup`.
- `Enable-ConsoleFormatting` works together with modules that bring their own default views, such as PSEventViewer. Both show their views, whichever module was imported first. Windows PowerShell holds one version of ConsoleMonster for all modules, so import ConsoleMonster first there when the other module brings an older one. Before, it warned about an existing `Out-Default` function and changed nothing, and with `-Force` the views of the other module were gone.
- `Set-ConsoleDefaultDisplay -Mode Off` without `-Module` turns off the default views of every module. Before, it changed nothing.
- `-MaxRows`, the note about the rows left out, and the totals work the same in a table, in cards and in the record view of a few rows. Before, the record view showed every row and no totals, and cards left out a total of the first column.
- Data bars follow a cell that is replaced in an existing table.
- Tables with thousands of small groups take less time to draw.
- `New-ConsoleTree` and `Show-ConsoleObject` take the object as the first argument, as in `New-ConsoleTree @{ a = @{ b = 1 } }`. A word in front is still the title of a tree.
- Group headings write numbers and dates like the cells of the table. Seconds show only when two groups would read the same.
- `Write-ConsoleAnnotation -Level Errored` and `[StatusKind]::Error` give an error instead of a notice.
- A typed cell, such as `[TableCell]::FromValue(1024)`, uses the presenter of its column in a list too.
- `Invoke-ConsoleRun -Parallel -TimeoutSeconds` counts an item as timed out when it ends shortly after its limit. Before, it could pass.
- `Read-ConsoleNumber -Integer` refuses a default such as 1.9 in a job where nobody can answer, also together with a fractional minimum. Before, it returned 1.
- `Update-Console -Row` without a value for a column leaves the cell empty. Before, redirected output and recordings showed `System.Reflection.Missing`.
- Live tables use the same row keys for numbers such as 1.5 in every culture, so `-RemoveRow -Key 1.5` finds the row.
- A log file whose last line has no line break gets one before the next record.
- A clip that is trimmed shortly after a change ends with the changed screen, also with few frames, and still repeats a character that the screen no longer shows.
- In C#, text that starts left of a `Region` no longer overwrites the cells next to it.

### 3.4.1 - 2026-12-30

#### What's new
- [Recordings](https://consolemonster.dev/docs/recording/) in asciicast v3, which asciinema 3 and dashboard exports write, play and export like v2 ones: with `Export-ConsoleRecording`, `cmon view` and `SessionRecording.Read`.

#### Fixes
- In a grid that is too narrow for all of its columns, the note about the hidden ones no longer covers the last row.

### 3.4.0 - 2026-12-30

#### What's new
- [`DefaultDisplayRegistration.RecordSize`](Docs/Module-Views.md#records-that-hold-large-objects) lets a module state the size of its records. Without it, a record with more than about 8,000 nested values doesn't fit into a view.

### 3.3.0 - 2026-12-28

#### Breaking changes
- **[Supported runtimes](https://consolemonster.dev/docs/install/)**: ConsoleMonster now targets only runtimes that are still supported, so .NET 8, .NET 9 and PowerShell 7.0 to 7.5 are gone. The packages target net10.0 and net472, plus netstandard2.0 where they had it. The module needs Windows PowerShell 5.1 or PowerShell 7.6 or later, and says so when an older PowerShell 7 imports it. The `cmon` .NET tool and the app template need the .NET 10 SDK; the native `cmon` archives need no .NET. A .NET 8 or 9 app that updates gets the netstandard2.0 build, which has no trimming or AOT annotations and does not read `JsonElement` members; stay on 3.2.2 until the app moves to .NET 10.
- **Prompts stop the script when there is no answer.** After Esc or Ctrl+C, or in a job where nobody can answer, `$name = Read-ConsoleText 'Database to drop'` used to report an error and let the next line run with an empty value. Prompts now stop the script with exit code 1, as `throw` does, and so does a form that needs an answer nobody can give. `try`/`catch` works as before, with the same `PromptCanceled` and `PromptNeedsValue` error ids. A cancelled form still returns nothing, and closing a grid or menu still continues.
- `Invoke-ConsoleDashboard` stops the calling script when its script fails, and first returns what the script had produced. Before, the caller went on and the output was lost. Add `-ErrorAction Continue` to go on. With `-Parallel` the other items still finish, and every failed item is reported instead of only the first.
- `Read-ConsoleSelect` and `New-ConsoleField -Kind Select` report a `-Default` that is not one of the choices, and list the choices. Before, a typo was ignored.

#### What's new
- **[Apps below the prompt](Docs/Interactive-Apps.md#below-the-prompt)**: `Show-ConsoleApp -Inline` runs an app under the command you just ran, as tall as its content, so earlier output stays in view. Lists and dialogs make room for themselves. The app clears its rows when it ends, or leaves its last view with `-KeepView`. In C#, set `Inline` and `KeepView` in `ConsoleAppOptions`.
- **[Text editor](Docs/Full-Screen-Controls.md#text-editor)**: `New-ConsoleTextEditor` and `TextEditor` put a full editor in an app, with colours for the language, line numbers, undo and redo, find and replace, selection and go to line. `cmon edit` is built on it.
- **Shift+Enter works on Linux and macOS.** In Kitty, Ghostty, WezTerm, foot, Alacritty and other terminals with the kitty keyboard protocol, prompts and apps tell Shift+Enter, Ctrl+Enter and Ctrl+Tab from the plain keys. `CONSOLEMONSTER_KEYBOARD=basic` turns this off.
- **[Script debugger](Docs/Script-Debugger.md)**: `Invoke-ConsoleDebugger ./deploy.ps1` debugs a PowerShell script on a full terminal screen, also over SSH and on Server Core. It shows the source, variables, call stack, breakpoints and output, steps with the keys from Visual Studio Code or with single letters, and runs expressions where the script stopped. Breakpoints can have conditions, it can stop where an error is thrown, and secrets in the variables pane stay masked until you reveal them. The source, the script's output and expression results are not masked.
- [`Get-ConsoleLastOutput`](Docs/Everyday-Formatting.md#reopen-the-last-output) returns the objects the last command displayed, so you can sort, filter or browse them without running it again: `Get-ConsoleLastOutput | Show-ConsoleGrid`. `Enable-ConsoleFormatting` keeps the first 1000 objects until the next command displays something. `-LastOutputLimit` changes the limit and `-Exclude LastOutput` keeps nothing.
- `Enable-ConsoleFormatting -LastOutputKey F9` binds a free PSReadLine key that opens the last output in the grid and returns to the line you were typing. A key that is already in use is left alone.
- [`Copy-ConsoleLastOutput`](Docs/Everyday-Formatting.md#copy-it-as-text) copies what the last command showed as plain text, errors included, without running it again. It also works over SSH, in terminals that support OSC 52. `Get-ConsoleLastOutput -AsText` returns the same text, and `Enable-ConsoleFormatting -LastOutputCopyKey F7` binds a free key.
- **[Recorded shell](Docs/Everyday-Formatting.md#recorded-shell)**: `Invoke-ConsoleShell` starts a PowerShell session that keeps everything the last command showed. `Copy-ConsoleLastOutput` and `Get-ConsoleLastOutput -AsText` then include warnings, `Write-Host` and programs such as `git`. The text stays in memory until another command shows something.
- XML elements and documents typed at the prompt show their attributes, child elements and text instead of PowerShell's table of nodes.
- **[Dump](Docs/CSharp-Quick-Start.md#show-any-value-with-dump)**: `value.Dump("Title")` shows any C# value as a table, inspector, error view or plain text and returns the same value, so it fits inside a LINQ chain. It appears after `using ConsoleMonster.Dumping;`. On .NET 10, `Dump` on an `IAsyncEnumerable<T>` is a table that grows while items arrive.
- **[Single-file apps](Docs/CSharp-Quick-Start.md#single-file-apps)**: `dotnet run app.cs` with `#:package ConsoleMonster` works, also when published as a native executable. `ConsoleMonster.Examples.FileBased` has three examples.
- **[Hot reload](Docs/CSharp-Quick-Start.md#hot-reload)**: under `dotnet watch`, live sessions, full-screen apps and prompts redraw after a code edit and keep their state.
- **[Metrics and traces in the hosting dashboard](https://consolemonster.dev/docs/hosting/)**: `AddConsoleDashboard(dashboard => dashboard.ShowTelemetry = true)` shows a .NET host's own `Meter` and `ActivitySource` data live, with no exporter or collector. Counters and gauges have trends, histograms show p50, p95 and p99, and recent activities are drawn as a waterfall with errors marked. Filter by meter, instrument and activity source. `Telemetry.PlainSummary` writes a plain summary at the end when there is no interactive terminal.

#### Changed
- `ConsoleMonster.Markdown` and the module use OfficeIMO.Markdown 4.1.0, so they load next to other packages that already moved to OfficeIMO 4.
- Lines and keys typed or pasted while a prompt is closing now reach the next prompt on Linux and macOS. Prompts and apps there turn on bracketed paste, so a pasted text with several lines stays in one answer.
- Recordings and screens served to other programs redact more: the value after names such as `DB_PASSWORD`, `GITHUB_TOKEN` and `AWS_SECRET_ACCESS_KEY`, JSON members such as `"password": "…"`, passwords in URLs, `Authorization` headers, options such as `--password value` with any quoting or escapes, and GitLab and Slack tokens.
- `Invoke-ConsoleDashboard` warns when it receives pipeline input without `-Parallel`, because the script runs once and ignores the items.

#### Improved
- `Show-Console` expands nested objects and lists as the prompt does. Before, nested JSON showed `x  +1 field` and `2 items` where the prompt showed the fields and a table. It also masks values that look like secrets, such as `password`, by the same rules. Choose a view, such as `-View List`, or set `$ConsoleMaskSecrets = $false` to read them.
- [`cmon pick`](ConsoleMonster.Cmon/README.md) works where scripts need it: `branch=$(git branch | cmon pick)` shows the list on the terminal and returns only the answer. Before, it failed when its output was captured.
- Enter accepts in Commander dialogs: it uses the highlighted command or folder and starts a copy, move or new folder. Deleting still starts on Cancel.
- Lists with thousands of choices respond at once. With 10,000 choices each key took about a tenth of a second.
- The native `cmon` for Windows x64 is less than half its previous size: 25.4 MB instead of 62.2 MB.

#### Fixed
- Commands and scripts that ConsoleMonster writes for you quote curly apostrophes, such as `’`. PowerShell treats them as string ends, so a value containing one could run its remaining text as a command.
- Saving form answers or a preset no longer replaces a file that cannot be read. After a stray comma, the next save deleted every other preset. The save now fails with the file's path and leaves the file alone.
- `-Property 'Zz*'` warns when no property matches, and `-Property '[PW]*'` selects by PowerShell's own wildcard rules. Both failed with "Index was outside the bounds of the array".
- `Compare-ConsoleObject -Ignore '*Id'` ignores `ProviderId`. A pattern could miss names that contain its text twice.
- An app in a window that is too small names the key that closes it. It always said Esc, also where only Ctrl+C worked.
- The inspector and automatic views show an object without public properties as its text, where they used to leave the member out or print an empty table. In native and trimmed apps this includes nested objects whose properties were trimmed. Automatic views no longer add trim warnings when an app is published.
- A table of objects with more than 12 properties says which ones it left out: `+8 columns (c13, c14, …)`. `-Property *` selects them all; a narrow window can still hide some and says so. Before, `Show-ConsoleTable`, `New-ConsoleTable` and `Export-ConsoleFrame` dropped them without a word.
- Text that already has ANSI colours, such as `$PSStyle` output, keeps them in tables, panels, trees, charts and logs. Before, the codes printed as text: `[32mPASS[0m`.
- Line charts draw every value. With more values than columns they drew only the newest ones, so an early spike set the scale but was missing from the line.
- Chart labels keep small and large numbers readable: `0.004`, `1M`, `3G` and `1.5T` instead of `0`, `1000k`, `3000M` and `1500000M`.
- The prompt shortens a long path before it drops the git segment or another part of the left side.
- A widget that fails in a live dashboard shows a one-line note in its own area and the rest stays. `LiveSession.LastError` has the exception. Before, the whole screen was replaced and the error was lost.
- Full-screen views draw the bottom-right cell, so a panel there has all four corners.
- A web address or path that is shortened or wrapped opens the whole address. Before, the link led to the visible part. An address with brackets, such as `https://en.wikipedia.org/wiki/Terminal_(macOS)`, keeps the closing one.
- Commander and folder sync work on the exact file you chose. On Windows, deleting, moving, copying, viewing or editing a file named `report.` or `report ` could act on `report` beside it. The Recycle Bin can't take such names, so Commander reports that and leaves the file in place.
- Moving a folder within a drive fails without moving anything when a file inside it is open, unless the destination folder already exists. Before, the folder could end up split between the old and new location. Retry moves the whole folder once the file is closed.
- Recordings keep very long lines, such as Base64 data. On a slow or busy computer the search for secrets could run out of time, and `[REDACTED: pattern timeout]` replaced a line with nothing to hide.
- Lines written while a live session closes, or while another component takes over the screen, stay in order, and flushing a full-screen session no longer loses them. Before, later rows of an asynchronous `Dump` could print above earlier ones.
- Recordings and shared screens mask a list of secrets, such as `"passwords": ["…", "…"]`, also when indented JSON spreads it over several lines.
- Copy, preview, `cmon view` and the other readers open files that another program is still writing, such as logs.
- Permanent deletion removes read-only folders on Windows.
- Copies keep NTFS alternate data streams, such as the mark on downloaded files. A copy warns about streams it could not keep, and a move leaves the original in place. Folder sync still copies only the file content.
- Commander confirmations show whole paths, with the source and target of a copy or move. Help and output dialogs wrap long lines and no longer say "Paused".
- Folder sync keeps each file's modification time and no longer offers its own `.cmon-sync-*` backups.
- The zsh prompt no longer stops with `unknown function: int` after the first command.
- Tables, totals and grid sorting keep every digit of large whole numbers and decimals. Before, `9007199254740993` and `9007199254740992` printed the same. JSON numbers keep their digits too.
- A small number such as `0.004` no longer shows as `0`. Columns with an explicit number of decimals still round to it.
- The prompt masks secrets in hashtables, such as `@{ password = 'x' }`, also in nested ones. Before, it showed them in clear. `$ConsoleMaskSecrets = $false` shows them.
- Everyday views and `Show-Console` mask every text value in a list with a secret name, such as `{"passwords": ["a", "b"]}`. Before, only values that looked like tokens were masked.
- Everyday views mask `SMTP_PASS` and `redis://:password@host`, and show `PasswordLastSet`, `PasswordPolicy` and file digests such as SHA-256.
- Markup keeps an unclosed number in brackets, so `Failed at items[0]: value [255] rejected` prints in full. `[208]text[/]` is still a colour.
- `Invoke-ConsoleRun -Parallel` and `Invoke-ConsoleDashboard` run their scripts in the caller's current folder, and app actions run in the folder where they were defined, so relative paths resolve as they do outside.
- On Linux and macOS a process ended by SIGTERM or SIGHUP leaves the alternate screen, shows the cursor and restores normal input. Before, SIGHUP never did, and SIGTERM did not on .NET 10. A program that handles the signal itself keeps its view open until it stops.
- Default views show column headers whole when the terminal has room. Before, a header longer than its values was cut, such as `Compute…` for `ComputerName`, however wide the window was. Values still come first in a narrow one.
- A long reason under Needs attention in a dashboard frame wraps to the next line instead of ending in `…`. The `Summary` length gives each reason at most two lines.
- `AttentionOf("policy", "policies", 48)` names the plural of what a dashboard frame counts. Before, the fluent builder could only add an `s`: `48 policys`.

### 3.2.2 - 2026-12-21

#### What's new
- Open [Commander and the other cmon apps](ConsoleMonster.Cmon/README.md) from a searchable launcher. Use `cmon files` to work in two folders, F3 to preview files and F4 to edit text. Compare files or directories with `cmon diff`, browse structured data, follow logs and monitor processes.
- [Read a README in the terminal](Docs/Read-Markdown.md) with `cmon view README.md` or `Show-Console -View Markdown -Path ./README.md`. Follow relative Markdown links in the pager, print a table of contents or opt in to local images. The new `view` command in `ConsoleMonster.Cmon` also reads standard input, JSON and source files and can refresh a file on save.

#### Fixed
- Markdown keeps file and FTP destinations as text. The pager resolves local Markdown documents relative to the file you opened.
- Paged frame exports check all numbered paths before writing and protect unrelated or edited pages. Frame exports reject recording paths ending in `.cast`.
- Retrying a failed move or permanent deletion leaves new siblings alone. Folder merges reject linked destinations and Unix copies apply file permissions before publication.
- Live sessions handle failures from the initial render clock, reject cyclic region updates and keep queued state when a widget leaves and rejoins the layout.
- Non-breaking hyphens, narrow spaces, superscript digits and the figure dash now print in their plain form on the Basic and ASCII tiers instead of showing as `?`. ASCII fallback keeps the original cell width. The figure dash prints as a hyphen under every width profile.

### 3.2.1 - 2026-12-10

#### What's new
- **[Document viewer in apps](https://consolemonster.dev/docs/app-parts/#documentviewer)**: `New-ConsoleDocumentViewer` and `DocumentViewer` put Markdown or another widget beside app controls. The viewer shares the pager's outline, pinned heading path, folds, tabs, find and anchor history. Its state value reports the heading being read.
- **[Prompt segments](https://consolemonster.dev/docs/prompt/#optional-segments)**: `java`, `ruby`, `terraform` and `docker` join the optional prompt segments, and the Developer preset shows Java, Ruby and Terraform in their project folders. They read version pins, `.tool-versions`, the JDK `release` file, the Terraform workspace and the Docker context from files and environment variables, in the order Docker and asdf use. Java and Ruby run `java --version` or `ruby --version` only when nothing is pinned, and Terraform and Docker run nothing. Oh-my-posh themes with these segments now import them.
- **[Install cmon](https://consolemonster.dev/docs/prompt/#other-shells)**: each release now has native `cmon` archives for Windows, Linux and macOS on x64 and Arm64, with checksums, and `cmon` is a .NET tool: `dotnet tool install --global ConsoleMonster.Cmon`.
- **[Find and linked selection](https://consolemonster.dev/docs/app-parts/#the-find-bar)**: `-Find` adds a find bar to grids, single and multiple choice lists, and object trees. `-LinkKey` connects `TreeSelect` and `Outline` to other controls through app state.
- **[Shell completion for command-line tools](https://consolemonster.dev/docs/commands/)**: `CommandApp.ShellCompletion` adds a `completion` command that writes a completion script for bash, zsh, fish or PowerShell, so Tab completes the tool's subcommands, options and values, with their descriptions in the shells that show them. `CompletionScript(shell)` returns the same script. `cmon completion <shell>` completes cmon itself.
- **[Command-line parsing](https://consolemonster.dev/docs/commands/)**: one-letter switches combine (`-xvf archive.tar`), and an option with an `ImplicitValue` may leave its value out (`--log` or `--log=warn`). Parse errors are written in the language of the error output: English, Polish, German, Spanish, French or Italian. [Coming from System.CommandLine](https://consolemonster.dev/guides/system-commandline/) maps that parser's API to ConsoleMonster.Commands.

#### Fixed
- **[Shell prompt](https://consolemonster.dev/docs/prompt/)**: the Powerline and Diamond presets no longer draw empty boxes with fonts that lack the Powerline symbols. On the Full glyph tier the arrows are used where they are known to show (Windows Terminal, VS Code, WezTerm, kitty and Ghostty, which draw them themselves, and a console whose font has them, such as Cascadia Code PL or a Nerd Font), and half blocks elsewhere. Before, the live prompt used half blocks everywhere unless Glyphs was set to Full, so Windows Terminal now gets the arrows and the `❯` marker. On the Full tier, `CONSOLEMONSTER_POWERLINE=1` or Glyphs set to Full turns the arrows on for any other terminal. `TerminalProfile.PowerlineGlyphs` holds the decision.
- **[Command-line help](https://consolemonster.dev/docs/commands/)**: help pages from `ConsoleMonster.Commands` list positional arguments in their own Arguments section instead of among the options. `CommandHelp.CreateTopic` puts them in `CommandLine.Values`, so `HelpTopic.Parameters` holds only options. `HelpValue` has `Required` and `Default`, drawn with the localized labels.

### 3.2.0 - 2026-12-04

#### What's new
- **[Prompt themes](https://consolemonster.dev/docs/prompt/#prompt-theme-files)**: five new prompt presets: Minimal, Focus, Timeline, Developer and Cloud. `Export-ConsolePrompt` writes the prompt, or a preset, as a JSON prompt theme file that `Set-ConsolePrompt -Path` and `Show-ConsolePrompt -Path` read (`PromptThemeFile` in C#). Segments can have their own `Background` and `Foreground` colours, and `Set-ConsolePrompt -Marker` changes the input marker. Terminals that cannot draw the marker show `>`.
- **[Reading oh-my-posh themes](https://consolemonster.dev/docs/prompt/#reading-oh-my-posh-themes)**: `Import-ConsolePrompt` reads an oh-my-posh JSON theme as a prompt theme file (`PromptThemeImport.LoadOhMyPosh`). It keeps the segments that have an equivalent, along with their colours and common options, and lists in `Notes` everything it left out.
- **[Prompt in other shells](https://consolemonster.dev/docs/prompt/#other-shells)**: `cmon`, a Native AOT command, draws the ConsoleMonster prompt in bash, zsh, fish, nushell and cmd through Clink. `cmon init <shell>` writes the shell's setup script, which passes the exit code, duration, jobs and width to `cmon prompt`. It reads the same settings and prompt theme files as `Set-ConsolePrompt`, and `--explain` lists each segment's value and time.
- **Command-line parsing:** the new `ConsoleMonster.Commands` package parses command lines with no dependency beyond ConsoleMonster and works with trimming and native AOT. `CommandApp`, `Command`, `Option<T>`, `ListOption<T>`, `Argument<T>` and `ListArgument<T>` describe a tool; values convert without reflection (numbers, enumerations in kebab case, durations such as `1h30m`, dates, paths and arrays). It reads `--name value`, `--name=value` and `--name:value`, `--`, negative numbers and `@file` response files, suggests the nearest name for a typo, and runs value checks, required values and command-wide checks in one pass. Help is a `HelpTopic` drawn by `HelpView`, errors go to standard error, and exit codes are 0, 1, 2 for usage errors and 130 for Ctrl+C. `ValueSource` fills values from a configuration file, `Use` adds middleware, `Complete` returns completions and `CommandBinding<TSettings>` binds a settings class. See [Usage](Docs/Usage.md#command-line-tools).

### 3.1.2 - 2026-12-04

#### What's new
- **[Full-screen run board](https://consolemonster.dev/docs/large-runs/#full-screen-run-board)**: `Start-ConsoleRun -Layout Board` (`LiveRunOptions.Layout = RunLayout.Board`) gives a long run the whole screen as a `RunBoard`: the product's wordmark with a histogram of item durations, the stage track, one lane per group with counts in shared columns, one cell per item, the running items with their full titles, a rail of boxed panels (results, failures by severity, fix first, slowest so far) and a row of charts (pass rate so far, time per item). Hosts add any widget as a panel in the rail or the chart row; panels fit the height by priority and drop out whole. The board adapts at 140, 100 and 80 columns and draws the existing dashboard below 80 × 24. Finished items still reach the scrollback when the run ends. Live widgets in the board's stage track and panels take updates through `LiveRun.Dispatcher`, from any thread.
- **Rows drop panels by priority:** `Rows.DropByPriority` shrinks `Prioritized` rows toward their minimum height and then removes the lowest priorities whole when the height is short, instead of cutting the last rows. `Dashboard.FooterSegments` adds links and other segments to a dashboard's footer, which now shows when it has only segments.
- **Header bar subtitles:** a subtitle that does not fit drops whole facts from the end (`ad.adatum.com forest assessment · 12 targets` instead of `… · 332…`); an ellipsis is used only when the first fact alone is too long.
- **Stacked bar options:** `StackedBar.ShowTotal`, `ShowSwatches` and `ColorPassing` (`New-ConsoleChart -Type Stacked -NoTotal -NoSwatches -ColorPassing`) leave out the total, use one status symbol per legend row instead of a swatch and keep the pass colour for the passing share. In a `CellMap` with `Blocks`, queued items are now the empty track.
- `ScatterPlot` places points by two values with a colour per point, for example each item of a run by finishing order and duration. It takes live points through `Update-Console` and lists its values as text on an accessible profile. `CellMap.Blocks` draws a dense strip of coloured blocks, keeping the symbols without colour.
- **[Registry output that reads like regedit](https://consolemonster.dev/docs/everyday-formatting/#registry-and-secrets)**: Registry output reads like regedit. `Get-ChildItem` and `Get-Item` on a registry drive list each key under its parent (`HKLM:\SOFTWARE`) with its subkey and value counts and up to 12 values as name, type and data: the default value first, `REG_DWORD` and `REG_QWORD` in hex and decimal, `REG_BINARY` shortened with its length, then `+N more · Get-ItemProperty lists every value`. Several keys end with a `keys · values · subkeys` line.
- `Get-ItemProperty` on a registry key shows the values without the `PS*` provider properties, titled with the key path, with each value's type read from the key. Expandable strings show their stored text with the expanded text muted below, and `REG_MULTI_SZ` items and `;`-separated lists (`Path`, `PSModulePath`, `PATHEXT`) take one line each, with missing folders muted. More than three keys (`...\Uninstall\*`) become one table with a row per key and the most common values as columns. `Get-ItemPropertyValue` stays native.
- **[Secrets masked in everyday output](https://consolemonster.dev/docs/everyday-formatting/#registry-and-secrets)**: Everyday views mask values that look like secrets: registry values, `Get-ChildItem Env:` and JSON, REST and CSV records show `•••••• (masked, 24 chars)` for passwords, tokens, keys and connection strings, recognised by name (`PASSWORD`, `SECRET`, `TOKEN`, `API_KEY`, `CONNECTIONSTRING`, `CREDENTIAL` and more) or by shape (JWTs, PEM private keys, well-known token prefixes, passwords in connection strings and URLs, app passwords, long hex and base64 blobs). Masking is display-only. `$ConsoleMaskSecrets = $false` turns it off for the session and the new `Secrets` setting (`Set-ConsoleSetting Secrets Shown`, `CONSOLEMONSTER_SECRETS`) everywhere; explicit `Format-*` commands show values as they are.
- Built-in view headings (`Directory:`, a registry key, a certificate store, a Select-String file) start at the table's left edge instead of one column in.
- `Get-Service` keeps each service on one line and names automatic services that are not running; `Get-Process` sums up which process used the most CPU time.
- `Test-NetConnection` output now uses its ConsoleMonster view (it was registered under the wrong type name) and shows only the checks that ran, with ping latency.
- `Win32_Service` and `Win32_Process` from `Get-CimInstance` or `Get-WmiObject` look like `Get-Service` and `Get-Process`; services that stopped with an error show their exit code.
- `Get-ScheduledTaskInfo` shows each task's last result as a word, failure codes in hex, tasks that never ran and the next task due. `Get-LocalGroupMember` marks members Windows cannot resolve and counts members by source.
- `Get-NetIPConfiguration`, `Get-NetRoute` and `Get-DnsClientServerAddress` have compact views with addresses, gateway, DNS servers and the default route. `Get-NetAdapter` shows link speed for connected adapters ahead of MAC addresses.
- SVG and PNG exports no longer show thin seams where half-block characters meet cells of the same colour, such as Basic Powerline separators.
- `Show-ConsolePrompt -Preset *` names each preset above its preview. On the Basic glyph tier, Diamond segments have half-block caps so they no longer look like padded Plain segments.
- Product modules can give every type in their namespaces a readable console view with one call: `ModuleLease.RegisterGenericView` (display feature level 5). A few wide records become cards, many become a table of the most informative columns; empty fields are hidden, nested objects show their name, collections their first items and count, byte arrays their hex, and sentinels such as `int.MaxValue` or `DateTime.MinValue` a muted `never` or `not reported`. Exact, family and user views and PowerShell format data keep precedence, and the view never runs product getters unless the module allows it.
- A generic view's table lifts text shared by every row (such as one computer name) into its header line with the record count, and shows sizes and durations from units the module declares (`DefaultDisplayGenericView.Units` or `[DefaultDisplayUnit]`) instead of guessing from member names.
- Collected views stop at a row limit with a muted `+N more · pipe to Format-Table for every row` line: 50 table rows or 10 cards by default, `RowLimit` per view, and `$ConsoleViewLengthPreference = 'Full'` for every record. A generic view holds no more records than it shows, drawing the first rows as they arrive. `SeverityMember` (or `SeverityMembers` on a generic view) orders records worst first.
- `LiveRunOptions.ShowSummary = false` leaves the end of a run to the host, and `LiveRunOptions.Summary` takes a callback that builds the host's own summary from the final `RunSnapshot` in place of the built-in problems table.
- With `$VerbosePreference = 'Continue'`, a registered default view that stays native says why once per reason, for example that output is redirected or that an explicit `Out-Default` in a script is not the host's own output.

#### Fixed
- PowerShell resolves `[ConsoleMonster.Text.Markup]` after importing the module, so scripts can call `Markup.Escape()` to keep brackets in alert messages and other text literal.
- `Invoke-ConsoleRecording` never showed product default views: the child ran the whole script as one pipeline whose `Out-Default` was resolved before the script imported anything, and as script output it did not count as the host's own output. Each top-level statement now runs as its own submission, as at the prompt, so a recording shows what the console shows.
- A live run's dashboard stopped at 20 rows, so `HeightPercent` had no effect on tall terminals. It now takes the height the session gives it, and still sheds its parts by priority when that is short.
- `CellMap` cut column names at 12 cells (`ad.evotec.x…`) even when the row had room. Names now show whole when every column fits at the widest name; they are cut at 12 cells, or numbered with a key, only when they do not.
- In a narrow panel, `Distribution` rows cut their count (`2…` for 26). The count now always shows whole: the label shortens first, then the bar, and a detail after the count takes what is left.
- `Export-ConsoleFrame -Format Png` failed with "Height must be between 0 and 1000 cells" for output longer than 1,000 lines. The image now keeps the first lines and ends with a muted `+N more lines` marker; SVG and HTML still hold every line.

### 3.0.3 - 2026-12-02

#### Breaking changes
- The status word `Error` now selects the new `StatusKind.Error` (a check that could not reach a verdict) instead of `Fail`: `-Status Error`, an `Error` cell or column value and `StatusKinds.TryParse("error")` all read as Error. Use `Fail` or `Failed` for a failure.

#### Shell prompt migration

| Earlier formatting option | Prompt configuration |
| --- | --- |
| `Enable-ConsoleFormatting -Include Prompt -PromptLayout TwoLine` | `Set-ConsolePrompt -Layout TwoLine`, then `Enable-ConsoleFormatting -Include Prompt` |
| `Enable-ConsoleFormatting -Include Prompt -PromptSegments 'Path, Git, Status'` | `Set-ConsolePrompt -Left path,git,status`, then `Enable-ConsoleFormatting -Include Prompt` |
| Saved prompt settings in `Formatting` | Pass the layout and segment lists you want to keep to `Set-ConsolePrompt -Layout … -Left … -Right … -Save`. A bare `Set-ConsolePrompt -Save` saves the current Phase 1 defaults if you have yet to configure them. |

#### What's new
- **[Shell prompt with presets, hints and transient prompts](https://consolemonster.dev/docs/prompt/)**: The PowerShell prompt has configurable segment lists, Plain, Powerline and Diamond styles, a right area, optional transient prompts and hints, and shell integration on supported terminals. Use `Show-ConsolePrompt -Preset *` for a preview.
- **[Run dashboard with busy workers and a check map](https://consolemonster.dev/live/)**: `RunDashboard` hosts assessment runs. Items finish as Error, Investigate or NotRun as well (`RunSnapshot.Errors`, `Investigate`, `NotRun`, counted as done), `RunItem.Severity` carries the item's band, `Workers` shows "3 of 4 workers busy" with idle slots, and `ShowMap` draws a category × target map coloured by the worst outcome, with the targets above their columns and each category's progress in its row label (in place of the group rows); a suffix the targets share (`.corp.example`) moves to the map's title, and a map without room for one row of cells is left out. When even numbered columns do not fit, the map shows those that do and the key ends with "+N more", and a grid counts the categories it leaves out as "+N more rows". Counts leave out outcomes that have not happened (passed always shows) and read in the singular for one ("1 warning"); the "Up next" and "Problems so far" titles count every item, so no "+ N more" line repeats the count; and when the height allows, a blank row separates the parts. `Section(title, widget, priority)` and `Section(title, snapshot => widget, priority)` add the host's own parts, such as a score so far; the dashboard fits them into its height with its own parts by priority and shrinks, then drops, the lowest first. `CellMap.Cell(row, column, state)` builds a named grid and `CellMap.ShowColumnLabels` heads its columns (numbered with a key when the names do not fit), and `Distribution.WorstFirst` with `Add(label, count, state, detail)` ranks buckets worst first with a note.
- **[Error, Investigate and NotRun outcomes](https://consolemonster.dev/docs/large-runs/)**: `StatusKind` adds `Error` (a check that threw or timed out, which is not a failure), `Investigate` (needs a human look) and `NotRun` (deliberately not executed), with their own symbols on every glyph tier (`‼ ? Ø`, ASCII `E ? /`, words `[ERROR]` `[REVIEW]` `[NOTRUN]`), translated badge words and existing theme roles (Gap, Warn, Muted), so themes and theme files need no change. Status lists, lanes, cell maps, matrices, calendars and phases show and count them. `StatusKinds.TryParse` reads every status by its own name (`Error`, `Investigate`, `NotRun`) and also `errored` and `not run`, so a status sent by name through a live update keeps its meaning.
- **[A heartbeat for long CI runs](https://consolemonster.dev/docs/ci-integration/)**: `ProgressHeartbeat` writes a progress line for CI logs and redirected output every N items or every interval (30 seconds by default): `Tests: 120/450 (26%) · 3 failed · 00:01:12`. In Azure Pipelines it also moves the task progress through `ContinuousIntegration.ReportProgress` (`##vso[task.setprogress]`); GitHub Actions and GitLab have no progress command. `Invoke-ConsolePester` writes it in stream output, and `-ExportHtml` now ends the summary with the report path.
- **[Code frames for slides, with help and indentation guides](https://consolemonster.dev/docs/talks-and-demos/)**: Code frames keep PowerShell functions and top-level blocks together when paging, with blank-line and indentation breaks for other languages. Short excerpts scale to their content on slides. Use `-IndentationGuides` for themed guides and `-FunctionName -IncludeHelp` to include attached comment-based help. SVG exports preserve the selected source and its line range for `Import-ConsoleCodeFrame`. Use `-NoCodeSource` to omit it.
- **[Toolchain, cloud and battery prompt segments](https://consolemonster.dev/docs/prompt/#optional-segments)**: Optional shell segments show project toolchains, cloud context and battery charge. They refresh asynchronously and prefer local configuration files.
- Test runs carry assessment results. `TestRecord` adds `Group`, `Severity`, `ReasonCode` and `Reason`, and `TestRecord.ParseStatus` reads Error, Errored, Timeout, Investigate, NotRun and NotExecuted. `TestRunSummary` counts by group once records name one (`GroupLabel` names the column), adds Error, Investigate, Not run and worst-severity columns when the run has them, colours each count by its status (zeros muted), lists skip and not-run reasons by count and the results to investigate after the failures, and ends with `ReportPath` as a link where the terminal supports links. The time column is now headed Test time, because it sums the test durations; the closing line keeps the run's clock. Live file lanes count errors, results to investigate and not-run tests in their own columns (`Lane.Errors`, `Investigate`, `NotRun`), and a file whose tests were all not run keeps its own row instead of folding into the skipped line. The Markdown export and CI job summary carry the same columns, reasons and link. `TestRunSnapshot` exposes `Errors`, `Investigate`, `Groups`, `Reasons` and `WorstSeverity`.
- `Terminal.UseScreenOwner(owner)` declares that another component draws the console screen. Until the scope ends, console output from every thread uses stream mode, so live views, progress and prompts write append-only lines instead of drawing over the owner's frames. `Terminal.ScreenOwner` names the owner.
- Inline prompts and forms write each frame as one synchronized update (DEC mode 2026), as live views already did, so a redraw on each key no longer flickers in terminals that support it.
- Shares never hide a part: a part above zero but under 1% reads "<1%" and one short of the whole reads ">99%", in stacked bar legends and `NumberFormat.Percent`.
- Overflow footers give PowerShell advice ("pipe to Format-Table for every row", "pipe to Format-List for every property", `$ConsoleViewLengthPreference`) only in PowerShell, where the module or `HostOutput` is loaded; other hosts show the count alone ("+169 more").
- `Terminal.WriteError`, `Terminal.WriteErrorMarkupLine` and `Terminal.ErrorTarget` write to standard error with the same capability decisions: redirected standard error is plain. `TerminalProfile.WithRedirectedOutput()` and `WithPlainOutput()` give a host the redirected or plain version of a profile instead of building one by hand, so its status markers match the library's own redirected (`▲`) or plain (`[WARN]`) output.
- Command-line help groups options under headings (`HelpParameter.Group`), shows optional values as `--report [path]` (`ValueOptional`), takes a literal `Syntax`, and starts each usage line with `CommandLineHelp.Program`.
- `StatusList.Child(parentKey, label, status, detail)` nests detail rows under a row (`StatusItem.Children`).
- `SecretPrompt.ShowSecure` and `Prompt.SecureSecret` return the answer as a read-only `SecureString`; `Show` still returns the string.

#### Fixed
- A calendar day marked Unknown or None threw on the ASCII tier; it now shows the status marker.
- Redirected output without `COLUMNS` cut or wrapped status lists, text and facts at the 80-column layout default, which broke log lines. Line widgets now print whole when the width is unknown (`TerminalProfile.IsWidthKnown`); tables, panels and charts still lay out at the default.

### 3.0.2 - 2026-11-30

#### What's new
- `Read-ConsoleSelect -NoSummary` hides the confirmation line after a successful single or multiple selection and still returns the selected objects. Cancellation feedback stays visible. With `-Multiple` the default title is **Choose items**; single selection keeps **Choose one**.

#### Fixed
- `Format-Table -AutoSize` measures the displayed values against the terminal width when ConsoleMonster formatting is enabled, instead of truncating them to the declared widths.
- The module and the nine NuGet packages share one `3.0.X` version line, and the release resolves the next patch for all of them together.

### 3.0.1 - 2026-11-22

#### Fixed
- When Pester returns no run result, the terminal summary, the CI job summary and the exported dashboard show **Pester run incomplete (no result)** instead of a passing run.
- Command help describes the shape each parameter expects, the keys interactive views accept and what each command returns to the pipeline.

### 3.0.0 - 2026-11-19

#### Breaking changes
ConsoleMonster now follows the authoring convention shared with ChartForgeX, CanopyX and HtmlForgeX, generated by `PowerForge.Generators`. Object initializers and property access are unchanged; fluent chains change names. [Migrating to 3.0](Docs/Migrating-to-3.0.md) lists every rename.
- Children are named by their noun: `AddColumn`/`AddRow`/`AddValues` become `Column`/`Row`/`Values`, `AddXs(items)` becomes `Xs(items)` (an `IEnumerable<T>`), and model `SetX` methods become `X`.
- Callbacks declare a verb instead of going through `Configure(...)`: `Validate`, `ShowWhen`, `PreviewBy`, `ChoicesBy`, `WhenChanged`, `Run`, `WriteTo`.
- Output uses `Save(path)`, `Save(path, format)`, `Save(stream, format)`, `Render(format)` and `ToSvg`/`ToHtml`/`ToText`/`ToMarkdown` instead of `Export*`; `ExportFormat` is `OutputFormat` and names the add-on formats too.
- `ThemePreference` is split into the shared `ThemeMode` (Auto, Light, Dark) and `ThemePalette` (Default, HighContrast, ColorBlind, Terminal). `CONSOLEMONSTER_THEME` values are unchanged.
- Paint-only tones take the shared `Tone`, and `StatusKind`/`Severity` map to it with `ToTone()`. `GlyphIcon` becomes the `Icons` catalog of icon keys; `MenuItem.Icon` is the key and free text moves to `MenuItem.Mark` (`-Mark` in PowerShell; `-IconName` stays as an alias of `-Icon` until 4.0).
- `Ui.Panel("Build", p => ...)` and the other titled factories take a title and an optional configuration.

### 2.4.2 - 2026-11-17

#### What's new
- `Get-ChildItem` names take the colour of their kind in the table and the recursive tree, on Windows as well as Unix: folders, links, executables, scripts and source code, archives and packages, images and media, and muted hidden and generated files (`.log`, `.tmp`, `.bak`). The colours come from the theme, so they follow light and dark terminals, the colour depth and `NO_COLOR`, and need no special font. Terminals that support links make each name a link to the file.
- Everyday PowerShell output adds views for `Get-ChildItem Env:` (path lists one folder per line, missing folders muted), `Get-EventLog`, `Win32_LogicalDisk` and `Win32_OperatingSystem`, `Get-HotFix`, `Get-WindowsOptionalFeature`, `Get-NetFirewallRule`, `Invoke-WebRequest` and `Get-FileHash`, with summary lines for events, drives, updates, features and firewall rules.

### 2.4.1 - 2026-11-13

#### What's new
- Text construction is literal in all three API styles: `new TextBlock(text)` matches `Ui.Text(text)` and `New-ConsoleText`. Use `TextBlock.FromMarkup` or `Ui.Markup` for markup. Typed chart and progress factories remove casts, and content builders compose images and parsed Markdown through their owning packages.
- PowerShell parameter names align with C# while retaining the familiar `Depth`, `Message`, `Exclude` and `Descending` conventions. `Show-ConsoleSetting` joins the singular setting commands. `PrintFinalState` defaults to true for both progress and dashboards; `AutoPlay` defaults to true for replay. Help includes scalar defaults, concise synopses and runnable examples.
- Everyday PowerShell output adds views and summary lines for Windows volumes, disks, TCP connections, scheduled tasks and local users. Installed PowerShell resources and modules show their version, repository, author and available publication date, with repository counts for longer listings.
- `Use-ConsoleGroup`, `Write-ConsoleAnnotation` and `Add-ConsoleJobSummary` make GitHub Actions, Azure Pipelines and GitLab CI logs native to their provider. C# uses `ContinuousIntegration.Group`, `Annotate` and `AddSummary`; `CONSOLEMONSTER_CI` or `UseProvider` forces a provider or turns commands off. Runs fold by step, Pester annotates failures and adds a Markdown results summary, and the Errors formatting feature annotates script positions. Automatic annotations stop at ten per run/output pipeline with one overflow count; ordinary terminals keep headings, status lines and Markdown output. Annotation paths are relative to the provider workspace, and terminal source labels show the path and line once, relative to the current directory.
- `New-ConsoleFacts`, `Ui.Facts()` and public `ViewFacts` share report facts with default-view summaries: bold counts, semantic colours, muted neutral facts and separators that follow the glyph tier.
- Quota bars (`BarChart` with `Maximum`), progress and score gauges use Line bars with a Subtle track; comparisons use Block without a track. A whole of 100 shows a percentage once. Healthy composition shares are neutral, and stacked bars show their total on the right.
- Warning markers use `▲` on Full and Basic (`!` on ASCII). Labels, values and headings follow one hierarchy; labelled sparklines show their axis and peak. Numeric text columns align right by default. Dashboard sections fill spare live height while printed reports and app layouts retain their natural sizing.
- Gallery reports use the shared facts and bar rules, with static cell/style references in Dark, Light and ColorBlindSafe and a PNG contact-sheet command for review.
- Critical and Fatal log entries use the `CRIT` label and Critical style across Microsoft.Extensions.Logging, Serilog, NLog and live log regions, keeping the message as written.
- Native Serilog and NLog output: `ConsoleMonster.Extensions.Serilog` adds `WriteTo.ConsoleMonster`, and `ConsoleMonster.Extensions.NLog` adds `ConsoleMonsterTarget` for code and XML configuration. Both keep native structured events, highlight template values, show unused properties as muted fields and render exceptions through `ExceptionView`. Entries print above a live view or post to its configured log region; redirected output stays plain and append-only. Neither package requires `Microsoft.Extensions.Logging`.
- `Theme.Schemes` ships ten named palettes with upstream provenance and licence notices. `Set-ConsoleTheme Dracula` keeps the faithful colours; `-Accessible` selects the checked variant and saves as `Dracula · accessible`. Solarized, Gruvbox, Catppuccin and Tokyo Night pick light or dark for the detected background, while explicit variant names stay fixed. Version 3 files accept a catalogue name in `BaseScheme`. `Show-ConsoleSetting` groups the Theme list into Built in, Follow my terminal, Schemes and Your files, and draws each preview on that theme's own background, so a light scheme no longer sits on a dark terminal. The [colour scheme gallery](https://consolemonster.dev/docs/colour-schemes/) shows every scheme faithful and accessible with the checker's verdict.
- `HostOutput` in `ConsoleMonster.PowerShell.Display` is public: compiled cmdlets in other modules write widgets and markup with `HostOutput.Write` and `HostOutput.WriteMarkup` through the same routes as ConsoleMonster's own commands (local console, transcript, ISE, jobs, remoting, redirected output), without importing the ConsoleMonster module. `HostOutput.Run` runs a cmdlet's own `WriteWarning`, `WriteVerbose` or `ShouldContinue` clear of a running live area, and `HostOutput.CanRenderLive` says whether a live view can draw. The module now uses this shared class instead of its own copy.
- `LiveSession.WriteOutside(action)` writes output the session does not draw, such as a host warning or a prompt waiting for an answer: the inline area is cleared (full screen leaves the alternate screen), the action runs synchronously, and the area starts again below its output. No frame is drawn while the action waits.
- The `Phases` step ledger (`StepCounter`) lists each step's items under it, spins running steps and shows their latest detail with a ticking elapsed time. When it is taller than its space, finished groups fold into their row (`149/149 · 40s`), running steps stay visible (pinned under `+N earlier` when they are above the window), and the window around the furthest started step only moves forward. The final printed ledger lists every item.
- Ledger stages nest: `Phases.SetSubItem` (or an `item` event keyed phase, item and sub-item) lists packages under the stage that runs them, and a finished stage folds into one `done/total · time` row in a short area. `Phases.Insert` and the live `insert` operation put a step planned after the run started at its place. Items have their own clock: a running item shows its elapsed time after its detail and a finished one keeps the time it took; a finishing `state` or `item` event can give that time as Value.
- `LogRegion.FitToEntries` makes a log take only the rows its newest entries need, up to `PreferredHeight`, and none while it is empty, so a message area under inline progress appears and grows with its messages.
- `MarkdownConsole` reads GitHub READMEs: `> [!NOTE]`, `[!TIP]`, `[!IMPORTANT]`, `[!WARNING]` and `[!CAUTION]` alerts render with their title and a bar in the alert's colour, task items show `✓`/`○` (`[x]`/`[ ]` on ASCII) with checked items in the pass colour, and YAML front matter is no longer printed as a rule and heading. Markdown and frame exports show the same text.

#### Fixed
- I've made frame exports use registered module views, with their input and output budgets and automatic fallback when a selector, builder or renderer fails.
- With `Enable-ConsoleFormatting` in the profile, `pwsh -Command` and `powershell.exe -Command` returned exit code 0 after a failing script or native command, because the `Out-Default` shim reset `$?` after the command finished. The shim now hands the command's status back, so the exit code (and `$?` at an interactive prompt) matches a session without ConsoleMonster ([#155](https://github.com/EvotecIT/ConsoleMonster/issues/155)).
- Re-adding an existing `Phases` step (the live `add` operation) changed it back to pending; it now changes only the label, so a running step can be retitled.
- `Rows` measured a fraction row before the auto rows after it, so under a height limit a long step list took all the height and the rows below it got none. Fraction rows are now measured after the fixed and auto rows, as documented.
- The step ledger separated details from times with ` · ` on every glyph tier; the ASCII tier now uses ` - `, like its other separators.
- Capability detection no longer leaves VT processing on for the shell after the process ends: the console mode found before detection is restored at process exit.
- Buffers have limits: `LiveSessionOptions.MaxQueuedEvents` (1,000,000 by default) rejects and counts updates while the render thread is far behind, an unfinished captured line is written once it reaches 65,536 characters, log entries keep at most 16,384 characters, and dashboard runspaces release stream records once they reach the log.
- The Spectre.Console guide said `:emoji:` shortcodes are not supported; `Markup.Shortcodes = true` expands them.
- Timed-out Windows recordings cancel a stuck output-pipe read before closing its handle, so cleanup can finalize the recording and report the session timeout. Queued output still drains before the reader finishes.
- Theme checking and verdicts use only the cached terminal palette, without starting OSC probes. Invalid `BaseTheme` errors include `Terminal` among the accepted presets.
- Light Unix terminals got the dark palette for tables, lists and charts because the background was only queried before keyboard input. With the automatic theme, output now asks an interactive terminal once (OSC 11 fenced by a device-attributes request, at most 250 ms), never when output is redirected, in CI, with colour off, with `COLORFGBG` or a chosen theme, or while keys are waiting. Keys typed during the query go back to the terminal for the shell; Linux kernels that refuse that (`dev.tty.legacy_tiocsti=0`) skip the query, and the answer from a later keyboard prompt is reused.
- Kitty and Ghostty were detected as `Xterm` without clickable links. `TerminalKind` adds `Kitty`, `Ghostty` and `AppleTerminal`; Kitty and Ghostty get OSC 8 links, except in a tmux, screen or Zellij pane they started; Terminal.app keeps the text fallback.
- An inline dashboard's final frame kept the `ctrl+c stop` hint, and one stopped with Ctrl+C looked unfinished. The frame left in the scrollback drops key hints, and a cancelled session's dashboard header says `stopped`.
- `Show-Console -View Tree` showed `Name TableCell` for files and folders on macOS and Linux; the tree now shows the name.
- The `New-ConsoleCollapsible`, `New-ConsoleAccordion` and `New-ConsoleDataGrid` help examples and the `Show-ConsoleMenu` error suggestion use `Get-Process` instead of the Windows-only `Get-Service`.
- Words log markers omit the repeated level word. Adjacent identical composition fills have a one-cell gap, legends fit each column's labels, and cut flow edges show their failure indicator once.
- Words markers no longer overwrite lane labels or adjacent calendar dates, and status cells omit a repeated status word. Running and Pending retain their own meanings in inferred status columns.
- Comparison distributions keep block fills without tracks. Composition bars retain problem colours, and bars and legend swatches omit text decorations. Full Line bars keep the existing half-cell cap and rounding; ASCII keeps its previous fill calculation.

### 2.4.0 - 2026-11-09

#### What's new
- `ConsoleImage.FromStream(stream, name)` and `Show-ConsoleImage` / `New-ConsoleImage -Bytes $stream` read an encoded image from the current position without closing the stream. Non-seekable streams are supported, with the decoder's 64 MiB encoded-input limit.
- `TerminalScheme` and `Theme.FromScheme` derive themes from terminal palettes. Faithful roles retain their hue when choosing contrast-aware palette candidates, and Gap uses muted text; accessible variants preserve at least half the source chroma when adjusting OKLCH lightness, using same-family palette alternatives where needed. Adjusted tokens are listed by `Test-ConsoleTheme`. Version 3 files retain embedded schemes and accessible variants; versions 1 and 2 still load.
- `Set-ConsoleTheme Terminal` and the settings picker follow the terminal's palette indexes at every colour depth. A guarded OSC 4/10/11 startup probe exposes `Terminal.Palette`; checks and exports use measured colours when available, with export fallbacks recorded in capability decisions. `Auto` is unchanged.
- `Import-ConsoleTheme` imports Windows Terminal JSON, iTerm2 XML plists and flat base16 YAML into version 3 themes, reports the checker verdict and keeps schemes even when checks fail. `Set-ConsoleTheme -Path ... -Accessible -Save` keeps an accessible scheme choice across sessions without rewriting its file.
- `AttentionTally` counts findings as rows stream by and keeps a total and the first few names per reason, so the summary that closes a long stream can be a full dashboard frame without holding every row. `frame.Attention(tally)` adds them; a reason with more findings than samples shows as one counted `AttentionGroup`: the total, a few names and "+N more". `AttentionList.Groups` takes such groups directly.
- `Test-ConsoleTheme` and C# `ThemeCheck.Run` report text contrast, status separation in normal and simulated colour vision, non-colour markers and Critical's fill. A verdict-first summary shows problems and unknowns, with every measurement available through `-Detailed` or `Results`. The settings preview shows the verdict; `-Strict` stops CI on failures. Palette-dependent contrast and colour-vision measurements report Unknown. Marker results and proven fill failures still appear.
- `ConvertTo-ConsoleView` drafts a ready-to-paste view from the first 50 sample objects: up to six nonempty columns with the name first, plain property names, compact named presenter columns and a default count/status summary. It reuses default-table presenters, with status words, byte bars and recent relative dates. Long registrations use splats. `-AsDataFile` writes data-only columns in a `.consoleviews.psd1` document, and `-Register` installs the columns and summary in the current session.
- `Set-ConsoleSetting Density Compact` tightens default table, panel, list and layout tile spacing; `Comfortable` remains the default. Unframed children keep at least one cell of default separation; framed tiles may touch. Explicit padding, gaps and column gaps stay as authored. Themes can set `Style.Density` in version 2 files, `CONSOLEMONSTER_DENSITY` overrides it, and the settings preview and current-theme exports follow the choice. C# uses `ThemeAppearance(ThemeDensity.Compact)` and `TerminalProfile.WithDensity`.
- `New-ConsoleDashboardFrame` builds a dashboard frame from records: facts and states on the title line, meters (composition, ratio, count, fact or missing, chosen by the fields given), a needs-attention list, summary and detail sections, a legend and footer counts. C# gets `Ui.DashboardFrame()` with fluent builders (`Fact`, `State`, `Meter`, `Attention`, `AttentionOf`, `Section`, `Legend`, `FooterCount`, `FooterHint`). Modules that own summary objects still declare frames in C# and register them as default displays.
- `Invoke-ConsoleHeadless` runs a script, usually an app, on a headless terminal with scripted keys, text and mouse input, and returns the final screen's text and cells, every distinct screen and the script's output, so Pester tests can assert on what the user would see.
- Inside `Show-ConsoleApp` content, `New-ConsoleLogRegion` makes a retained, scrollable log with the find bar (`/` or Ctrl+F, Enter, `n` and `N`), the `LogViewport` C# apps use; `Ui.LogViewport()` covers fluent C#.
- `Watch-ConsoleLog` has the same find bar: `/` or Ctrl+F searches the history, `n` and `N` move between matches, and `q` is typing while the bar is open.
- A new gallery demo, `server-estate`, in PowerShell, C# and C# fluent, and as `dotnet new consolemonster --demo server-estate`. The `log-tail` demo now searches its run after the live part.
- `ColorBlindSafeLight` is a colour-blind-safe theme for light backgrounds: blue pass, dark gold warning and underlined magenta fail. `Set-ConsoleTheme ColorBlindSafe` and `CONSOLEMONSTER_THEME=colorblind` pick the light or dark variant from the detected background; `ColorBlindSafeLight`/`ColorBlindSafeDark` and `colorblind-light`/`colorblind-dark` choose one (`ThemePreference.ColorBlindLight` and `ColorBlindDark` in C#).
- `Enable-ConsoleFormatting -ProfileSnippet` includes the `Set-ConsoleTheme` line for a theme chosen in the session.
- Settings that follow you into every session. `Set-ConsoleSetting Theme ColorBlindSafe -Save` (or `Set-ConsoleTheme ... -Save`) writes the theme, colour, glyphs, motion, mouse, accessibility, hyperlinks, language or culture to `settings.json` in `%APPDATA%\ConsoleMonster` or `~/.config/ConsoleMonster`, which every PowerShell session and every program built on ConsoleMonster reads, so no profile lines are needed. `Get-ConsoleSetting` lists each value with where it came from, and `Reset-ConsoleSetting` removes it. A setting for this session beats a `CONSOLEMONSTER_*` variable, which beats the file, which beats detection; `CONSOLEMONSTER_SETTINGS` names another file or `none`. Entries that cannot be used are ignored with a warning. In C#, `ConsoleSettings.Current`, `Set`, `Reset` and `FilePath` (null to keep a program's output fixed).
- `Show-ConsoleSettings` chooses those settings with a live preview: each setting is a dropdown, and a table, statuses, progress, a chart and an error redraw as the highlight moves, so themes and glyph sets can be compared before choosing. Save keeps them, Use now applies them to this session, and Escape changes nothing. A setting an environment variable sets is shown locked with the variable's name.
- `Enable-ConsoleFormatting -Save` keeps the chosen features; afterwards `Enable-ConsoleFormatting` on its own uses them.
- A default view can cover a family of result types. Set `IncludeDerivedTypes` on a registration with a `RuntimeType`, and objects whose type derives from it use that view, so a pipeline that mixes subclasses (one per finding kind, say) renders as one batch instead of one per type. A registration for the exact derived type still wins.
- Themes have a style as well as colours. A version 2 theme file can add `"Style": { "Border": ..., "StatusMarkers": ..., "Background": ... }`: the frame for panels, tables and inputs that use the default frame, `Symbols` (✓ ✗ ▴) or `Words` (`[OK]` `[FAIL]` `[WARN]`, easier for screen readers and small symbols) for statuses, and the background the theme is made for. The new Border and StatusMarkers settings (`CONSOLEMONSTER_BORDER`, `CONSOLEMONSTER_STATUS_MARKERS`) keep your own style whatever the theme, and the settings picker previews them. A widget that names its own frame keeps it. In C#, `Theme.Appearance`, `Theme.WithAppearance`, `ThemeAppearance`, and `TerminalProfile.WithBorder` and `WithStatusMarkers`.
- Exports follow the theme you chose: `ExportTheme.Current` (`-Theme Current`) draws with the theme in use on the background it is made for, and `Export-ConsoleFrame` uses it when a theme was chosen and `-Theme` is not given. `-Theme Auto` still gives the dark and the light rendering.
- Default views sum themselves up. A line under the view on the console gives the facts worth knowing: folders, files, their size and the largest file for `Get-ChildItem`; the process count, their memory and the biggest process for `Get-Process`; running and stopped services and automatic services that are not running; events by level, the time they cover and a sparkline of when they happened for `Get-WinEvent`; replies, loss and latency with its shape per destination for `Test-Connection`; commands, failures, the time they took and the slowest for `Get-History`; expired and expiring certificates; matches and files for `Select-String`; and jobs by state. Small results get no line, and `Show-ConsoleTable` and captured output never show it.
- `Get-ChildItem -Recurse` is one tree instead of a table per folder: folders first, each with the size of the files listed under it, then files with their size and last write time. Folders that were not listed themselves (`-File`) still hold their files, and a narrow terminal drops the date column. A single folder keeps its table, and so does a listing of more than 5,000 entries, without folder totals.
- `Register-ConsoleView -Summary` gives your own types that line: the script gets the objects shown together and returns facts, strings or hashtables with `Value`, `Label`, `Caption`, `Presenter`, `Role` and `NewLine`. A summary that fails leaves the view as it was.
- `Get-Job` and `Get-PSDrive` get everyday views: jobs with their state, when they started, how long they ran with a bar, unreceived output and the command; drives with used and free space and a usage bar that turns to a warning at 80% and a failure at 95%.
- Process memory and history durations draw a data bar against the largest in the list, and services show their start type, marked when an automatic service is not running. The `BytesBar` and `DurationBar` presenters do the same for any column.

- `Matrix.Overflow = MatrixOverflow.Dense` keeps a large matrix visual instead of switching to the attention list. Each column becomes one cell under its band: 104 domain controllers grouped by site fit on one line per check. When the width is too small for that, each band gets one cell showing its worst status, and the list comes only after that. Healthy cells are a solid ■ and queued ones a faint ·, while failures, warnings and running cells keep their own symbols, so problems stand out without colour. ASCII output keeps the status symbols.
- `Responsive` shows a different layout by the width it is actually given, not the terminal width: `new Responsive(narrow).When(100, wide)`. All layouts stay children, so live updates reach the hidden ones.
- `Steady` keeps a live region at the largest size it has needed, so a table that loses rows when workers finish no longer moves everything below it. `MinHeight` reserves the rows from the first frame, and `Reset()` releases them. The size is held for the width it was rendered at, so a resize starts fresh instead of keeping a narrow, wrapped height. Keep the same `Steady` instance across frames.

#### Fixed
- An invalid `CONSOLEMONSTER_DENSITY` value is ignored and reported in settings problems, so it no longer stops the settings picker or hides a saved Density preference.
- A failing or warning diagram link is coloured along its whole length, and a failing node's box in its status, instead of only marking the label with a symbol.
- A matrix inside a `DashboardFrame` section no longer collapses to "0 non-healthy cells" when everything is healthy. The frame gave the section its measured width and the matrix switched to its list at that width; a matrix now reports the width it needs to keep the layout it measured, at every width.
- `ColorBlindSafe` keeps fail and warning apart under deuteranopia and protanopia: fail is now an underlined rose instead of orange, which looked like the yellow warning. Critical, low and gap tokens no longer fall back to red-green Dark colours.
### 2.3.0 - 2026-11-06

Everyday PowerShell covers more of what people type, diagrams read Mermaid, and the mouse can be scripted and shown. `Compare-Object`, `Select-String`, `Get-Acl`, certificates, `Group-Object`, `Measure-Object` and durations get readable views with `Enable-ConsoleFormatting`; Mermaid files and fences draw as diagrams; standalone prompts and grids get the right-click menu; and recordings can drive and show pointer gestures.

#### What's new
- `Compare-Object` results that reach the console use the `Compare-ConsoleObject` comparison view with `Enable-ConsoleFormatting`: the counts, then the removed (`<=`), added (`=>`) and equal (`==`) items, and with `-Property` the first property names each item. Only the display changes: the objects keep `SideIndicator`, and assignments, `Out-File`, pipelines, jobs, remoting and transcripts stay native. It is a built-in view of the default `Output` feature, so `-NoBuiltIn` keeps PowerShell's table. (#120)
- Six more everyday views in the default `Output` feature: `Select-String` (one table per file with line numbers, the match highlighted and `-Context` lines dimmed), `Get-Acl` on Windows (owner, then one row per rule with allow or deny, the rights in words, what the rule applies to, and inherited or explicit), certificates (`Expired`, `Expiring` within 30 days or `Valid`, with subject, issuer, expiry, days left and thumbprint), `Group-Object` (counts with a bar), `Measure-Object` (only the statistics asked for) and `TimeSpan` from `Measure-Command` and `New-TimeSpan` (a readable duration beside the exact value). Objects are unchanged and redirected output stays native. (#122)
- Mermaid diagrams draw in the terminal. `Show-ConsoleDiagram -Path` and `Diagram.Load` read Mermaid `.mmd` files and Markdown files with a ```` ```mermaid ```` fence, and `Show-Console -View Markdown` and `MarkdownConsole` draw Mermaid fences as diagrams when ConsoleMonster.Graphics is registered (the PowerShell module bundles it); without it they stay code. Flowcharts, class, state, ER, architecture, mindmap, C4 and requirement diagrams draw; other Mermaid types stay code in Markdown and are named in the file error. ConsoleMonster.Graphics adds ChartForgeX.Markup.Mermaid 3.4.0. (#119)
- `Show-ConsoleGrid`, prompts, menus and the other standalone views open the context menu: a right click, the Menu key or Shift+F10 lists the keys that work there, including ones the footer has no room for, and choosing one presses its key. (#118)
- Scripted input takes the mouse: `click:12,5`, `rclick:12,5`, `dclick:12,5`, `move:12,5`, `wheel:12,5,-3` and `drag:12,5,30,5` at zero-based cells, beside key names and typed text. Tests, the headless terminal, the debug socket and recordings can drive the pointer the way they drive keys. (#118)
- The recording player shows input captions: player data can carry `inputs` (the time, a label such as `↓ ×8` or `Right-click`, and optionally the cell and kind of a pointer gesture). The player draws a pointer with a click ring on that cell and a caption in the corner, outside the screen's text. (#118)
- A new gallery showcase, `incident-workbench`, in PowerShell, C# and C# fluent: latency samples linked to their chart, a resizable split, wheel zoom, legend toggles, a runbook with an outline, folding sections and toggles, and the right-click context menu, all driven by the mouse. `dotnet new consolemonster --demo incident-workbench` starts a project from it. (#118)

#### Fixed
- A pointer gesture in a recording that skips delays lands where the previous input left the controls: a click after a splitter drag hits a chart's legend where it is drawn, not where it was. (#118)

### 2.2.1 - 2026-11-06

#### Fixed
- The PowerShell Gallery package preserves the Authenticode signature on `ConsoleMonster.format.ps1xml`, including its script blocks. This fixes unsigned format-data errors under `AllSigned`.

### 2.2.0 - 2026-11-05

Apps and documents are easier to move around in. The mouse works wherever the keyboard does, long content folds, panes resize, logs and documents have find, Markdown and command help open in a document viewer, and charts can be explored and linked to tables.

#### What's new
- The mouse works wherever the keyboard does, and every pointer action has a key in the footer or the context menu. Clicking a footer hint presses its key, header breadcrumbs go back, scroll bars click and drag, toggles flip, text inputs place the caret and select by dragging, double-click opens a row in `DataGrid`, `TreeSelect` and list `Select`, and `DataGrid` headers sort. Right-click, the Menu key or Shift+F10 open a context menu of the keys that work at that moment. Prompts, menus, the command palette, forms, `Show-ConsoleGrid`, the object explorer and the pager take the mouse too, and diagram nodes and use-case steps respond to clicks. `InteractiveOptions.Mouse` and `CONSOLEMONSTER_NOMOUSE=1` turn it off everywhere; `Show-ConsoleApp -NoMouse` still turns it off for one app. Recording, export, CI and redirected output are unchanged. (#106)
- `Collapsible` sections (`New-ConsoleCollapsible`) have a focusable header and a collapsed summary, and hidden inputs leave focus traversal. `Accordion` (`New-ConsoleAccordion -Content`) keeps one section open, with `+` to expand all and `-` to collapse all. (#107)
- `Splitter` (`New-ConsoleSplitter`) shows two panes side by side or stacked, with a draggable divider and Ctrl+Shift+arrows when the focused input leaves those keys free. `-Fill` takes the remaining height, a vertical splitter measures its content, and a splitter with a `Key` stores its ratio in app state, so the ratio survives a binding that rebuilds the layout. (#107)
- A find bar in `LogViewport`, `TextArea` and the document pager: `/` or Ctrl+F opens it, matches are highlighted and counted, and Enter and Shift+Enter move between them. In logs and the pager `n` and `N` keep working after the bar closes. A capital letter in the query makes the search case-sensitive. (#107)
- Markdown with headings and command help open in a document viewer: an outline beside the text that follows the reading position, the current section's path pinned above it, headings that fold, find that opens folded sections, links with back and forward history, and Ctrl+K to go to a section or parameter. Help gets a header card with module, version and `-WhatIf` badges, tabs for Overview, Parameters, Examples and Related, and related commands that open their own help. `Show-ConsoleHelp` and `help` with `Enable-ConsoleFormatting -Include Help` use it on interactive terminals; `Show-ConsoleHelp -NoPager` prints instead. Redirected and non-interactive output is unchanged. (#108)
- `Outline` (`New-ConsoleOutline -Items`), `Breadcrumb` (`New-ConsoleBreadcrumb -Segments`, or `-Ancestors` to follow an outline's current entry) and `NavigationHistory<T>` are reusable app parts. An outline entry can open and focus a control such as a collapsible section, and the document viewer is built from them. (#108)
- `Tabs` underline the active label above a rule, take focus on their strip (←/→ and the number keys switch tabs there), list their keys in the footer and scroll their labels on narrow terminals. A keyed tab strip (`New-ConsoleTabs -Key`, `new Tabs("key")` in C#) keeps the active tab's title in app state, and `-OnChange` runs when it changes. C# adds tabs with `Tabs.Add(TabOptions)` or the fluent `.Tab(title, c => …)`. (#108)
- `ChartView` (`New-ConsoleChartView`) is a chart you can explore inside an app: a crosshair that reads every series at the point, also in the footer; legend entries and number keys that hide or show a series; zoom and pan with +/-, the wheel, Shift+Left/Right and drag; and point labels with `-PointLabels`. It explores any chart through the public `ChartPlot` contract, and ChartForgeX line charts explore through `ToChartPlot()` in ConsoleMonster.Graphics with ChartForgeX's prepared X zoom levels. (#109)
- Linked selection: controls that implement `ILinkedSelection` share their selection through a `LinkKey` in app state. `DataGrid`, `ChartView`, `Select` and `MultiSelect` do, with `-LinkKey` on `New-ConsoleDataGrid`, `New-ConsoleChartView` and `New-ConsoleSelect`, so selecting a point selects its row and the other way round. `New-ConsoleDataGrid` lists ordinary objects with `-InputObject` and `-Property`. (#109)
- New gallery demos in PowerShell, C# and C# fluent: `chart-table`, `help-sections` and `settings-tabs`. `dotnet new consolemonster --demo chart-table|help-sections|settings-tabs` starts a project from them.

#### Changed
- `DataGrid.SelectedIndex` is the focused row's position, the name `Tabs`, `Outline` and `ChartView` use too. `DataGrid.Cursor` still works and is marked obsolete.
- ConsoleMonster.Graphics uses ChartForgeX and ChartForgeX.Markup 3.4.0 (from 3.3.1).

#### Fixed
- Double-clicking a row in `Show-ConsoleGrid` opens its details.
- A splitter inside a binding keeps dragging after the binding redraws.
- The find bar's match count is no longer clipped.
- `Show-ConsoleObject` prints a static view when output is redirected or runs under CI.
- Fluent-style projects from `dotnet new consolemonster` build.
- Examples that read input print a clear message when input is redirected, instead of failing.

### 2.1.3 - 2026-11-04

Apps get screens, scoped key bindings and an overlay layer, and can be tested and driven without a terminal. Images draw inline, summary commands get dashboard frames, and diagrams arrive in the core with routed topology rendering in Graphics.

#### Public API (breaking changes)
I consolidated the pre-launch API: commands and builders that did the same job became one, leaving 89 exported cmdlets, and Commander and file operations moved to `ConsoleMonster.CLI`, outside the module and the library packages. (#91)

- Constructors return reusable widgets; `Show-Console` and `Show-ConsoleTable` display them. Records use `Show-Console -View List`, static inspectors use `Show-Console -View Tree`, and explicit hierarchies use `New-ConsoleTree`. `Show-ConsoleObject` is a rich interactive explorer.
- `New-ConsoleTable` owns table configuration through `-Property`. Charts and rules are built with `New-ConsoleChart` and `New-ConsoleRule`, then displayed with `Show-Console`. `Export-ConsoleFrame` accepts objects or widgets and returns text when no path is supplied.
- Live addresses use `WidgetId`, stored identities use `Key`, visible item text uses `Label`, and view headings use `Title`. Semantic styling uses `Role`, literal colors use `Color`/`BackgroundColor`, and text decoration uses `Decoration`.
- Item collections, tabs, menu results and numeric-column formats accept records in their parent definitions. `New-ConsoleStatusList -Layout Strip` builds phase strips; `New-ConsoleRegion` handles alignment and padding. Dashboard and app parameters configure headings and footers.
- `Update-Console` validates live updates. Custom C# targets receive events through `LiveSession.Post`. `Compare-ConsoleObject -Question` displays changes and returns the confirmation decision.
- `Enable-ConsoleFormatting` enables Output, FormatCommands, Errors, Streams and ReadLine by default. `-Include` and `-Exclude` adjust that set; `-ErrorLayout Compact|Standard|Detailed` selects error detail. Prompt, Help, Progress and GridView remain opt-in. `Get-ConsoleFormatting` reports the active features.
- Interactive snapshots use `-Mode Snapshot`. `Show-ConsolePresentation -ScriptPath` selects a demo script and optional `-Path` records it unattended; `Get-ConsoleDemo` exposes standalone script text through `.Source`. Recording exports read the cast from `-RecordingPath` and write to `-Path`; frame exports and session recording also use `-Path`. `-ChromeStyle None|MacOS|Windows|Linux` selects window decoration.
- The PowerShell module ships net472 and net8.0 payloads and bundles the Markdown and graphics add-ons. NuGet packages retain their existing target frameworks. Commander and file-operation application code live in `ConsoleMonster.CLI`, outside the library packages and module.
- Imports register only the documented allowlist of fully qualified type accelerators. Markdown display and export belong to `ConsoleMonster.Markdown`; the rendering core stays dependency-free.

#### What's new
- Images inline: `Show-ConsoleImage -Path ./chart.png -Width 40` draws real pixels in Kitty and Ghostty (Kitty graphics), iTerm2 and WezTerm (iTerm2 inline images) and Windows Terminal (Sixel), half blocks on any other terminal with 256 colours or more, and `[image: name WxH]` in redirected, CI and no-colour output. `New-ConsoleImage` places an image inside panels and dashboards, and `ConsoleImage` in `ConsoleMonster.Graphics` takes PNG bytes, a file or a ChartForgeX render. `Get-ConsoleCapability` reports the protocol in `ImageProtocol`. See [Inline images](https://consolemonster.dev/docs/inline-images/).
- Apps can have screens without hand-wiring them. Adjacent `New-ConsoleScreen` commands (`AppScreens` in C#) make a screen stack with back navigation on Escape and Backspace, inputs inside screens, focus kept per screen and breadcrumbs in the header. Keys are declared once per input, screen or app (`-KeyBinding`, `KeyBinding`), and the footer is built from them, so it never lists a key that does nothing. `'1-12'` and `KeyBinding.Numbered` open numbered items, including two-digit numbers, and letter and digit keys work on other keyboard layouts. Dropdowns (`New-ConsoleSelect -Dropdown`), dialogs and toasts draw on an overlay layer above the content. `Show-ConsoleApp -KeyBinding` replaces `-FooterHints` and `-HandleInput`. Output written while an app runs goes into the app instead of below its footer, panels shrink with their borders in a short window, the command palette has one frame, and the debug socket's `tree` reports why each control has its size (protocol 2). See [Interactive applications](Docs/Interactive-Apps.md#screens-keys-and-the-overlay-layer).
- Your text is never rewritten: on the Basic and ASCII glyph tiers (conhost, redirected files, CI logs) only ConsoleMonster's own borders, markers, spinners and icons fall back, while labels, table cells and log lines keep their emoji and symbols. Redirected output (files, pipes, CI logs) is as wide as `COLUMNS` when it is set, through one width rule that every PowerShell command and `Get-ConsoleCapability` share. Output that cannot make links clickable prints `text (url)`.
- Apps can be tested, recorded and driven like web pages. `HeadlessTerminal` runs the full app with no terminal (scripted keys, clicks and resizes in, the composed screen out) behind the new `IConsoleDriver` seam, which the console also implements. `Invoke-ConsoleRecording -Headless -InputScript` and `LiveSessionOptions.Recorder` record what the user saw, including the log panel, footer and dialogs, and captured screens export to GIF, APNG, animated SVG and the HTML player. `BrowserHost` shows a headless app in a self-contained local page that sends keys and clicks back, and the opt-in `DebugSocket` (localhost only, token, secrets masked) lets agents read the screen and control tree and send input. See [the headless driver guide](Docs/Headless-Driver.md).
- Log panels are app-grade log tails. Lines carry an optional source tag with its own column and a colour that stays the same for that source (`Write-ConsoleLogEntry -Tag`, event-log providers in `Watch-ConsoleLog`). `LogFilter` shows one tag, a minimum level or matching text without dropping history (`New-ConsoleLogRegion -Tag/-Level/-Filter`, `Watch-ConsoleLog -Level`). The app `LogViewport` follows new lines, pauses on scroll or `Pause()` with a `⏸ Paused · N new` line, jumps back with End or `Follow()`, and takes `Border = None` inside a panel; it shares one follow, pause and filter model with `Watch-ConsoleLog`.
- Phase strips fan out: the running phase lists its items under the strip, keeping failed and running items visible and folding the rest into `+N more` with counts per status (`-FanOut`, `ParentKey` records, `Update-Console -ParentKey`). `-Layout Chain` draws the phases on one line that folds around the current phase to fit a table cell.
- ConsoleMonster's own placeholders (`—`, `…`, `{…}`, `⚠`) follow the glyph tier where cells are drawn, so ASCII output stays ASCII while caller text stays verbatim. On terminals with clickable links, a link the terminal cannot open, such as a bare relative path, keeps its target as text.
- Dashboard frames for summary commands (`ConsoleMonster.Frames`): `DashboardFrame` composes a title line with the estate's facts and state, a row of meters, a "Needs attention" list, summary and detail sections, a legend and a footer into one view. Pipeline objects keep their identity and values. (#90)
- Added the `Diagram` model, widget-returning fluent chains and PowerShell diagram commands for nodes, links, nested groups, connection rows and playable use cases.
- Kept diagram models and grouped tree rendering in the dependency-free core. The optional Graphics provider adds ChartForgeX import, routed topology rendering, keyboard navigation and PNG export.
- Added full-text attention summaries, a lossless narrow tree view, and addressed node values and shared `StatusKind` updates through C# handles and `Update-Console`.
- Added the typed `TopologyChart.ToDiagram()` extension in Graphics, keeping the core free of ChartForgeX types and dependencies.
- Interactive apps, menus, grids, watches and log tails print a current static view in redirected, CI and non-interactive sessions. Finite polling counts are preserved, and questions still require a valid default or report the missing value.
- Tables, cards, records, key/value lists, trees and diffs distinguish missing, null and empty data. Record sheets show empty fields by default; explicit empty-field filtering remains available.
- ASCII and Basic output constrain caller text to ASCII and WGL4 respectively. Grid and live-table string sorting use stable ordinal case-insensitive order. See the [behaviour contract](Docs/Behaviour-Contract.md).
- Live sessions, apps, menus and prompts return a visible cursor on a clean line, with terminal attributes reset after leaving the alternate screen, including cancellation and failed runs.

#### Changes and fixes
- Unified baseline selection in `DiffOptions.Baseline` and documented hashtable configuration for PowerShell date pickers.
- Kept omitted diagram statuses unmarked, nested tree hierarchies, preserved wrapped guides and used compact natural topology sizing.
- Let live value boxes grow in bounded steps without shrinking between updates, and made the attention heading bold.
- Reject pipeline input with Show-ConsoleDiagram -Path once, before reading the file.
- Kept node attention details separate from connection failures, using each node's own value or subtitle.
- Preserved imported chart and scenario-step metadata through Diagram edits, measured ASCII captions before topology projection, and kept automatic key hints out of static Diagram runs.
- Kept expanding ASCII captions and tab hit areas aligned, and counted unchanged single-object comparisons once.
- Accessible diagrams keep status, focus and active failures in their tree text even when companion panels are hidden; reduced motion freezes playback and resumes without skipping.
- Preserved Unicode diagram example text in Windows PowerShell 5.1 and PowerShell 7.
- Whole-session recordings keep later full-screen frames after a credential is redacted: credential rules stop at a real row change, an erase, a terminal reset or an alternate-screen switch. (#99)

### 2.1.2 - 2026-10-29

- Trees, pickers and the object explorer use shared object identities and default properties. Tree output summarizes empty fields and repeated getter failures, labels elements at the depth limit and renders booleans consistently. A pipeline opens one explorer for its whole collection. (#89)
- `Show-ConsoleMenu` takes menus only; other pipeline objects produce one terminating error that points to `Get-Service | Read-ConsoleSelect`. Every exported command rejects unsupported pipeline input once instead of per object. (#89)
- Prompt widgets fit the content width and their titles are optional, charts keep duplicate labels, byte values show their units and the grid closes on Ctrl+Q. The Basic and ASCII forms of arrows, unchecked boxes, traffic lights and stop signs mean the same as their Full glyphs. (#89)

### 2.1.1 - 2026-10-29

- `Enable-ConsoleFormatting` enables everyday output, native format commands, errors, stream colours and ReadLine colours by default. `-Include` adds opt-ins, `-Exclude` leaves selected features native and `-Feature` selects an exact set. Prompt, Help, Progress and GridView remain opt-in, and `Get-ConsoleFormatting` reports the active features. `-Verbose` and `-WhatIf` messages stay short, and an already installed progress adapter is restored when a later installation fails. (#88)
- After-label trees keep cycle and repeat evidence when labels or state columns are shortened, and show one marker when several state columns are present. Default-view title states and footers wrap at separators and keep each entry together when it fits, also in ASCII output. (#87)

### 2.1.0 - 2026-10-28 - the everyday path

- Animated slide exports use managed GIF with a useful first frame, a final hold and native slide dimensions. External video export is removed; OS-provided video encoders remain on the roadmap.
- Recording exports add Slow, Normal and Fast reading pace, persistent hold markers, chapter holds, source/chapter trims and chapter speeds across GIF, APNG, HTML and animated SVG. New casts preserve source timestamps so export idle compression stays reversible.
- Terminal exports share centred regular titles, Windows Terminal tabs, rounded body clipping and an 8 px page inset across HTML, SVG and slide graphics.

#### What's new
- `Matrix`, reference trees and grouped streaming tables provide reusable views for cross-tab results, linked hierarchies and incrementally arriving groups.
- The optional `ConsoleMonster.PowerShell.Display` package registers exact application types through runspace-owned leases. It preserves original pipeline objects and leaves unregistered values with native PowerShell formatting.
- Embedded displays preserve the host's foreground and background colors, including resets and streamed footers. Automatic streams sample up to 200 rows and check a 250 ms boundary on arrivals and completion. Quick completed scopes use a collected table or an optional detailed single-record view; open streams keep one stable grid. Collection status updates on arriving rows after one second, clears before the final view and leaves native warnings and errors intact. Redirected output and transcripts never receive the status line.
- Opt-in console views share compact health glyphs, assessment severity tones, headers, score gauges, legends and consistent spacing. After-label trees retain status and reference evidence; below-row table details include footer evidence, and repeat dimming stays consistent across buffered, chunked and windowed output.
- Matrix cells support status tones and data bars; reference trees retain value columns, basic markers and cycle identities. Card counts are optional, and colorless stacked bars use matching, distinguishable fill markers in their bars and legends.
- Streamed tables reserve identifying names before optional detail columns, measure values through their presenters and shorten long headers before allowing them to consume the row's width.
- Full-screen apps compose independent virtualized data grids, lazy cells, retained tabs, trees, date/range pickers and log viewports. Context footers follow the app registry; form dialogs and cancellable progress share the existing action host. Child processes use a real PTY/ConPTY with screen, mode and focus restoration and a bounded last-output view. `Show-ConsoleGrid` and `Show-ConsoleObject` use the shared controls and retain their output contracts. See [the full-screen controls guide](Docs/Full-Screen-Controls.md).
- Whole-session recordings preserve long lines and cursor-positioned dashboard repaints beyond 64 KiB. Streaming redaction keeps secrets private across reads, colour codes, markers and resizes; complete-record patterns have an explicit, documented fallback. Playback keeps completed synchronized redraws instead of sampling halfway through a repaint. The total `MaxBytes` cap is unchanged. Explicit destinations no longer wait on default-folder availability checks.
- Recorded terminal output gives equivalent cursor movement and redundant blank erasure one encoding while retaining real scrolling, pager states, synchronized redraws and hyperlinks. Combining characters retain the original blank-cell style when they make it visible. Unmodeled terminal controls retain their dependent output.
- Basic and ASCII glyph tiers use readable, single-cell prefixes for hints, search, success, checkboxes and playback controls. Unsupported decorative symbols fall back safely, whole joined emoji use one fallback, and localized prose keeps its original spelling.
- Native flow strips show labelled hops, status glyphs, severed edges and one side branch, with a vertical layout in narrow terminals. PowerShell item commands and pipeline rows compose with live updates and exports. The TLS verdict showcase pairs the flow with a numbered ledger, multi-column context and a double-bordered verdict for healthy and expired certificate chains.
- Gallery programs declare typed fixture data directly and run without capture parameters. The runner drives native prompts and live checkpoints externally; `LiveSession.Delay` and `Wait-ConsoleDashboard` share cancellable waits, while `New-ConsoleForm -PageDescriptions` exposes per-page guidance in PowerShell. Loaded choice defaults retain their selections and equivalent-command defaults. `CommandLine.Build` formats named command arguments with shared quoting rules.
- Everyday output now covers JSON/REST and CSV records, richer commands/modules/history, PowerShell 7 ping and .NET DNS/IP objects, plus Windows DNS, adapters and connectivity results. JSON expands small nested values and envelope item tables with depth and row limits; CSV strings keep their spelling and header order with numeric/date alignment. Module groups name each module once and preserve user/system path origins. Network labels use readable names such as IPv4 and Timed out. Narrow table cards retain captions and explicit column truncation.
- `Show-Console -View Markdown` reads CommonMark with pipe tables, highlighted code, link fallbacks and automatic interactive paging. The optional `ConsoleMonster.Markdown` package uses OfficeIMO.Markdown; the rendering core stays dependency-free. `-Path`, `-Content` and `-NoPager` work on PowerShell 5.1 and 7, with complete static output for captures and unattended sessions.
- Thirty-six self-contained PowerShell and C# demo pairs cover small starters and full showcases, with metadata, deterministic frames, replays, thumbnails and downloadable sources. The catalogue includes use cases, source line counts and featured showcases. `Get-ConsoleDemo` browses demos; the `.Source` property supplies a script, `Show-ConsoleDemo` runs it, and `dotnet new consolemonster --demo <slug>` starts a project from the same C# source.
- `Prompt<T>.Snapshot()` and `Read-Console* -Mode Snapshot` render an initialized prompt without reading input or returning an answer. `Lanes.Add(Lane)` preserves complete lane state, including start/finish times; lane definitions expose the same timing fields.
- Menu choices accept typed description, badge and disabled selectors through `Choice.From`; PowerShell exposes per-choice `-ChoiceBadge/-ChoiceDisabled` on menu items and `-Selections` for presets that configure several items. Loaded choices preserve requested selections and discard unavailable values; asynchronous loaders also work in inline menus.
- Scripted typed demos and live presenter controls share a real PowerShell PTY with OSC 133 readiness. `ConsoleMonster.Graphics` adds PNG, GIF and APNG exports. Slide presets share centred window composition, content fitting that trims unused rows and columns or keeps the full terminal, rounded corners and theme, solid or gradient backgrounds; the core stays dependency-free.
- Unix everyday views show file modes, owners and readable file/link sizes with blank directory sizes, omit Windows file-version and process-memory noise, and preserve explicit property selections. Overview summaries use product OS names, one-shot CPU samples, visible disks and primary IPv4 networking with global IPv6. Showcase defaults follow the host, long labels share width with values, and Mac text fields support word editing and `?` help. Interactive VT startup can detect light backgrounds through a bounded OSC 11 query.
- Parser-independent command-line help metadata supports grouped commands, positional values, option defaults and notes, with localized labels. Shared CLI integrations can grow run totals, preserve narrow table columns and tree labels, and apply scoped profile policies without replacing their terminal target.
- `LiveRun` monitors large batches with finished-item scrollback, a height-bounded dashboard, pinned warnings and failures, queued work, group progress and a full final summary. PowerShell exposes `Start-ConsoleRun`, `Update-Console -Run` and `Complete-ConsoleRun`; CI uses append-only output with count/time progress updates. Optional keys control the log and groups without pausing work.
- HTML and SVG exports, including recording players and animations, support MacOS, Windows, Linux and None window styles through `ChromeStyle` / `-ChromeStyle`. Select None to omit the frame; styles use generic vector controls and the export theme's surface and muted colours.
- Whole terminal sessions can be recorded with `Invoke-ConsoleRecording -Interactive` or `Invoke-ConsoleRecording`, including native output, colours, resizes and chapters. Local asciicast v2 files export through the existing HTML player, animated SVG, text, Markdown and final-frame SVG. Output redaction, idle trimming, a size cap and a labelled PowerShell-only fallback are included.
- `Show-ConsoleOverview` collects a read-only host snapshot with CPU/memory and disk bars, network addresses and safely available service, update/reboot and security observations. Select sections or return the snapshot with `-AsObject`; applications can register their own probes. Wide output fits one screen, while narrow layouts stack without hiding volume or login rows.
- `Show-ConsoleObject` explores nested members with lazy expansion, breadcrumbs, search and keyboard selection. `-PassThru` returns the selected value, and `-PassThru Path` returns its PowerShell expression. Use `Show-Console -View Tree` for static inspection.
- HTML and SVG frame titles reserve space after the window dots, truncate with an ellipsis and retain the full title as a tooltip. Very narrow frames keep all three dots visible and hide titles that cannot fit.
- `New-ConsoleChart` constructs all six numeric chart kinds from records and samples through the shared C# `Chart` factory. Use pipeline sorting and selection before construction, explicit histogram edges and `Export-ConsoleFrame` for text captures.
- Everyday Get-Member views show each type name above its table and use full-width member-group sections with counts, preserving native column overrides and script-safe output.
- `Compare-ConsoleText` compares strings or files with line numbers, word highlights and collapsed unchanged ranges. It uses side-by-side output from 120 columns, inline output below that, `-Context`, `-IgnoreWhitespace` and plain unified text with `-AsUnified`. The shared text engine uses linear auxiliary memory and bounded alignment work.
- `Enable-ConsoleFormatting -Include Errors` opts into compact host errors: message first, highlighted invocation and marker, category/target, folded causes and `-ErrorLayout Detailed` stacks. Captures, files, jobs and transcripts retain native error rendering. `Show-Console -View Error -ErrorLayout Compact` uses the same view explicitly.
- `Enable-ConsoleFormatting -Include ReadLine` themes loaded PSReadLine syntax, selection and available inline predictions; `Streams` also styles native progress while preserving its view. Shared native preferences follow the latest applied installation across runspaces; the last owner restores the first exact baseline, including after user edits. ReadLine is included in All. All keeps Write-* cmdlets native and excludes the legacy Progress alias feature.
- `Enable-ConsoleFormatting -Include GridView` supplies an `Out-GridView` fallback only where the desktop command is unavailable, using `Show-ConsoleGrid` for titles, browse/wait mode and original-object selection. Working native commands stay untouched; disable and module removal restore saved functions and aliases exactly. GridView remains opt-in.
- Optional `Enable-ConsoleFormatting -Include Prompt`: shortened path, bounded asynchronous cached git state, last-command status and completed-history duration above two seconds; exact prompt restoration and protected oh-my-posh/Starship opt-in with `-Force`.
- Live tails highlight navigation keys, show a warning-colored paused-history state with applied new-line counts, and hide zero discarded-history counts. Source timestamps use the same compact time column at every width, include dates across retained source days, and accept an explicit `Watch-ConsoleLog -TimestampFormat` or core option.
- `Watch-ConsoleLog` follows files across observed truncation and rotation, or local Windows event logs, using a scrollable log view with source timestamps, level colours, literal filters and highlights. Scrolling pauses following; End resumes it. Redirected and plain output preserve original lines and never read input. The zero-dependency `FileLogTail`, `LogTailView` and `ConsoleLogTail` APIs share the same engine.
- Windows-style form command lines preserve quoted paths with trailing backslashes and values containing embedded quotes using native Windows argument-quoting rules.
- Hosted-service dashboard durations measure each service's lifetime with a monotonic clock and freeze at its own stop, completion or failure, preserving the result through host shutdown.
- `Enable-ConsoleFormatting -Include Streams` colors native warning, verbose and debug messages with the active theme, plus errors on PowerShell 7.2+. Included by default; disabling or removing the module restores the original settings. PowerShell keeps its stream commands, prefixes, preferences, redirection and transcripts.
- One value-shaping layer for every command (`ConsoleMonster.Values`): columns come from `-Property`, a registered view, PowerShell's own table view, the default display set or a fallback; dictionaries are records, arrays are joined in cells, records are titled like `pwsh (90836)`, secure strings are masked, slow or hanging getters are bounded and marked. `Register-ConsoleView -Shaper` and `ValueShaper.Register` add your own.
- Console output reaches every consumer: piped commands get plain lines, PowerShell 7.2+ captures a command typed at the prompt (`$x =`, `>`, `-OutVariable`, transcripts), and `Export-ConsoleFrame -Format Text` captures widgets on both PowerShell runtimes. Widgets and renderings draw themselves at `Out-Default` (`ConsoleMonster.format.ps1xml`, generated from the widget types). `Show-Console` follows the same model.
- `-GroupBy` headings are labelled rules with counts ("2 of 3" when `-Top` cuts a group) and the group count in the footer; the grouped column is left out (`-ShowGroupColumn`), groups are sorted (`-NoSort`).
- Numbers in a column share the decimals the column needs; short values never wrap; long text stops at three lines (`-Wrap`, `Table.WrapLines`, `TableColumn.Unlimited`).
- One status vocabulary with PowerShell's words (Success, Information, Warning, Error, Failed, Verbose, Debug, Skipped) for `-Status`, `Write-ConsoleLogEntry -Level` and status columns, with markers in every command and in log regions.
- One date format everywhere (`yyyy-MM-dd HH:mm`, local time, culture-independent); numbers follow the culture.
- `Show-ConsoleTable -View Record`, `New-ConsolePanel -Content` with any object, bar chart thresholds (`-Warning`, `-Critical`), check marks for finished progress, a shorter error view, "not compared" in change summaries, shorter default trees for wide objects.
- `Enable-ConsoleFormatting -ProfileSnippet`; built-in views for Get-Command, Get-Module, Get-WinEvent, Get-NetIPAddress and Get-Volume; the `fct` and `fcl` aliases; `Example-LoginOverview.ps1`.
- Widgets for runs of many items: `CellMap` (one cell per item, a symbol per state in every tier, an active window that follows the running cell), `SummaryBar` (bar, done of total, percentage, time left, counters with zeros dimmed), `ActivityList` ids and elapsed time, `Lanes` options (`DimPending`, `BoldActive`, `ShowRunningCount`, `CollapseWhen`) and `FooterBar.Segments`. The test-run view uses them: the summary line, the files with skipped ones folded, the outcome of every test, the running test with its time, then the failures.
- `Watch-Console { … } [-Interval 2] [-Count n] [-Differences]` reruns a script block and shows its latest output (with its errors and warnings under it, changed cells marked with `-Differences`); a failed run shows its error and the watch goes on. Piped on or without a console, it prints every run.
- `Invoke-ConsoleRun` runs a script block for every input item, one at a time in the caller's scope or with `-Parallel -ThrottleLimit n` in runspaces (`$using:name`, `-TimeoutSeconds`, Ctrl+C), on Windows PowerShell 5.1 and PowerShell 7. A live view shows the summary line, a cell per item, the running items and the failures; the output comes in input order (`-Unordered` for completion order) and failures are error records. Without a console it prints a line per item and a summary. `ConsoleRun.ForEachAsync` and `RunMonitor` do the same from C#.
- `Enable-ConsoleFormatting -Include Errors` provides opt-in compact error rendering, and `Streams` styles native progress and diagnostic streams while preserving PowerShell commands and preferences. `Disable-ConsoleFormatting` restores the previous settings.
- `Show-ConsoleHelp <command>` shows a command's help from Get-Help: synopsis, syntax with parameter names, value types and optional parts told apart, a parameter table (type, required, position, pipeline input, default, description), highlighted examples, inputs, outputs, notes and links; cmdlets, functions and scripts with comment-based help on 5.1 and 7, plain lines through a pager. `HelpView` and `HelpTopic` are the C# side.
- New package `ConsoleMonster.Extensions.Logging`: an `ILoggerProvider` (`logging.AddConsoleMonster()`) with the level tags and colours of `Write-ConsoleLogEntry`, a timestamp format, short or full categories, scopes, event ids and exceptions; entries go into a running dashboard's log region and print as plain lines when redirected. Depends only on Microsoft.Extensions.Logging.Abstractions.
- New package `ConsoleMonster.Hosting`: `services.AddConsoleDashboard()` shows the generic host's hosted services (waiting, starting, running, stopping, stopped, completed, failed, with how long and the failure message), entries reported through `IConsoleDashboard` and the log, and draws nothing when redirected, in CI or as a service. Depends only on Microsoft.Extensions.Hosting.Abstractions.
- New package `ConsoleMonster.Templates`: `dotnet new consolemonster` creates an app with a menu, a status report, logging, the host dashboard and native AOT publishing.
- `LogTags` exposes the level tags and styles of the log region. `Docs/Proposals/Command-Line-Layer.md` lays out the options for a command-line layer.
- Renderings (what `Show-Console*` writes on PowerShell 7.2+) are out of band at `Out-Default`, so they show on their own also between the rows of another table; widgets keep `Format-List *`.
- Linux and macOS: locale-aware glyphs (LC_ALL, LC_CTYPE, LANG), no cursor queries on Unix, portable display paths; CI on Linux for every push and macOS for pull requests.
#### Behaviour changes
- macOS recordings acquire a controlling terminal, so Ctrl+C, `/dev/tty` prompts and resize signals reach the child. Recording titles are set once, and terminal input is restored before recorder finalization. Unix API recordings use `$SHELL` or the platform shell and default missing child locales to UTF-8.
- Live runs preserve Unix Ctrl+C handling with keyboard controls enabled. Form and menu command copying uses `ClipboardService` with pbcopy, wl-copy or xclip; SSH uses OSC 52. The duplicate `Interactive.Clipboard` API is removed, and pbcopy receives a UTF-8 locale.
- Frame exports extend a uniform native terminal background through the surrounding padding, so Light captures fill the window body without an inset panel.
- A single object in `Show-ConsoleTable` stays a one-row table, as with `Format-Table` (a single dictionary is still shown as a record); use `-View Record` for labelled fields.
- `TableColumn.MaxLines = 0` now follows `Table.WrapLines` (3 by default) instead of meaning no limit; use `TableColumn.Unlimited` (in PowerShell column hashtables `MaxLines = 0` keeps meaning no limit).
- `Show-ConsoleGrid` uses a table fallback when rich interaction is unavailable; explicit unattended interaction mode does not fabricate a selection.
- `New-ConsolePanel` script blocks show their stray output (the number `ArrayList.Add` returns, a `$true`) instead of dropping it.
- Inside scripts and functions, and on Windows PowerShell 5.1, Console display commands draw on the screen as before; use `Export-ConsoleFrame -Format Text` to capture a constructed widget.
- Activity lists (Write-Progress under `Use-ConsoleProgress`, dashboards) show each activity's elapsed time on the right (`ActivityList.ShowElapsed`), and an activity without a percentage spins instead of showing a waiting circle.
- The test-run view's header keeps the title, status and clock; the counts moved to the summary line under it.
- Widgets support object initializers and property-named fluent calls through `ConsoleMonster.Building.Ui`. The build-time generator emits one extension class per namespace; consumers need no runtime reflection or analyzer. Typed tables use `Table.For(items)` or `Ui.Table(items)` with expression-based columns. PowerShell, initializer and fluent gallery programs share the same data and rendered output.
- Replay shows one frame: a recorded `Dashboard`'s own header and footer are not replayed, and its title (the default run name in `Show-ConsoleReplay`), subtitle and status show in the player's header.
- Redirected dashboards no longer record their own output again: the log lines that the PowerShell host wrote back through `Console.Out` came back as `$log` "out" events about every 60 ms (a bug that predates 2.0's replay work). `LiveSession.SuspendCapture()` lets a host write a session's output without capturing it.
- Change tables list an added or removed object's compared properties on their own lines (`ObjectChange.Values`), up to `ChangeView.MaxProperties` (6), then "+N more" with `ChangeView.MoreHint` ("-PassThru or -View SideBySide" from the cmdlets); the side-by-side view lists them all.
- The HTML recording player is one native asset (`ConsoleExporter.PlayerScript`, `ConsoleExporter.PlayerStyles`, embedded `player.js` / `player.css`) with a data format (`Recording.ExportPlayerData`, `Export-ConsoleRecording -Format PlayerData` or `-Path *.json`) and a `data-cm-recording` contract, so sites include the script once for many players; it rewrites only changed rows, wakes at the recording's frame rate, updates the clock and position once a second, pauses off-screen and in hidden tabs, autoplays one player per page and none under reduced motion (headless Chromium, 120x36 busy recording: main thread 4.7% to 2.1%, renderer CPU 9.8% to 4.1%, 0% off-screen, no long tasks).
- Rewinding runs: `Show-ConsoleReplay` and `ReplayPlayer` (play/pause, speed, frame stepping, a timeline with markers, jumps to markers, failures, warnings and log entries, log search; full screen or inline; markers printed as lines without an interactive console), `ReplayMarker.From`, `LiveSession.Mark` / `LiveSession.MarkerTarget`, opt-in automatic recording (`LiveSessionOptions.AutoRecord`, `AutoRecordMaxBytes`, `AutoRecordFolder`, `RecordingName`, `DefaultRecordingFolder`, `LiveSession.RecordingPath`, `Invoke-ConsoleDashboard -AutoRecord`), and region swaps recorded as pictures (markup snapshots of the new content and of later changes inside it) so they replay faithfully.
- Object comparison and the what-if pattern: `ObjectDiff`, `ChangeSet`, `ObjectChange`, `PropertyChange`, `DiffOptions`, `ChangeView` (summary, table, side by side, unified, line diffs) and `ChangePreview` (typed confirmation for removals); `Compare-ConsoleObject` (with `-PassThru`) and `Compare-ConsoleObject -Question` (honours `-WhatIf` and `-Confirm:$false`, returns the decision).
- Identifier columns (Id, ProcessId, PID, ports, Index, Year...) are no longer grouped with thousands separators or totalled: `IdentifierPresenter`, `CellPresenters.Identifier` and the `Identifier` column option.
- Header bars keep the title on narrow windows; the right side gives way (free text, then the clock, then the status is shortened and dropped).
- `Terminal.WriteMarkup` / `Write-ConsoleText -Markup` wrap long lines at word boundaries in interactive output (redirected, CI and plain output keep whole lines).
- Empty text keeps the existing value wherever null does (phase, status and lane labels and details, spinner and activity text), so `$null` passed from PowerShell no longer blanks a label.
- Terminal progress indicator (OSC 9;4): `TaskbarProgress`, `ITaskbarProgressSource` on progress bars, lanes, spinners, activity lists, dashboards and the test-run view; live sessions, the status line and `Terminal.Status` drive it and clear it at the end, on Ctrl+C and on exit; only in Windows Terminal or ConEmu, never in CI, redirected or plain output; `CONSOLEMONSTER_TASKBAR=0`, `LiveSessionOptions.TaskbarProgress` and an opt-in bell (`NotifyOnFinish`).
- `Show-Console` and `ConsoleView` (`Decide`, `Auto`, `BuildTable`, `BuildTree`, `BuildChart`): inspector, table, cards (`Table.AlwaysCards`), tree, chart, code or text by the shape of the data; presenters by member name and type (`CellPresenters.ForMember`, `StatusEnumPresenter`); `-View Grid` opens the interactive grid.
- Opt-in default formatting: `Enable-ConsoleFormatting` / `Disable-ConsoleFormatting` (session-scoped native output adapters) and `Register-ConsoleView`; files, processes and services built in; redirected output, pipelines, `Format-*`, `Out-String`, jobs and remoting are unaffected.
- Targets: `ITerminalTarget` with `ConsoleTarget`, `RecordingTarget` (`TestTerminal.Target`, `MatchGolden`), `WriterTarget` and `NullTarget`; `Terminal.Use(target)` scopes the static methods (async-local), `Terminal.DefaultTarget`, `LiveSessionOptions.Target`, `InteractiveOptions.Target` and `target.Write/WriteMarkupLine/Status` extensions; the `target` example shows the library pattern.
- Progress columns: `Lanes.Columns` and `ProgressBar.Columns` with `ProgressColumns` (Spinner, Description, Bar, Percent, Count, Elapsed, Remaining, Rate, ByteRate, Results, Status, Custom), smoothed rate and ETA over `RateWindow`, `HideCompleted`, `CollapseWhenFinished`, `Transient`, priority-based column dropping and column summaries in the stream heartbeat; `-Column`, `-HideCompleted`, `-CollapseWhenFinished` and `-Transient` on the cmdlets.
- Built-in labels translated to Polish, German, Spanish, French and Italian (`PromptLabels.For`, `WidgetLabels`, `TerminalProfile.WithLanguage`, `CONSOLEMONSTER_LANGUAGE`), following the UI culture; `Table.TotalLabel` defaults to the translated word.
- Replaceable regions: `RegionWidget`, `LiveSession.Region(name).Set(widget)`, `RegionHandle`, `New-ConsoleRegion` and `Update-Console -Content`; swaps go through the update queue, keep the surrounding frame and register live widgets in the new content. `LiveEvent.Payload` carries in-process objects (not recorded).
- Keyed live tables: `LiveTable` with `LiveTableHandle.AddRow/UpdateRow/RemoveRow/Clear`, stable column widths, `MaxRows` (recent rows) and `SortColumn`; `New-ConsoleTable` and `Update-Console -Row`; `Table.ClearRows`.
- Emoji and symbol fallback per glyph tier (`SymbolFallback`, extensible), applied to markup, rich text and table cells before measuring; opt-in `:shortcode:` emoji (`Markup.Shortcodes`, `Shortcodes`, the `Emoji` cell presenter).
- `Use-ConsoleTarget` (file, writer, target or string); PowerShell output follows a non-console target. The Pester view and the render-error frame are translated too.
- Spectre markup compatibility: the 256 xterm colour names (`[cadetblue]`, `[grey50]`, `[deepskyblue3]`, numbered duplicates such as `[blue3_1]`), `[link]url[/]` next to `[link=url]text[/]`, OSC 8 only for http, https, mailto and ftp targets (the exporters' filter, now applied to all terminal output), closed unknown tags removed with their text kept, `Markup.Strict` / `Markup.Parse(..., strict: true)` to throw instead, `Markup.Interpolate` for escaped arguments, and `EscapeMarkup()` / `RemoveMarkup()` string helpers. Colliding names follow one rule: in markup a name is the palette colour (`[darkred]` is palette 52), in `-Color` and ConsoleColor parameters it keeps the Write-Host meaning (`grey` spells Gray); `console.<name>` and `palette.<name>` ask for either meaning in both places.
- `Terminal.WriteMarkup` no longer ends the line (Spectre's `Markup`); `Terminal.WriteMarkupLine` does. `Write-ConsoleText -Markup -NoNewLine`.
- `Terminal.Status` / `Terminal.StatusAsync`: a one-call spinner status with `ctx.Update(...)`, removed when the work ends, plain lines in redirected and CI output.
- `Terminal.Clear()`, `Terminal.HideCursor()` / `ShowCursor()` (restored on exit and Ctrl+C), no-ops in redirected and CI output.
- `ROADMAP.md` (decisions, next rounds, backlog) and the one-version policy for products in the README.
- `Write-ConsoleText -LogFile` keeps an existing log's encoding (byte order mark, or UTF-16 text without one), so Write-Color's UTF-16 logs stay UTF-16; a contradicting `-Encoding` warns. `ConsoleLogFile.DetectEncoding`, `KeepExistingEncoding`, `EncodingSpecified`.
### 2.0.0 - prototype (unreleased)
#### What's new
- Rebuilt as a zero-dependency .NET library (netstandard2.0, net472, net8.0) plus a thin binary PowerShell module for Windows PowerShell 5.1 and PowerShell 7.
- Terminal capability detection with `CONSOLEMONSTER_COLOR`, `CONSOLEMONSTER_GLYPHS`, `CONSOLEMONSTER_MODE` and `NO_COLOR` overrides; Unicode-safe output through `WriteConsoleW`.
- Spectre-compatible markup, semantic themes (dark, light, high contrast) and Full/Basic/ASCII glyph tiers.
- Widgets: text, rule, panel, table, tree, key/value, status list, spinner, progress, lanes, phases, bar and stacked bar, sparkline, histogram, braille line/scatter chart, log region, logo and dashboard; layouts Rows, Columns, Grid, Padding, Align and Stack.
- Live sessions: thread-safe updates coalesced at about 15 frames per second, console and PowerShell stream capture, Ctrl+C restore, JSON-lines record and replay (the replayed clock follows the recorded timeline), optional `[mm:ss]` prefixes on stream-mode lines (on by default in CI).
- Bars come in `Line` (progress and lanes default) and `Block` (bar and stacked chart default) shapes.
- Table width negotiation: column priority, minimum and maximum widths, overflow (wrap with a line limit, truncate, middle truncation, never), hidden-column footer, stable widths in live tables; record cards below a configurable width and a record view for single records.
- Groups with subtotals, totals (sum, count, average, minimum, maximum) and "Showing N of M" top-N.
- Cell presenters shared by tables, cards, key/value lists and trees: status, number, bytes, duration, date (absolute, relative, both; time zone), boolean, in-cell data bar, sparkline and progress, OSC 8 links; tone rules by threshold; readable without colour.
- Object inspector for .NET objects, PSObjects, dictionaries and `JsonElement` (net8.0) with depth and item limits, cycle detection, include/exclude and ordering; reflection isolated in one member source.
- `Show-ConsoleTable`, `Show-Console -View List` and `Show-ConsoleTree`: Format-Table style `-Property` (calculated properties, column option hashtables), DefaultDisplayPropertySet, `-GroupBy`, `-Total`, `-Top`, `-Width`, `-PassThru`.
- Live sessions handle window resizes (full redraw, coalesced while dragging), viewport scrolling, font changes (conhost font polling, width re-probe after Windows Terminal resizes) and windows that are too small (reduced layout by panel priority, then a one-line status).
- Light/dark background detection in conhost and `CONSOLEMONSTER_THEME=light|dark|auto`.
- Wrapping breaks after spaces, then after separators (path, list and query separators before dots, dashes and colons), then by character; `LogRegion.Wrap` wraps long log entries.
- Explicit culture for numbers and dates: `CONSOLEMONSTER_CULTURE`, `TerminalProfile.WithCulture`, `LiveSessionOptions.Culture` and `-Culture` on the Format cmdlets (default: the current culture).
- Outside a real local console (jobs, remoting, SSH, the ISE, redirected output, transcripts) cmdlets write through the PowerShell host like Write-Host, so jobs complete, transcripts record and `6>&1` captures the output.
- Host output keeps colour: coloured host UI writes on a real console with a transcript and in the ISE (plain lines in the transcript), coloured Write-Host-style records in jobs and remoting; redirected output stays plain.
- Rich text: multicolour spans (ConsoleColors exactly as Write-Host shows them, theme roles, hex/RGB, decorations, links, gradients) accepted in every widget, safe by default (data stays literal), with `RichText`/`RichTextBuilder` in C# and `New-ConsoleText` in PowerShell.
- `Write-ConsoleText` with Write-Color parameter parity plus markup, styles, gradients, padding, wrapping, split lines and Text/CSV/JSON-lines logs; `Show-ConsoleStatusLine` for an updating status line.
- Print-once output reads the window size on every write.
- Sentinel dates show as "never" and unbounded durations or non-finite numbers as a dash, instead of throwing; charts skip non-finite values.
- Stream and plain output sanitise escape sequences and control characters.
- Dashboards report unknown widget names, failed updates, failed frames and early ends through the host; `LiveSession.GetCounters()`; a dashboard that cannot start leaves the screen untouched.
- The object inspector has a node budget (`MaxNodes`, `-MaxNodes`), skips blocking getters and lets Ctrl+C through.
- Input core: Windows console keys through `ReadConsoleInputW` (Ctrl/Alt combinations, Shift+Tab, function keys, AltGr, pastes, resizes, focus), VT input decoding, scripted input for tests and demos, and one keyboard owner shared by prompts and live sessions.
- Prompts: confirm (with typed confirmation), text, secret, number, selection, multi-selection and path, with fuzzy filtering, groups, hotkeys, badges, previews, inline validation, typed results, line-based and accessible fallbacks, and defaults or a clear error when nobody can answer.
- Forms and wizards: pages with a progress strip, conditional and dependent fields with async loading, a review page with the equivalent command line, named presets and opt-in remembered choices.
- Menus and the app shell: Shell, Classic and Inline layouts, breadcrumb navigation, a command palette with providers, a key map and footer generated from the active keys, toasts, prompts over the app, and runs into a live dashboard that return to a results summary.
- Menu actions: console output, Write-Host, warnings and errors are collected and shown as a toast or an output dialog instead of drawing over the app; async actions ask through the menu's thread; a blocked Run shows its problem count and opens the item that fixes it; leaving a form with unsaved changes asks to discard them.
- Export: widgets, rendered frames and live-session snapshots to self-contained HTML (light and dark), SVG (box, block and braille drawn as shapes) and text; recordings to an HTML player, an animated SVG and asciicast v3 (ConsoleExporter, Recording, Export-ConsoleFrame, Export-ConsoleRecording, New-ConsoleTable); ScreenCapture draws interactive screens into memory.
- Inline live area (`LiveSessionOptions.Mode = Inline`, `Invoke-ConsoleDashboard -Inline`/`-Transient`): a live region below the cursor with output scrolling above it; stream lines in CI and redirected output.
- `Write-Progress` from dashboard runspaces shows as nested activities (`ActivityList`); `Use-ConsoleProgress` renders a script's `Write-Progress` inline.
- Public test helpers: `TestTerminal`, `GoldenFile` (`CONSOLEMONSTER_UPDATE_GOLDEN=1`, readable diffs), `ScreenCapture` and `Assert-ConsoleOutput`.
- Long tables print in blocks (`Terminal.StreamingRowThreshold`, `Terminal.RenderChunks`): 50,000 rows use about 76 MB instead of 510 MB.
- SVG exports batch shapes into one path per colour; `ExportOptions.Elapsed` sets the clock of widget exports; `New-ConsoleTable` keeps `-Culture` (`CultureScope`).
- A Windows CI workflow runs xUnit (net472, net8.0) and Pester (5.1, 7).
- Design system (`Docs/Design-System.md`): shared `HeaderBar`, `FooterBar`, `DialogChrome`, status symbols and spinner. Runs from menus and forms (`FormOptions.AfterSubmit`) stay in the same frame, and Write-Host colours are kept above inline areas and in log regions.
- `Invoke-ConsolePester`: Pester 5 and 6 runs with a live dashboard (inline or full screen), a summary table by file, `-ExportHtml`, stream lines in CI, and Pester's result object; built on the new `TestRun`/`TestRunView`/`TestRunSummary` widgets. One-shot console writes go above a running inline area, and `LiveSessionOptions.Discoverable` keeps a session out of `LiveSession.Current`.
- Menu icons follow the glyph tier: `GlyphIcon` names (`WithIcon(GlyphIcon.Targets)`, `-IconName`) with Full, Basic and ASCII forms. `Lanes.CountSkipped` and `Histogram.EdgeFormat` added.
- `ExceptionView`, `Show-ConsoleError` and `Show-ConsoleError`: readable exceptions and ErrorRecords with source lines, script stacks, collapsed framework frames and inner errors.
- A dependency-free highlighting engine (`ITextHighlighter`, `Highlighters`, `RegexHighlighter`, smart values) with `CodeView`, `Show-ConsoleCode`, `Show-ConsoleJson`, `Write-ConsoleLogEntry -Highlight` and the `Highlight` table column option.
- `TextAreaPrompt` and `TextAreaField` (`Read-ConsoleText -Multiline`, `New-ConsoleField -Type TextArea`) for multi-line text.
- `Grid` and `Show-ConsoleGrid`: an interactive table viewer with filter, sort, marks, column chooser and details.
- Clipped text in test runs and stat columns ends with the tier's ellipsis.
- Cmdlets with a plain `Console` noun (see `Get-Command -Module ConsoleMonster`) (`Show-ConsoleTable`, `Show-ConsoleTable`, `New-ConsoleDashboard`, `Invoke-ConsoleDashboard`, `Read-ConsoleSelect`, `Show-ConsoleMenu`, `Read-ConsoleForm`, ...).

#### Breaking changes
- The Spectre.Console / Terminal.Gui functions of 0.0.x (`New-SpectreImage`, `New-SpectreRule`, `New-Terminal*`) are removed; 0.0.4 remains on the PowerShell Gallery.

### 0.0.4 - 2024.10.26
#### What's new
- Bump dependencies
- Small fixes

#### What's Changed
* Bump SixLabors.ImageSharp from 2.1.3 to 2.1.7 in /Sources/ConsoleMonster by @dependabot in https://github.com/EvotecIT/ConsoleMonster/pull/2
* Bump SixLabors.ImageSharp from 2.1.7 to 2.1.8 in /Sources/ConsoleMonster by @dependabot in https://github.com/EvotecIT/ConsoleMonster/pull/3

#### New Contributors
* @dependabot made their first contribution in https://github.com/EvotecIT/ConsoleMonster/pull/2

**Full Changelog**: https://github.com/EvotecIT/ConsoleMonster/compare/v0.0.3...v0.0.4
### 0.0.3 - 2023.01.01
- Removed Libraries from GIT, you will have to build them using PSPublishModule in the builds folder if you want to play with GIT version
- Updated versions of libraries:
  - Spectre.Console 0.45.0
  - Terminal.Gui 1.8.2

### 0.0.2 - 2022.09.06
- Improve `New-SpectreImage` to take URL as input
- Small improvements for other cmdlets but really WIP

### 0.0.1 - 2022.08.28
- Initial release to test things out
