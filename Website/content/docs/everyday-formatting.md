---
title: Everyday formatting
description: "What Enable-ConsoleFormatting changes for everyday commands: files, processes, services, events, drives, updates, JSON, CSV and the Format commands."
slug: everyday-formatting
group: shells
order: 55
card: formatting
chips: [PowerShell, Formatting]
apis: [Enable-ConsoleFormatting, Disable-ConsoleFormatting, Get-ConsoleFormatting, Register-ConsoleView]
summary: "The view and summary line each everyday command gets, the features you can turn on or off, and what stays PowerShell's."
---

`Enable-ConsoleFormatting` gives everyday commands a ConsoleMonster view when their output reaches the console. This page lists what each command shows, the features behind the switch and what stays as PowerShell writes it. It starts with the next prompt, not with the rest of the line or script that turns it on; in scripts, use `Show-ConsoleTable` and the other `Show-*` commands. To turn it on and keep it on, follow [Everyday PowerShell output](/guides/everyday-powershell/).

## Before and after

The same command before and after `Enable-ConsoleFormatting`, at a PowerShell 7 prompt.

**Results you didn't keep** are still there. `Get-ConsoleLastOutput` returns the objects the last command displayed, so there is no need to run it again. [How it works](#reopen-the-last-output).

{{< cm-frame ids="last-output-shown,last-output-again" script="false" >}}

**JSON records** become a table with nested values in words.

{{< cm-frame ids="everyday-json-before,everyday-json-after" script="false" >}}

**Groups** get a bar against the largest one.

{{< cm-frame ids="everyday-group-before,everyday-group-after" script="false" >}}

**Comparisons** start with the counts and show each side in its own column.

{{< cm-frame ids="everyday-compare-before,everyday-compare-after" script="false" >}}

**Durations** read as a duration, with the exact value beside it.

{{< cm-frame ids="everyday-timespan-before,everyday-timespan-after" script="false" >}}

{{< cm-frame ids="everyday-before-after" fold="The whole session and its code" >}}

## What changes and what stays

Only output that goes straight to the console changes. Pipelines into other commands, assignment, `Out-String`, `Out-File`, redirection, transcripts, jobs and remoting keep PowerShell's objects and text. The objects themselves are never changed.

Typed records with their own PowerShell table view keep its columns and expressions. An explicit `Register-ConsoleView` registration takes precedence over a built-in view, and `-NoBuiltIn` keeps only your own.

## Features

| Feature | Default | What it does |
| --- | --- | --- |
| `Output` | On | Views for registered and built-in types. |
| `LastOutput` | On | Keeps the objects the last command displayed for `Get-ConsoleLastOutput`. |
| `FormatCommands` | On | `Format-Table`, `Format-List` and `Format-Wide` drawn by ConsoleMonster; see [Coming from Format-Table](/guides/format-table/). |
| `Errors` | On | The [error view](/docs/help-and-defaults/). |
| `Streams` | On | Theme colours for warning, verbose, debug and native progress messages. |
| `ReadLine` | On | Theme colours for the PSReadLine editor, if it is loaded. |
| `Progress` | Off | `Write-Progress` drawn as ConsoleMonster's progress area. |
| `Help` | Off | Styled command help. |
| `GridView` | Off | `Out-GridView` in the terminal where the desktop grid is unavailable. |
| `Prompt` | Off | A short prompt with path, git state and the last command's duration. |

`-Include` adds features, `-Exclude` leaves them out, `Disable-ConsoleFormatting -Feature` turns one off, and `Get-ConsoleFormatting` lists what is on.

## Reopen the last output

{{< cm-since text="Get-ConsoleLastOutput" >}}

`Get-ConsoleLastOutput` returns the objects the last command displayed, so you can sort, filter or browse them without running it again:

```powershell
Enable-ConsoleFormatting
Get-Process
Get-ConsoleLastOutput | Show-ConsoleGrid
```

{{< cm-frame id="last-output" fold="A whole session and its code" >}}

The session is typed at a prompt. Formatting that a script turns on applies to the commands you type afterwards, not to what that script itself prints, so run these lines one by one.

They are the original objects, not text. The first 1000 are kept until another command displays something or formatting is turned off; `-LastOutputLimit` changes the limit and `-Exclude LastOutput` keeps nothing. `Enable-ConsoleFormatting -LastOutputKey F9` also binds a free PSReadLine key that opens them in the grid.

### Copy it as text

`Copy-ConsoleLastOutput` copies what the last command showed as plain text, errors included, ready for a ticket or a chat:

```powershell
Get-Item ./README.md, ./missing.txt
Copy-ConsoleLastOutput
```

`Get-ConsoleLastOutput -AsText` returns the same text for a file or another command, and `Enable-ConsoleFormatting -LastOutputCopyKey F7` copies it with a key. Over SSH it reaches the clipboard of the computer you sit at, if your terminal supports OSC 52 and allows it.

Warnings, `Write-Host` and native programs write to the terminal themselves, so they are not copied. `git status | Write-Output` passes a program's text through the pipeline, and then it is. To keep them without changing the command, use a recorded shell.

### Recorded shell

{{< cm-since text="Invoke-ConsoleShell" >}}

`Invoke-ConsoleShell` starts a PowerShell session that keeps everything the last command showed, also warnings, `Write-Host` and native programs:

```powershell
Invoke-ConsoleShell
git status
Copy-ConsoleLastOutput
```

The text is what the screen showed when the command ended, so a progress line that was redrawn counts once. It stays in memory until another command shows something and is never written to disk. The session runs your profile in a new process; `exit` returns to the one you came from. The last 10,000 lines of a command are kept, and `-LineLimit` changes that.

To open every terminal this way, set the terminal's start command to `pwsh -NoLogo -Command Invoke-ConsoleShell`. Leave it out of your profile, which the new session runs as well.

## Summary lines

A line under the view sums it up. Small results get no line, and only the console view has it: `Show-ConsoleTable`, `Out-String` and captured output stay as they were.

| View | The line under it |
| --- | --- |
| `Get-ChildItem` | Folders, files, their total size and the largest. With `-Recurse` the listing is one tree, folders first, each with the size of the files under it. |
| `Get-CimInstance Win32_LogicalDisk` | Drives, total and free space, and drives over 90% full. |
| `Get-Process` | How many, their memory together and the process using the most. Memory draws a bar against the largest. |
| `Get-Service` | Running and stopped, and automatic services that are not running. |
| `Get-WinEvent`, `Get-EventLog` | Errors, warnings and information, the time they cover and a sparkline of when they happened. |
| `Get-HotFix` | Updates, security updates and the latest install. |
| `Get-WindowsOptionalFeature`, `Get-NetFirewallRule` | Enabled, disabled and pending features; rules by state and direction, and blocking rules. |
| `Test-Connection` | Replies, minimum, average and maximum latency, one line per destination. |
| `Get-History` | Commands, failures, the time they took and the slowest. |
| Certificates, `Select-String`, `Get-Job` | Expired and expiring certificates; matches and files; jobs by state. |

{{< cm-frame ids="everyday-files" script="false" >}}

{{< cm-frame ids="everyday-summaries" script="true" fold="More summary lines and their code" >}}

## File names

In the `Get-ChildItem` table and tree, a name takes the colour of its kind: folders, links, executables, scripts and source code, archives and packages, images and media, with hidden and generated files (`.log`, `.tmp`, `.bak`) muted. Other files stay plain. The colours are theme roles, so they follow light and dark themes, the colour depth and `NO_COLOR`, and need no special font. In terminals that support links, each name links to its file.

Your own types can have a line too: `Register-ConsoleView -Summary` takes a script that returns facts. [Restyle any command's output](/guides/restyle-commands/) walks through it.

## JSON and CSV

Flat objects from `ConvertFrom-Json` and `Invoke-RestMethod` become tables. Small nested objects show their fields and short arrays their values (`Tags  blue, ready`); null shows `—` and empty collections `(none)`. An API envelope such as `{ Total: 3, Items: [...] }` shows its scalar fields first, then a table of the records.

| Limit | Value |
| --- | --- |
| Outer table | 50 rows, 24 fields |
| Nested table | 5 rows each, 24 nested rows per payload |
| Scalar array | 6 values |
| Object depth | Two levels below the root; deeper or wider than six keys shows `{…} 12 keys` |

Omitted items show a `+N more` hint. CSV keeps its header order and original strings; columns whose values all look numeric or date-like align right, and `0012` stays `0012`. Captured and exported data is always complete.

## Commands, modules and history

| View | Shows |
| --- | --- |
| `Get-Command` | Name, command-type chips, version and source; aliases show their target. Twelve or more commands group by module. |
| `Get-Module` | Name, version, type, exported command count and a shortened path. Versions group under one name. |
| `Get-History` | Id, start time, duration, status and highlighted command text. |
| `Get-Job`, `Get-PSDrive` | Jobs with state, start, duration and command; drives with used and free space and a usage bar that warns at 80% and fails at 95%. |
| `Get-InstalledPSResource`, `Get-InstalledModule` | Name, version, repository, author and publication date, with counts by repository from five items. |

## Search, permissions, certificates and measurements

| View | Shows | Where |
| --- | --- | --- |
| `Select-String` | One table per file with line numbers, the match highlighted and `-Context` lines dimmed | All platforms |
| `Get-Acl` | Path and owner as the title, then a row per rule: allow or deny, the account, the rights in words, what it applies to and whether it is inherited | Windows |
| Certificates | Status (`Expired`, `Expiring` within 30 days, `Valid`), subject, issuer, expiry, days left and thumbprint | Windows for `Cert:\`; any certificate object |
| `Group-Object` | Name and count with a bar against the largest group | All platforms |
| `Measure-Object` | Only the statistics you asked for | All platforms |
| `TimeSpan` | A readable duration (`1 h 42 m`, `250 ms`) beside the exact value | All platforms |
| `Get-ChildItem Env:`, hashtable entries | Name and value; path lists such as `PATH` and `PSModulePath` show one folder per line, with missing folders muted | All platforms |
| `Get-FileHash` | Algorithm, the full hash and the path relative to the current folder | All platforms |
| `Invoke-WebRequest` | One record: the status in green, blue, amber or red by its class, content type, size, server and the first lines of the content | All platforms |

`Select-String -Raw` and `-Quiet` keep their native strings and booleans.

{{< cm-frame ids="everyday-commands-ps5,everyday-commands-ps7" fold="These views at a Windows PowerShell 5.1 and a PowerShell 7 prompt" caption="Invented inventory records. Switch the site theme to see the light or dark run." >}}

## Windows inventory and network

| Command | Shows |
| --- | --- |
| `Get-Volume` | Drive, label, file system, health, capacity and a usage bar; total, free and unhealthy volumes. |
| `Get-Disk` | Name, bus, partition style, health, status and size; disks that need attention. |
| `Get-NetTCPConnection` | Endpoints, state, PID and process name; counts by state and listening ports. |
| `Get-ScheduledTask` | Path, name and state, with counts by state. |
| `Get-LocalUser` | Enabled, last logon, password expiry and description, with enabled, disabled and never-used counts. |
| `Get-EventLog` (Windows PowerShell) | The `Get-WinEvent` columns and summary: time, id, level, source and the message's first line. |
| `Get-CimInstance Win32_LogicalDisk` | Drive, label, type, file system, size, free space and a usage bar; total and free space and drives over 90% full. `Get-WmiObject` too. |
| `Get-CimInstance Win32_OperatingSystem` | One record: name, version, architecture, computer, install date, last boot and memory in use. |
| `Get-HotFix` | Update id, kind, when and by whom it was installed; security updates and the latest install. |
| `Get-WindowsOptionalFeature` | Feature and state in words, enabled in green and disabled muted; features pending a restart. |
| `Get-NetFirewallRule` | Rule, enabled, direction, allow or block, profile and group; counts by state, direction and blocking rules. |
| Registry keys (`Get-ChildItem`, `Get-Item`, `Get-ItemProperty` on `HKLM:\…`) | Under the parent key: each key with its subkey and value counts and up to 12 values as name, type and data; `Get-ItemProperty` lists every value without the `PS*` properties. See [Registry and secrets](#registry-and-secrets). |
| `Test-Connection` (PowerShell 7) | Destination, reply, address, latency and readable failures such as `Timed out`. All platforms. |
| .NET `IPAddress`, `Dns.GetHostEntry` | Address and family; host name, addresses and aliases. All platforms. |
| `Resolve-DnsName` | Name, type, TTL and the answer for A, AAAA, CNAME, MX, NS, PTR, TXT, SRV and SOA. |
| `Get-NetIPAddress`, `Get-NetAdapter`, `Test-NetConnection` | Interface and address; adapter status, MAC and speed; ping and TCP outcomes. |

Unless marked, these are Windows commands. No view sends network requests or loads a module: the command you run supplies the objects.

{{< cm-frame ids="everyday-drives" script="false" >}}

{{< cm-frame ids="everyday-admin" script="true" fold="More inventory and network views and their code" >}}

## Registry and secrets

Registry output reads like regedit: each key under its parent with its subkey and value counts, then its values as name, type and data, the default value first. `REG_DWORD` and `REG_QWORD` show hex and decimal, `REG_MULTI_SZ` items and `;`-separated lists take one line each with missing folders muted, and `Get-ItemProperty` titles the values with the key path.

Values that look like secrets are masked as `•••••• (masked, 24 chars)` in registry views, `Get-ChildItem Env:`, hashtables and JSON, REST and CSV records: by name (`PASSWORD`, `SECRET`, `TOKEN`, `API_KEY`, `CONNECTIONSTRING`, `CREDENTIAL` and more) or by shape (JWTs, PEM private keys, well-known token prefixes, passwords in connection strings and URLs, long hex and base64 blobs). Names that only describe a secret (`PasswordLastSet`, `PasswordPolicy`) and file digests such as SHA-256 stay readable. Masking is display-only: the objects, variables, exported data and redirected output keep their values. `Show-Console` masks records and dictionaries by the same rules, also when `Export-ConsoleFrame` or `Add-ConsoleJobSummary` saves that view. `Show-ConsoleTable` and `New-ConsoleTable` show every value, so leave secret columns out of their `-Property`. `$ConsoleMaskSecrets = $false` turns it off for the session, `Set-ConsoleSetting -Name Secrets -Value Shown -Save` everywhere, and an explicit `Format-*` command always shows the values.

{{< cm-frame ids="everyday-registry-key" script="false" >}}

{{< cm-frame ids="everyday-registry" script="true" fold="More registry views and their code" >}}

## Compare-Object

`Compare-Object` results show the counts, then each item marked `-` when only the reference set has it, `+` when only the difference set has it and `=` for both (`-IncludeEqual`). With `-Property`, the first property names the item. The objects still carry `SideIndicator`, so filters and files work as before. [`Compare-ConsoleObject`](/docs/object-drift/) matches by key and lists changed properties.

{{< cm-frame ids="compare-object-ps5,compare-object-ps7" script="true" fold="Compare-Object in Windows PowerShell 5.1 and PowerShell 7" >}}

## Messages and the command-line editor

`Streams` gives warning, verbose and debug messages the theme's colours on Windows PowerShell 5.1 and PowerShell 7; their prefixes, preferences and redirection stay PowerShell's. `ReadLine` colours the PSReadLine editor, including selection and inline predictions; editing mode, key bindings and prediction source stay yours. Re-run `Enable-ConsoleFormatting` after `Set-ConsoleTheme` to apply a new theme.

{{< cm-frame ids="streams-ps5,streams-ps7" fold="Messages before and after, in both hosts" caption="Before and after `-Include Streams`; the light-theme runs show when the site is light." >}}

## Out-GridView without a desktop

```powershell
Enable-ConsoleFormatting -Include GridView
Get-Process | Out-GridView -Title 'Choose processes' -OutputMode Single
Disable-ConsoleFormatting -Feature GridView
```

A working native `Out-GridView` is always kept. Where it is unavailable, `Out-GridView` opens `Show-ConsoleGrid`, with filtering, sorting and selection, and maps `-Title`, `-PassThru`, `-OutputMode` and `-Wait`. Selection returns the original objects. Without an interactive console it prints a table with a warning and returns nothing. An existing function or alias named `Out-GridView` is kept unless you add `-Force`.

{{< cm-frame ids="gridview-fallback-120,gridview-fallback-60" script="true" >}}

## Views that ship with a module

A module can describe its own views in a `<ModuleName>.consoleviews.psd1` file beside its manifest, with no dependency on ConsoleMonster. [Custom views](/docs/custom-views/) describes the file.

{{< cm-demo id="module-views" heading="h3" >}}

## Next

- [Everyday PowerShell output](/guides/everyday-powershell/): turn it on and keep it in your profile.
- [Restyle any command's output](/guides/restyle-commands/): a view for a command that has none.
- [Help, errors and progress](/docs/help-and-defaults/): the error view and the opt-in features.
- [Hosts, CI and transcripts](/docs/hosts-and-ci/): what each host receives.
