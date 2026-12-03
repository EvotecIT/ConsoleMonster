---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/start-consolerun/
schema: 2.0.0
---
# Start-ConsoleRun
## SYNOPSIS
Starts a bounded run dashboard for work scheduled by your script.

## SYNTAX
### __AllParameterSets
```powershell
Start-ConsoleRun -InputObject <psobject[]> [-Title <string>] [-Label <Object>] [-Target <Object>] [-Group <Object>] [-NoLive] [-InteractiveKeys] [-ShowTrend] [-Layout <RunLayout>] [-HeightPercent <int>] [-ProgressEvery <int>] [-ProgressIntervalSeconds <double>] [-ReportPath <string>] [-NoGroups] [-ReducedMotion] [<CommonParameters>]
```

## DESCRIPTION
In GitHub Actions, Azure Pipelines and GitLab CI, each completed item is written inside one collapsible log group. Groups enclose completion output rather than overlapping worker lifetimes. CONSOLEMONSTER_CI=none disables provider groups.

Declares the queued items and returns a LiveRun handle. Use Update-Console as workers start or finish and Complete-ConsoleRun in a finally block. Finished items stream above the live dashboard; failures and warnings remain pinned. The dashboard uses at most 40 percent of terminal height by default. CI and redirected hosts use append-only lines with periodic totals. This command does not execute work or change its results or exit code. Name, Target and Group accept property names or script blocks evaluated once, before the session starts. Interactive keys are opt-in: p pauses the log, f filters it to problems, g toggles groups, and ? shows help.

## EXAMPLES

### EXAMPLE 1
```powershell
$files = @(Get-ChildItem -File | Select-Object -First 5)
$runOptions2 = @{
    InputObject = $files
    Title = 'Inspect files'
    Label = 'Name'
    Target = 'DirectoryName'
}
$run = Start-ConsoleRun @runOptions2
try {
    for ($i = 0; $i -lt $files.Count; $i++) {
        $updateConsoleOptions2 = @{
            Run = $run
            Index = $i
            Status = 'Running'
        }
        Update-Console @updateConsoleOptions2
        $updateConsoleOptions = @{
            Run = $run
            Index = $i
            Status = 'Pass'
            Detail = "$($files[$i].Length) bytes"
        }
        Update-Console @updateConsoleOptions
    }
} finally {
    $runOptions = @{
        Run = $run
    }
    Complete-ConsoleRun @runOptions
}
```

Track file inspections without modifying the files

### EXAMPLE 2
```powershell
$checks = @([pscustomobject]@{ Name = 'DNS'; Server = 'web01'; Category = 'Network' })
$runOptions2 = @{
    NoLive = $true
    InputObject = $checks
    Label = 'Name'
    Target = 'Server'
    Group = 'Category'
    ProgressEvery = 20
}
$run = Start-ConsoleRun @runOptions2
$updateConsoleOptions = @{
    Run = $run
    Index = @(0)
    Status = 'Pass'
}
Update-Console @updateConsoleOptions
$runOptions = @{
    Run = $run
}
Complete-ConsoleRun @runOptions
```

Use append-only progress output in CI

### EXAMPLE 3
```powershell
$checks = 1..60 | ForEach-Object { [pscustomobject]@{ Name = "Check $_"; Area = @('Identity', 'Mail', 'Devices')[$_ % 3] } }
$runOptions = @{
    InputObject = $checks
    Title = 'Assessment'
    Label = 'Name'
    Group = 'Area'
    Layout = 'Board'
}
$run = Start-ConsoleRun @runOptions
$run.Board.ItemsLabel = 'checks'
try {
    for ($i = 0; $i -lt $checks.Count; $i++) {
        Update-Console -Run $run -Index $i -Status Running
        Update-Console -Run $run -Index $i -Status Pass
    }
} finally {
    Complete-ConsoleRun -Run $run
}
```

Watch a long assessment on a full-screen run board

## PARAMETERS

### -Group
An optional group property or script block.

```yaml
Type: Object
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -HeightPercent
Maximum terminal height percentage used by the live dashboard (default 40).

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: 40
Accept pipeline input: False
Accept wildcard characters: False
```

### -InputObject
The complete input list. Updates identify each item by zero-based position.

```yaml
Type: PSObject[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -InteractiveKeys
Enable optional p/f/g/? keys when keyboard input is available.

```yaml
Type: SwitchParameter
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -Label
A name property or script block ($_ is the item). Default the item's display title.

```yaml
Type: Object
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Layout
Dashboard (default) keeps a bounded dashboard under the finished items. Board takes the whole screen for a run board: lanes per group, a strip of cells (one per item, or the worst of a few neighbours when a long run does not fit), the running items, result panels and charts; finished items reach the scrollback when the run ends. A terminal narrower than 80 columns or shorter than 24 rows shows the Dashboard layout instead. Configure the board through the Board property of the returned run.

```yaml
Type: RunLayout
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Dashboard, Board

Required: False
Position: named
Default value: Dashboard
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoGroups
Hides default-on category progress.

```yaml
Type: SwitchParameter
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoLive
Force append-only output without cursor movement.

```yaml
Type: SwitchParameter
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -ProgressEvery
Print CI progress after this many items (default 25). Zero disables the count trigger.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: 25
Accept pipeline input: False
Accept wildcard characters: False
```

### -ProgressIntervalSeconds
Print CI progress at this interval in seconds (default 10). Zero disables the timer.

```yaml
Type: Double
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: 10
Accept pipeline input: False
Accept wildcard characters: False
```

### -ReducedMotion
Disables animation and limits live redraws to once a second without changing the layout. Accessible mode always enables reduced motion.

```yaml
Type: SwitchParameter
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -ReportPath
Optional report location shown in the final summary.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ShowTrend
Show the throughput trend next to its rate.

```yaml
Type: SwitchParameter
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -Target
An optional target property or script block.

```yaml
Type: Object
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Title
The literal run title.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: Run
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `ConsoleMonster.Live.LiveRun`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/start-consolerun/](https://consolemonster.dev/powershell/commands/start-consolerun/)
