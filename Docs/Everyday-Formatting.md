# Everyday PowerShell formatting

`Enable-ConsoleFormatting` styles direct console output, including `Format-Table`, `Format-List` and `Format-Wide`. Use `-Exclude FormatCommands` to keep those commands native.

```powershell
Import-Module ConsoleMonster
Enable-ConsoleFormatting

Get-Process | Format-Table Name, Id, CPU -AutoSize
Get-Process -Id $PID | Format-List Name, Id, Path
Get-ChildItem | Format-Wide Name -Column 3

Disable-ConsoleFormatting
```

Only output sent directly to a local console host uses ConsoleMonster. If another command follows in the pipeline, output is assigned to a variable, or output is redirected, the proxy delegates to the native formatter. Jobs, remoting, transcripts, CI and hosts without a local console also use PowerShell's output. An unrecognized output route or format shape uses the native renderer.

Wide output uses PowerShell's own column fitting on its evaluated records, preserving `-Column`, `-AutoSize`, grouping, spacing,
and the current runtime's ellipsis rules. ConsoleMonster's table padding and narrow-column hiding do not shorten Wide names.

```powershell
# These retain PowerShell's own formatting records and exact text output.
$records = Get-Process | Format-Table Name, Id
$text = Get-Process | Format-Table Name, Id | Out-String
Get-Process | Format-Table Name, Id | Out-File ./processes.txt
Get-Process | Format-Table Name, Id > ./processes.txt
```

The default enables Output, FormatCommands, Errors, Streams, ReadLine and LastOutput. Use `-Include Help` to add an opt-in, `-Exclude FormatCommands, Errors` to omit features. `Get-ConsoleFormatting` shows the current selection. Help, Prompt, Progress, GridView and compact errors remain explicit choices. `Disable-ConsoleFormatting` restores all enabled features; `Disable-ConsoleFormatting -Feature FormatCommands` restores just the format commands.

Custom functions are preserved unless `-Force` is supplied, then restored on disable or module removal. A custom alias named `Format-Table`, `Format-List` or `Format-Wide` prevents installation; remove it explicitly first. Aliases such as `ft`, `fl` and `fw` continue to resolve their normal command names.

## Reopen the last output

With default formatting on, the objects the last command displayed can be used again without running it a second time:

```powershell
Enable-ConsoleFormatting
Get-Process

# Sort, filter or browse what was just shown.
Get-ConsoleLastOutput | Sort-Object WorkingSet64 -Descending | Select-Object -First 5
Get-ConsoleLastOutput | Show-ConsoleGrid -OutputMode None
Get-ConsoleLastOutput | Show-ConsoleObject
```

`Get-ConsoleLastOutput` returns the original objects, not text or copies, so a disposed or changed object comes back in its current state. Objects styled by `Format-Table`, `Format-List` and `Format-Wide` come back as they were before formatting. With the `FormatCommands` feature excluded those commands are PowerShell's own and count as commands that only draw a view. The first command above displays objects at the prompt too, so those five become the new last output; keep the originals in a variable to use them more than once. Commands that only draw a view, such as `Show-ConsoleTable` without `-PassThru` and `Show-ConsoleGrid -OutputMode None`, leave the last output as it is.

| Question | Answer |
| --- | --- |
| What is kept? | Objects shown at a local console prompt, including rows that a long view leaves out (`+N more`). Errors, warnings, assigned, redirected or captured output, and text that native programs write to the terminal are not kept. |
| How many? | The first 1000 objects. The rest are counted, and a warning says how many are missing. `-LastOutputLimit` changes the limit. |
| For how long? | Until another command sends an object to the prompt. A command that displays nothing, or only draws a view, leaves them in place. A command stopped with Ctrl+C keeps what it had sent, also when it was not drawn yet. `Disable-ConsoleFormatting`, removing the module and closing the session release them. |
| How do I turn it off? | `Enable-ConsoleFormatting -Exclude LastOutput`. Nothing is kept when Output is off either. |

A PSReadLine key can open the last output in the grid and then return to the line you were typing. No key is bound unless you choose one:

```powershell
Enable-ConsoleFormatting -LastOutputKey F9
```

A key that already does something is left alone, with a warning. `Disable-ConsoleFormatting` removes the key, unless you have bound it to something else since. `-Save` and `-ProfileSnippet` include the limit and the key.

### Copy it as text

`Copy-ConsoleLastOutput` copies what the last command showed, ready for a ticket or a chat. Errors are included, also the one that stopped the command.

```powershell
Get-Item ./README.md, ./missing.txt
Copy-ConsoleLastOutput

# The same text for a file or another command.
Get-ConsoleLastOutput -AsText | Set-Content ./output.txt

# Or press a key while you type the next command.
Enable-ConsoleFormatting -LastOutputCopyKey F7
```

The text has no colours or trailing spaces. ConsoleMonster's views are copied as they were drawn. Tables that PowerShell draws are formatted again at the current width, so an object that changed shows its current values. A command that only reported an error or only drew a view counts here, although it leaves the objects of `Get-ConsoleLastOutput` as they were.

Text that goes to the terminal without passing through the pipeline is not copied: warnings, `Write-Host`, `Write-ConsoleText` and native programs. Pass a native program's text through the pipeline to keep it, for example `git status | Write-Output`, or work in a recorded shell.

### Recorded shell

`Invoke-ConsoleShell` starts a PowerShell session that keeps everything the last command showed, also warnings, `Write-Host` and native programs:

```powershell
Invoke-ConsoleShell
git status
Copy-ConsoleLastOutput
exit
```

In this session `Copy-ConsoleLastOutput`, `Get-ConsoleLastOutput -AsText` and the copy key use the text of the terminal, with or without `Enable-ConsoleFormatting`. It is the text as it looked when the command ended: a progress line that was redrawn counts once, a wrapped line is one line again, and full-screen programs leave nothing. `Get-ConsoleLastOutput` without `-AsText` still returns the objects that `Enable-ConsoleFormatting` keeps.

The session is a new process of the same PowerShell in the current folder. It runs your profile but does not see the variables of the session you came from; `exit` returns there. The text stays in memory, is replaced when another command shows something and is never written to disk. The last 10,000 lines of a command are kept; `-LineLimit` changes that. It needs a terminal and PSReadLine.

To open every terminal this way, put `Invoke-ConsoleShell` into the terminal's own start command, not into your profile: `pwsh -NoLogo -Command Invoke-ConsoleShell`.

Over SSH the text is sent to your terminal, which puts it on the clipboard of the computer you sit at if it supports OSC 52 and allows it. On Linux desktops this needs `wl-copy` or `xclip`.

## Compact host errors

The standard error view is enabled by default. Choose `-ErrorLayout Compact` for the message-first layout; error-producing commands remain native.

```powershell
Import-Module ConsoleMonster
Enable-ConsoleFormatting -ErrorLayout Compact

# At the prompt, errors use the compact view.
try { [int]::Parse('production') } catch { $_ | Show-Console -ErrorLayout Compact -View Error }

# Include script and .NET stacks in subsequent host errors.
Enable-ConsoleFormatting -ErrorLayout Detailed
Disable-ConsoleFormatting -Feature Errors
```

The message comes first. Only its label uses the error tone; the invocation line uses the PowerShell highlighter and a
caret marks the failing expression. The script, line and column come from `InvocationInfo`. Category and target stay
visible; inner exceptions fold into a muted count. PowerShell 7 adds a muted `Get-Error for details` hint. `-ErrorLayout Detailed`
includes stacks and causes. `Show-Console -View Error -ErrorLayout Compact` provides the same view explicitly, including `-AsWidget`
and exports.

`$ErrorView` is never changed: disabling the feature returns display control to PowerShell;
`CategoryView` retains its native rendering even while Errors is enabled. `Get-Error` retains its native detailed view.
Records, `$Error`, `-ErrorVariable`, `2>`, `try`/`catch`, `$?` and `$ErrorActionPreference` keep PowerShell's behavior.
Pipelines, variables, files, jobs, remoting, CI, transcripts and unknown output routes retain native rendering.
An existing `Out-Default` function requires `-Force` and is restored exactly on disable or module removal.

The shared .NET view accepts structured invocation data from any host:

```csharp
using ConsoleMonster;
using ConsoleMonster.Widgets;

var error = new ExceptionInfo("FormatException", "The inventory number is invalid.") {
    SourceLine = "[int]::Parse('production')",
    ScriptPath = "deploy.ps1",
    LineNumber = 12,
    ColumnNumber = 1,
    ErrorLength = 26
};
Terminal.Write(new ExceptionView(error) { Compact = true, ShowStack = false });
```

| Guarantee | Proof |
| --- | --- |
| Captures and file bytes stay native | `ConsoleMonster.ErrorFormatting.Tests.ps1`: “keeps records, continuation, Out-String, Out-File and redirection byte-for-byte native”; the same snapshot runs in `Assert-ErrorFormattingHost.ps1` with an attached console. |
| Records, preferences and error accounting stay native | “keeps error records, ErrorVariable, preferences, catch and success status native”. |
| Jobs stay native | “leaves job output native when Errors is enabled inside the job”. |
| Explicit installation and exact restoration | “excludes Errors from All and prints its explicit Detailed profile snippet”; “restores the original Out-Default exactly on disable and module removal”. |
| Shared cells and transcript fallback at the actual prompt | `Assert-ErrorFormattingHost.ps1`, separate prompt pipelines on Windows PowerShell 5.1 and PowerShell 7. |
| Layout, source marker and tones | `CompactExceptionViewTests`: `CompactMessageInvocationAndFoldedCausesFitTheBudget`, `InvocationMarkerUsesTerminalCellsInsteadOfUtf16Offsets`, `CompactLabelUsesFailureToneAndProfileLanguage`. |
| Command identity, useful categories and fitted source | `CompactErrorContextTests`: `CommandHeader_UsesFailureToneAndHangsTheMessageUnderItsPrefix`, `CompactFacts_UsesMeaningfulCategoryOrTypePlusTarget`, `SourceWindow_DedentsAndElidesAroundTheFailingExtentWithAlignedCarets`. |

Compact errors preserve the failing expression from PowerShell's invocation extent. For a compiled command invoked
as `$x = @(& $command @arguments)`, the marker covers only `& $command @arguments`; the assignment and enclosing
parenthesis are not marked. Long messages wrap under the message text. A missing `InvocationInfo` omits the source
location and marker rather than adding blank position lines. The header identifies the failing command when
PowerShell supplies it; detached records and script-level throws use `Error:`. The facts line shows a meaningful
category and target, or the exception type when the category is `NotSpecified`. Source excerpts drop leading
indentation and use ellipses around the failing extent when the original line is wider than the console. File,
line and column coordinates still refer to the original source.

Repeated outer/inner messages appear once, with the inner exception's type in the folded count. When the cause has
a different message, a dim `cause:` line shows the innermost distinct reason. Runtime-shaped `at System.…()` lines
embedded in an exception's `Message` are counted and hidden in compact mode; other multiline prose is retained.
Detailed mode and the original error record retain the full text. `Get-Error` remains available on PowerShell 7;
on Windows PowerShell 5.1 inspect `$Error[0] | Format-List * -Force`.

`ConsoleMonster.ErrorShapes.Tests.ps1` covers six synthetic compiled-command, wrapped-cause, embedded-stack,
detached-record and mixed-output scenarios, with golden frames on both runtimes at 120/60 columns in light/dark.
The native comparison uses PowerShell 7's `ConciseView`. Windows PowerShell 5.1 has no `ConciseView`, so its comparison
uses the actual native `NormalView`. Non-terminating `WriteError` records remain in order with normal output.

Process aborts are outside this feature. Text such as `Unhandled exception. System.…`, followed by exit code 134
or `0xe0434352`, comes from the .NET runtime while the process dies. No in-process formatter can restyle that output.

To regenerate the native and compact review frames through the site's console runner:

```powershell
dotnet run --project Website/tools/SiteFrames -- review-error-shapes Website ./artifacts/error-shapes
```

The output includes a `review-index.md` pairing native and compact HTML exports, plus SVG, text and original ANSI
captures for each of the six shapes and eight runtime/width/theme combinations.

## Native stream colors

Use `Streams` to give PowerShell's own messages the active theme's warning, information, muted and failure tones. Choose the theme before enabling it, or re-enable `Streams` to apply a new theme.

These examples also enable the default formatting features. Disabling formatting at the end restores the session.

```powershell
Set-ConsoleTheme -Theme Light
Enable-ConsoleFormatting -Include Streams
Write-Warning 'Disk space is low'
Write-Verbose 'Checking backup' -Verbose
Write-Debug 'Using the local cache' -Debug

# Prints the corresponding profile lines; does not change the profile or settings.
Enable-ConsoleFormatting -Include Streams -ProfileSnippet
Disable-ConsoleFormatting
```

PowerShell 7.2 and later use `$PSStyle.Formatting.Warning`, `.Verbose`, `.Debug` and `.Error`. Windows PowerShell 5.1 uses the host's available `$Host.PrivateData` warning, verbose, debug and progress foreground/background colors. Theme tones with a transparent background use the host's current background. Hosts with missing or unwritable properties are left alone; this includes headless and remoting hosts. PowerShell controls when colors appear, including its own redirected-output and transcript rules.

`Write-Warning`, `Write-Verbose`, `Write-Debug`, `Write-Information` and `Write-Progress` remain native cmdlets with Streams. Their records, preferences, `3>`, `-WarningVariable`, compiled-cmdlet warnings and transcripts retain PowerShell's behavior. The `WARNING:`, `VERBOSE:` and `DEBUG:` prefixes remain. Use `Show-ConsoleStatusLine` or `Write-ConsoleLogEntry` for rich messages in your own scripts.

The original values are saved once for each native object and property while any installation owns it. If runspaces share a native preference, the most recently applied installation supplies its color. Disabling or removing that owner restores the latest surviving installation's color; removing an older owner leaves the current one active. The last owner restores the exact original value, including after user edits. Independent host objects retain their own baselines. Other settings are untouched. Streams alone does not install an `Out-Default` function, and it is included in the default set.

## Command-line editor and native progress

`ReadLine` applies the active theme to the already loaded PSReadLine editor: commands, parameters, strings, variables, numbers, operators, comments, keywords, types, errors, selected text and available inline predictions. It uses the same syntax roles as ConsoleMonster's code highlighter, a contrasting selection background and muted prediction text. It is included in the default set. If PSReadLine is absent, the feature does nothing; it does not import the module or enable predictions. The terminal profile controls colour depth; explicit no-colour or plain-text settings keep the editor's colours unchanged. Closing or disposing an owning runspace releases its editor and native stream/progress colours, restoring the latest surviving owner or the original baseline.

```powershell
Import-Module ConsoleMonster
Set-ConsoleTheme -Theme Light
Enable-ConsoleFormatting -Include ReadLine, Streams

# Type commands and select text in the normal PowerShell editor.
Write-Progress -Id 1 -Activity 'Backup' -Status 'Copying archive.zip' -PercentComplete 42
Write-Progress -Id 1 -Activity 'Backup' -Completed

Enable-ConsoleFormatting -Include ReadLine, Streams -ProfileSnippet
Disable-ConsoleFormatting
```

`Streams` also sets `$PSStyle.Progress.Style` on PowerShell 7.2 and later, keeping `View`, width and other progress preferences as you set them. On Windows PowerShell 5.1 it sets the host's available progress foreground/background colors. Unsupported or unwritable properties are skipped. `Write-Progress` keeps native records, preferences and completion behavior. The separate `Progress` feature installs the native-metadata `Write-Progress` function adapter; selecting only `ReadLine` and `Streams` installs neither that function adapter nor an `Out-Default` function.

Re-enable either feature after choosing a new theme. Reapplying makes that installation the current owner of its native colors. Shared PSReadLine options follow the same ownership order as native stream and progress colors, retaining the first baseline until the last owner disables or removes the module. Editing mode, key bindings, prediction source and prediction view stay yours. Features can be disabled independently. The profile snippet only prints configuration lines.

For a .NET host, theme colors come from the same shared theme and encoder. Installing native PowerShell stream preferences belongs to its PowerShell runspace.

```csharp
using ConsoleMonster;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;

var warning = Terminal.Theme.Resolve(ThemeToken.Warn, ColorDepth.TrueColor);
string warningSgr = SgrEncoder.Encode(warning, ColorDepth.TrueColor);
```

## Out-GridView where the desktop grid is unavailable

`GridView` is an explicit opt-in:

```powershell
Enable-ConsoleFormatting -Include GridView
Get-Process | Out-GridView -Title 'Choose processes' -OutputMode Single
Disable-ConsoleFormatting -Feature GridView
```

A working native `Out-GridView` stays in charge, including on Windows PowerShell 5.1. The feature checks command availability and explicit SSH, remoting and desktop-less Windows contexts; it does not assume every PowerShell 7 session lacks the desktop command. The Microsoft desktop cmdlet is unavailable on non-Windows hosts even when its stub appears in `Get-Command`; third-party implementations keep their own availability rules. When the command is unavailable, a session function delegates to the existing `Show-ConsoleGrid`. No dependency is installed.

The fallback maps `-Title`, `-PassThru` (multiple selection), and `-OutputMode None|Single|Multiple`. Without an output option it browses and returns nothing. A terminal grid runs synchronously; both ordinary browse mode and `-Wait` return when you close it. It cannot leave a separate window running after the command ends. `-Wait`, `-PassThru` and `-OutputMode` retain their mutually exclusive native parameter sets.

The grid keeps its normal keys: type to filter, arrows to move, Space to mark rows, F10 or Ctrl+Enter to accept, and Esc to cancel. Selection returns the original objects, so assignment, `-OutVariable` and a downstream command receive objects rather than screen text. A working native command's pipeline, file, job and transcript behavior is unchanged. Without interactivity the existing `Show-ConsoleGrid` fallback prints a table with a warning and returns no selections. Closing the terminal grid restores its caller's Windows output mode, including when capability detection enabled VT for the first time, the user cancels, or the grid fails.

### In the browser instead of the terminal

`Show-ConsoleGrid -Window` shows the same grid in your default browser: the same columns and presenters, typing to filter, clicking a header to sort, Ctrl+click or Shift+click to choose several rows, and OK to return them. The original objects come back to the pipeline, so `Show-ConsoleGrid -Window | Stop-Service -WhatIf` works as it does in the terminal. It runs on Windows, macOS and Linux, on Windows PowerShell 5.1 and PowerShell 7, and needs nothing beyond a browser.

```powershell
Get-Service | Where-Object Status -eq Running |
    Show-ConsoleGrid -Property Name, DisplayName, Status -Title 'Stop services' -Window |
    Stop-Service -WhatIf
```

The page is served from `127.0.0.1` on a random port behind a one-time address, answers only requests addressed to that host, and loads nothing from the internet. The command waits until you press OK or Cancel, close the tab, or press Ctrl+C in PowerShell. When no browser can be opened (for example over SSH without a desktop), it warns and shows the terminal grid instead. Set `BROWSER` to choose the command that opens the page; `BROWSER=echo` only prints the address. `-Command` and `-RefreshRow` stay terminal-only.

To use the browser for the `Out-GridView` fallback too:

```powershell
$PSDefaultParameterValues['Show-ConsoleGrid:Window'] = $true
Enable-ConsoleFormatting -Include GridView
```

Existing functions and aliases are kept unless you pass `-Force` while the native grid is unavailable. Constants, `AllScope` aliases and caller-local aliases that cannot be replaced safely are kept with a warning, even with `-Force`; remove or rename them in their defining scope first if you want the fallback. Installation verifies that callers can actually resolve the fallback before marking it enabled. Disable or module removal restores the saved function and alias, including their options and descriptions. A command you replace after enabling belongs to you and is kept. `-Force` never replaces a working native grid.

For a .NET application the same renderer is `ConsoleMonster.Interactive.Grid`:

```csharp
using ConsoleMonster.Interactive;

Grid grid = new Grid("Choose nodes") { OutputMode = GridSelection.Single };
grid.Column("Name").Column("Region");
grid.Row("api-east", "api-east", "eu-west");
GridResult selected = grid.Show();
GridResult fromBrowser = grid.ShowInBrowser();
```

## Parameter mapping

The proxies use the parameter metadata of the current PowerShell runtime. On the direct-host route they retain the native property expressions' raw values while the native formatter supplies labels, grouping and layout records. Those values pass through the same shaping budgets and presenters as `Show-ConsoleTable` and `Show-Console -View List`: status glyphs and tones, byte units, dates, durations and joined collections. Calculated expressions and getters are read once. Conditional table views keep their selected row expressions.

An explicit `FormatString` keeps the native cell text. Known status values still receive their status glyph and tone. Native views with custom controls or unsupported conditional list layouts keep native text and status tones rather than approximating their controls.

PowerShell's public view metadata can omit custom group headers. Named views with built-in grouping retain their native cell text and group renderer; an explicit `-Property` or `-GroupBy` selection uses the captured-value route. Views with scripted row selection also retain native cell text so PowerShell owns the selector's evaluation sequence. Type-based row selection uses captured values.

| Parameter | Console host rendering |
| --- | --- |
| `-Property` | Names, wildcards and calculated properties select columns, list fields or wide values. Labels, format strings, alignment and declared widths retain native semantics. Table/list cells use raw evaluated values through the shared presenters. |
| `-GroupBy` | PowerShell's group labels head each group, in native order. |
| `-AutoSize` | Tables measure the displayed values and fit them to the available width. Wide output calculates how many values fit across. |
| `-Wrap` | Table cells show all wrapped lines; without it they truncate to one line. |
| `-HideTableHeaders` | Suppresses the table's header row. |
| `-View` | Selects PowerShell's named table, list or wide view. Custom controls and page decorations retain the native rendering route. |
| `-Column` | Fixes the number of wide columns. |
| `-Expand`, `-Force`, `-ShowError`, `-DisplayError` | PowerShell evaluates these before rendering. |
| `-RepeatHeader` | Accepted and delegated to PowerShell; print-once ConsoleMonster tables show one header for each group. |
| Common parameters | Native binding and stream behavior are retained. `-OutVariable` and `-PipelineVariable` keep the native route. |

The direct-host routing check supports PowerShell 5.1 and 7. It reads the engine's downstream pipe and transcription state conservatively because the public invocation length alone cannot distinguish assignment from host output.

## Everyday built-in views

Member tables show `TypeName: ...` above each type. Within a type, full-width section rows separate methods, properties and events. Labels use the accent colour, followed by a subdued count, such as `Property · 1`. Header column lines stop above a section row without stubs and resume on the next data row, including at narrow widths.

Enable default formatting to use the registered views for members, commands, modules and history. Add `FormatCommands` when you also want ConsoleMonster to render explicit `Format-Table` and `Format-List` commands at the host.

```powershell
Import-Module ConsoleMonster
Enable-ConsoleFormatting

'synthetic' | Get-Member -Name Length, Substring
Get-Command Get-Date, Get-Item
Get-Module
Get-History -Count 5

# Explicit selections still choose their own columns, labels and values.
Get-Command Get-Date | Format-Table Name, @{ Label = 'Origin'; Expression = { $_.Source } }
Disable-ConsoleFormatting
```

The default member view groups by `MemberType`. Signatures keep their complete text, with types muted and method names highlighted. Commands show a bracketed command-type chip and alias targets, and larger results group by module. Modules show their name, version, module type, exported command count and shortened path. Multiple versions share a name in the group header. Paths retain the user or system location, with `~` for home. History shows the id, start time, elapsed duration, execution status and highlighted, truncated PowerShell command text. The objects and their properties remain unchanged.

With `FormatCommands`, PowerShell continues to choose its native columns and labels. For example, a native module table keeps `ExportedCommands` rather than acquiring the default ConsoleMonster view's `ModuleType`, `Commands` and `Path` columns. The built-in presentation decorates those native-selected fields and supplies member/module grouping when no explicit properties or named view were requested. Explicit `-Property`, `-GroupBy`, calculated labels and `FormatString` values remain authoritative. A wildcard matching no properties keeps PowerShell's native empty shape. Wide output keeps its existing native layout.

`Register-ConsoleView` can override any built-in registration. `-NoBuiltIn` excludes built-ins from default output. Disabling formatting restores native display; piped, assigned, redirected, recorded formatting records, jobs and transcripts retain native output while formatting is enabled.

For .NET programs, use the same shared presenters on ordinary widgets:

```csharp
using ConsoleMonster;
using ConsoleMonster.Presenters;
using ConsoleMonster.Widgets;

var commands = new Table { RecordViewRows = 0 };
commands.Column(new TableColumn("CommandType") { Presenter = CellPresenters.Chip });
commands.Column("Name");
commands.Values("Function", "Get-DemoItem");
Terminal.Write(commands);

var members = new Table { RecordViewRows = 0 };
members.Column("Name");
members.Column(new TableColumn("Definition") { Presenter = CellPresenters.MemberSignature });
members.Values("Substring", "string Substring(int startIndex)");
Terminal.Write(members);
```

## Registry

`Get-ChildItem` and `Get-Item` on a registry drive list each key under its parent (`HKLM:\SOFTWARE`) with its subkey and value counts and its values as name, type and data, the default value first. `REG_DWORD` and `REG_QWORD` show hex and decimal (`0x000000ff (255)`), `REG_BINARY` its first bytes and length, `REG_MULTI_SZ` its items. A key shows 12 values and `+N more · Get-ItemProperty lists every value`. Several keys end with `4 keys · 3 values · 7 subkeys`.

`Get-ItemProperty` shows the key's values without `PSPath`, `PSParentPath`, `PSChildName`, `PSDrive` and `PSProvider`, titled with the key path. Types come from the key itself. A `REG_EXPAND_SZ` value shows its stored text with the expanded text muted below it, and `REG_MULTI_SZ` items and `;`-separated lists (`Path`, `PSModulePath`, `PATHEXT`) take one line each, with missing folders muted. More than three keys (`Get-ItemProperty HKLM:\...\Uninstall\*`) become one table with a row per key and the most common values as columns. `Get-ItemPropertyValue` returns the value itself and stays native.

```powershell
Get-ChildItem HKCU:\Software
Get-Item HKLM:\SYSTEM\CurrentControlSet\Services\wuauserv
Get-ItemProperty HKLM:\SYSTEM\CurrentControlSet\Services\wuauserv
```

## Secrets stay masked

Views that print values (registry keys and `Get-ItemProperty`, `Get-ChildItem Env:`, hashtables, JSON, REST and CSV records) mask values that look like secrets: `•••••• (masked, 24 chars)`, muted (`******` with ASCII glyphs). Masking is display-only; the objects in the pipeline, variables, `Select-Object`, `Export-Csv` and redirected output keep their values. `Export-ConsoleFrame` and `Add-ConsoleJobSummary` save the automatic view, so secrets are masked in those files too.

A value is masked when its name contains `PASSWORD`, `PASSWD`, `PASSPHRASE`, `SECRET`, `TOKEN`, `APIKEY`/`API_KEY`, `ACCESSKEY`, `PRIVATEKEY`, `CONNECTIONSTRING`/`CONNSTR`, `CREDENTIAL` or `AUTH_CONFIG` (`DOCKER_AUTH_CONFIG`), or ends in `PWD` (`DB_PWD`; not `PWD` or `OLDPWD`, which are folders). Switches (`true`, `off`) and file paths under such names stay visible. Any other value under such a name, such as a list, a number or a nested object, is not read and shows as `•••••• (masked)`. Numbers that count tokens (`max_tokens`, `total_tokens`, `TokensUsed`) stay visible, and so do numbers in the registry, which are mostly switches there. A name ending in `KEY` (`STRIPE_KEY`) is masked when the value is shaped like a key. Whatever the name, a value is masked when it is a JWT, a PEM private key, a well-known token (`ghp_`, `github_pat_`, `glpat-`, `xox?-`, `sk-`, `npm_`, `AKIA`, `AIza`), a connection string with `Password=`, `Pwd=` or `AccountKey=`, a URL with a password, an app password in groups of four (`abcd efgh ijkl mnop`), 48 or more hex digits, or 40 or more base64 characters mixing upper case, lower case and digits. GUID-based identifiers and certificate thumbprints are not masked.

Turn masking off for the session with `$ConsoleMaskSecrets = $false`, or everywhere with the `Secrets` setting:

```powershell
$ConsoleMaskSecrets = $false                  # this session
Set-ConsoleSetting -Name Secrets -Value Shown -Save   # every session ($env:CONSOLEMONSTER_SECRETS = 'shown' also works)
Get-ItemProperty HKCU:\Environment | Format-List      # an explicit Format-* command always shows the values
```

## Export a selected view

Use a constructor for a customized table, or pipe objects directly to the exporter
for automatic view selection. Native format records contain preformatted strings;
export the original objects to preserve value presenters and table semantics.

```powershell
Get-Process |
    Select-Object -First 5 ProcessName, Id |
    New-ConsoleTable |
    Export-ConsoleFrame -Path ./processes.html
```

For .NET callers, the reusable widgets and frame exporter are the normal entry points; PowerShell command interception is specific to a PowerShell runspace.

```csharp
using ConsoleMonster.Export;
using ConsoleMonster.Widgets;

var table = new Table { RecordViewRows = 0 };
table.Column("Name").Column("Id");
table.Values("pwsh", 1234);
ConsoleExporter.Save(table, "processes.html");
```

See [module views](Module-Views.md), [output exports and clipboard](Output-Exports.md), and [terminal links](Hyperlinks.md).


## Optional shell prompt

Custom prompts with dynamic parameters, a process block or pipeline input keep their native function and binding, including every input record and begin/end behaviour. Enabling the feature reports that the existing prompt was kept.

`Enable-ConsoleFormatting -Include Prompt` separately opts into the shortened path, cached git branch and dirty mark, last-command status and completed-history duration above two seconds. It is not enabled by default. `-ProfileSnippet` prints the opt-in profile lines. oh-my-posh and Starship require `-Force`. Disable or module removal restores the original prompt, including its closure scope; later user replacements are kept. Captures, transcripts, recordings, remoting and nested prompts use the original prompt. PSReadLine handlers stay untouched. See [the guide](https://consolemonster.dev/docs/help-and-defaults/#minimal-shell-prompt) for cache timing, examples and renderer frames.

## JSON, XML, CSV and discovery output

`Enable-ConsoleFormatting` also displays JSON/REST and CSV `PSCustomObject` records, command metadata, modules, history and network replies. The [everyday formatting reference](../Website/content/docs/everyday-formatting.md) covers the columns, before/after examples, truncation limits and platform availability. JSON/CSV display limits do not truncate captured objects or exported files. Windows networking views register only on Windows; PowerShell 7 ping and .NET DNS/address views work across platforms.

XML elements and documents show their attributes, child elements and text instead of .NET members, headed by the element name; repeated elements become a table. XML in a namespace that has its own format data, such as WS-Management replies, keeps that format.

`Show-Console` expands nested records, lists and XML the same way as the prompt. A nested object with more than six fields in a record stays a one-line summary such as `daxian-dbw (127450)  +5 fields`. Values that look like secrets are masked in this view too, in records and dictionaries, by the same rules as the prompt. Choose a view, such as `-View List` or `-View Json`, or set `$ConsoleMaskSecrets = $false` to read them.

The discovery views read only what the command returned. `Get-Module -ListAvailable` shows the exported-command metadata PowerShell supplies; the view never imports a module to discover more commands. None of the network views sends a request, probes installed commands or loads an optional networking module. The ACL view reads rules through the security object's own methods, so it behaves the same before and after `Microsoft.PowerShell.Security` is loaded. Search, ACL and certificate objects are unchanged: `$acl.Access`, `$match.Line` and `$cert.NotAfter` keep their native values.
