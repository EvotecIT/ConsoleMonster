---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/show-consolestatusline/
schema: 2.0.0
---
# Show-ConsoleStatusLine
## SYNOPSIS
Shows one status line that updates in place, with an optional spinner, clock and elapsed time.

## SYNTAX
### __AllParameterSets
```powershell
Show-ConsoleStatusLine [[-Text] <Object[]>] [-Color <Object[]>] [-BackgroundColor <Object[]>] [-Markup <string>] [-Decoration <string[]>] [-Role <ThemeToken>] [-Status <StatusKind>] [-Spinner] [-ShowTimestamp] [-ShowElapsed] [-TimestampFormat <string>] [-Complete] [<CommonParameters>]
```

## DESCRIPTION
Each call replaces the line (Write-Color style pieces, colours, -Markup, -Decoration and -Role as in Write-ConsoleText). -Spinner, -ShowTimestamp and -ShowElapsed keep refreshing about ten times a second between calls. -Complete writes the final line (with -Status Pass, Fail or Warn for a marker) and moves on. The refresh stops by itself when other output or the prompt moves the cursor, so it never draws over them. In redirected output, CI, transcripts, jobs and other non-console hosts each call writes a normal line instead (unchanged repeats are skipped).

## EXAMPLES

### EXAMPLE 1
```powershell
$servers = 'web01', 'web02', 'sql01'
foreach ($server in $servers) {
    $statusLineOptions2 = @{
        Spinner = $true
        ShowElapsed = $true
        Text = @('Checking ', $server)
        Color = @('Gray', 'Cyan')
    }
    Show-ConsoleStatusLine @statusLineOptions2
    Start-Sleep -Milliseconds 100
}
$statusLineOptions = @{
    ShowElapsed = $true
    Complete = $true
    Text = @("Checked $($servers.Count) servers")
    Status = 'Pass'
}
Show-ConsoleStatusLine @statusLineOptions
```

Show progress through a sample inventory

### EXAMPLE 2
```powershell
$statusLineOptions2 = @{
    ShowTimestamp = $true
    ShowElapsed = $true
    Text = @('Waiting')
    Color = @('Green')
}
Show-ConsoleStatusLine @statusLineOptions2; Start-Sleep -Seconds 1;
$statusLineOptions = @{
    Complete = $true
    Text = @('Done')
    Status = 'Pass'
}
Show-ConsoleStatusLine @statusLineOptions
```

Show a waiting line with a clock

## PARAMETERS

### -BackgroundColor
Background colour per piece.

```yaml
Type: Object[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Color
Foreground colour per piece.

```yaml
Type: Object[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Complete
Writes the final version of the line and ends it.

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

### -Decoration
Decorations: Bold, Dim, Italic, Underline, Strikethrough, Invert.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Markup
Markup added after the pieces.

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

### -Role
A theme role for pieces without their own colour.

```yaml
Type: ThemeToken
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Text, Muted, Subtle, Accent, Accent2, Pass, Fail, Warn, Info, Skip, Running, Pending, Border, Title, Header, Highlight, Surface, SurfaceAccent, Series1, Series2, Series3, Series4, Series5, Series6, Focus, Strong, Low, Critical, Gap

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ShowElapsed
Shows the time since the status line started.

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

### -ShowTimestamp
Shows the time of day, refreshed every second.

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

### -Spinner
Shows a spinner while the status is open.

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

### -Status
A status marker before the text (Pass, Fail, Warn, Info, Running...).

```yaml
Type: StatusKind
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Pending, Running, Pass, Fail, Warn, Skip, Info, Unknown, None, Error, Investigate, NotRun

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Text
Text pieces, shown literally (strings, or rich text from New-ConsoleText).

```yaml
Type: Object[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TimestampFormat
The clock format (default HH:mm:ss).

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: HH:mm:ss
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `None`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/show-consolestatusline/](https://consolemonster.dev/powershell/commands/show-consolestatusline/)
