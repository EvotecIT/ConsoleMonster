---
title: Saving output to a file
description: Save a ConsoleMonster table, chart or dashboard as text, HTML, Markdown, SVG or PNG, and the data behind it as CSV or JSON.
slug: saving-output
group: shells
order: 51
card: threads-ci
chips: [PowerShell, Files]
apis: [Export-ConsoleFrame, New-ConsoleTable, Show-ConsoleTable]
summary: "Which command saves what: text, HTML, Markdown and pictures, and when CSV or JSON is the better file."
---

`Export-ConsoleFrame` writes what you build with a `New-Console*` command. The file name chooses the format:

```powershell
$files = Get-ChildItem | New-ConsoleTable Name, Length, LastWriteTime -ShowTotals
$files | Export-ConsoleFrame -Path ./files.html
$files | Export-ConsoleFrame -Path ./files.md
$files | Export-ConsoleFrame -Path ./files.txt -NoClobber
```

An existing file is replaced. `-NoClobber` stops instead, and `-WhatIf` only says what would be written.

The usual PowerShell ways work as well, with every `Show-Console*` command and with a widget you built. `Write-ConsoleText` is for messages, like `Write-Host`, so only `6>` and `*>` save it.

```powershell
Get-ChildItem | Show-ConsoleTable > ./files.txt
Get-ChildItem | New-ConsoleTable | Out-File ./files.txt
```

| You want | Use |
|---|---|
| A report to open or mail | `Export-ConsoleFrame -Path report.html` |
| A table for a wiki, an issue or a pull request | `Export-ConsoleFrame -Path report.md` |
| A picture | `Export-ConsoleFrame -Path report.svg` or `report.png` |
| A log or a plain text report | `>`, `Out-File` or `Export-ConsoleFrame -Path report.txt` |
| Data another program reads | `Export-Csv` or `ConvertTo-Json` on the objects, without ConsoleMonster |

## What is in the file

- **Your text** stays as you wrote it, in any script and with its emoji.
- **All columns.** Without `-Width`, HTML and text exports are as wide as the table needs. With a `-Width` that is too small, or with `>`, which uses the window's width, the line below the table names every column that is left out. Of an object with more than 12 properties the table takes the first 12 and names the rest: choose yours with `-Property`.
- **Dates, not ages.** A view that shows `3 d ago` on the screen writes the date to a file.
- **Colours** are in HTML, SVG and PNG. Text files have none, and no escape sequences.

## Dates and time zones

A date keeps its own time. A local time stands alone, a UTC value is followed by `UTC`, and a value with another offset by that offset:

```powershell
Get-ChildItem -File | Show-ConsoleTable Name, LastWriteTime, LastWriteTimeUtc
```

Here `LastWriteTime` shows `2026-07-02 01:00` and `LastWriteTimeUtc` shows `2026-07-01 23:00 UTC` for the same moment. Dates sort by the moment they stand for. To show UTC values in local time, convert them: `@{ Name = 'Written'; Expression = { $_.LastWriteTimeUtc.ToLocalTime() } }`.

## Totals

Folders in a listing have no size. They stay empty, and the total counts the files:

```powershell
Get-ChildItem | Show-ConsoleTable Name, Length -ShowTotals
```

`Import-Csv` reads every value as text, so there is nothing to add up, and the table says so below. Turn the column into numbers first:

```powershell
Import-Csv ./servers.csv |
    Select-Object Name, @{ Name = 'MemoryGB'; Expression = { [double] $_.MemoryGB } } |
    Show-ConsoleTable -ShowTotals
```

## See also

- [Recording and replay](/docs/recording/) saves a live run, as text, HTML, SVG, GIF or asciicast.
- [Hosts, CI and transcripts](/docs/hosts-and-ci/) lists what each host receives.
