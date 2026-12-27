---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/enable-consoleformatting/
schema: 2.0.0
---
# Enable-ConsoleFormatting
## SYNOPSIS
Enables the everyday console views, native format commands and theme colours.

## SYNTAX
### Default (Default)
```powershell
Enable-ConsoleFormatting [-Include <ConsoleFormattingFeature[]>] [-Exclude <ConsoleFormattingFeature[]>] [-ErrorLayout <string>] [-LastOutputLimit <int>] [-LastOutputKey <string>] [-LastOutputCopyKey <string>] [-Force] [-NoBuiltIn] [-ProfileSnippet] [-Save] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Three ways to use ConsoleMonster output: Automatic: enable formatting, then use ordinary commands for known and registered types. Explicit: pipe any objects to Show-ConsoleTable to choose columns, a title and grouping, or to Show-ConsoleObject to explore their members. These commands do not change session formatting; Show-ConsoleObject -Mode Snapshot avoids interactive input in scripts. Native Format commands: FormatCommands styles direct console output while keeping PowerShell's column choices; it is included by default; use -Exclude FormatCommands to leave it native. You do not need both automatic and explicit formatting.

By default, Output, FormatCommands, Errors, Streams, ReadLine and LastOutput are enabled. LastOutput keeps the first objects of the last command that displayed any, so Get-ConsoleLastOutput can return them; Exclude LastOutput keeps nothing. Format-Table, Format-List and Format-Wide keep PowerShell's column choices and change only direct console output; pipelines, captures, files, jobs, remoting and transcripts remain native. Use Include to add opt-in features and Exclude to remove features from the default set. Prompt, Help, Progress and GridView require Include. ErrorLayout Compact opts into the compact error layout. Get-ConsoleFormatting reports what is enabled. Disable-ConsoleFormatting restores the session. In supported CI providers, the Errors feature also annotates displayed errors with a script position, including terminating errors; each output pipeline emits at most ten annotations and one overflow count.

Files, processes, services, structured records, commands, modules, history, IP addresses, volumes, versions, dictionaries and registered types get built-in or registered views. Explicit Show-Console commands remain available when you want to choose the view yourself. Custom Out-Default functions are kept unless Force is specified; Prompt does not replace oh-my-posh or Starship without Force.

## EXAMPLES

### EXAMPLE 1
```powershell
Enable-ConsoleFormatting; 'synthetic' | Get-Member -Name Length, Substring; Get-Command Get-Date | Format-Table Name, Source
```

Inspect members with the built-in view, while keeping an explicit native column selection

### EXAMPLE 2
```powershell
$formattingOptions = @{
    Include = @('GridView')
}
Enable-ConsoleFormatting @formattingOptions; Get-Process | Out-GridView -Title 'Choose processes' -OutputMode Single
```

Use the terminal grid where Out-GridView is unavailable; working native commands stay unchanged

### EXAMPLE 3
```powershell
Enable-ConsoleFormatting; Get-ChildItem; Get-Process | Select-Object -First 10
```

Turn it on for the session

### EXAMPLE 4
```powershell
Set-ConsoleTheme -Theme Dark;
$formattingOptions = @{
    Include = @('Prompt')
}
Enable-ConsoleFormatting @formattingOptions
```

Add a minimal themed shell prompt to the default formatting

### EXAMPLE 5
```powershell
$themeOptions = @{
    Theme = 'ColorBlindSafe'
}
Set-ConsoleTheme @themeOptions; Enable-ConsoleFormatting -ProfileSnippet
```

The lines to keep it on in every session with a colour-blind-safe theme (printed, never written to the profile)

### EXAMPLE 6
```powershell
$formattingOptions = @{
    Save = $true
    Include = @('Help', 'Progress')
}
Enable-ConsoleFormatting @formattingOptions
```

Keep these features for every session: afterwards the profile needs only Enable-ConsoleFormatting

### EXAMPLE 7
```powershell
$formattingOptions = @{
    Exclude = @('FormatCommands')
}
Enable-ConsoleFormatting @formattingOptions
```

Exclude native format command styling from the default set

### EXAMPLE 8
```powershell
$themeOptions = @{
    Theme = 'Light'
}
Set-ConsoleTheme @themeOptions;
$formattingOptions = @{
    Include = @('Streams')
}
Enable-ConsoleFormatting @formattingOptions; Write-Warning 'Disk space is low'; Write-Verbose 'Checking backup' -Verbose
```

Use the active theme for native stream messages, keeping PowerShell's prefixes and stream behaviour

### EXAMPLE 9
```powershell
$themeOptions = @{
    Theme = 'Dark'
}
Set-ConsoleTheme @themeOptions;
$formattingOptions = @{
    Include = @('ReadLine', 'Streams')
}
Enable-ConsoleFormatting @formattingOptions; Write-Progress -Activity 'Backup' -Status 'Copying archive.zip' -PercentComplete 42; Write-Progress -Activity 'Backup' -Completed
```

Theme the already loaded editor and native progress without replacing commands

### EXAMPLE 10
```powershell
Enable-ConsoleFormatting -LastOutputKey F9
```

Press F9 at the prompt to open the objects the last command displayed in the grid

### EXAMPLE 11
```powershell
Enable-ConsoleFormatting -Exclude LastOutput
```

Do not keep displayed objects

## PARAMETERS

### -ErrorLayout
Error detail: Compact, Standard or Detailed. Errors must be enabled.

```yaml
Type: String
Parameter Sets: Default
Aliases: None
Possible values: Compact, Standard, Detailed

Required: False
Position: named
Default value: Standard
Accept pipeline input: False
Accept wildcard characters: False
```

### -Exclude
Turns on the default set except these features, and disables any excluded feature already enabled. Cannot be combined with Feature.

```yaml
Type: ConsoleFormattingFeature[]
Parameter Sets: Default
Aliases: None
Possible values: None, Output, Errors, Progress, FormatCommands, Streams, Help, ReadLine, GridView, Prompt, LastOutput

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Force
Replaces an existing Out-Default function, Write-Progress alias, or an Out-GridView function/alias when the native grid is unavailable (Disable-ConsoleFormatting puts it back). A working native Out-GridView is always kept. Prompt requires Force to replace oh-my-posh or Starship.

```yaml
Type: SwitchParameter
Parameter Sets: Default
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -Include
Adds these opt-in features to the default set. Can be combined with Exclude, but not Feature.

```yaml
Type: ConsoleFormattingFeature[]
Parameter Sets: Default
Aliases: None
Possible values: None, Output, Errors, Progress, FormatCommands, Streams, Help, ReadLine, GridView, Prompt, LastOutput

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -LastOutputCopyKey
A PSReadLine key that copies what the last command showed, as Copy-ConsoleLastOutput does, and then returns to the line you were typing, for example F7. No key is bound by default. A key that already does something is left alone, with a warning. Disable-ConsoleFormatting removes the key.

```yaml
Type: String
Parameter Sets: Default
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -LastOutputKey
A PSReadLine key that opens the last displayed objects in the grid and then returns to the line you were typing, for example F9 or Alt+g. No key is bound by default. A key that already does something is left alone, with a warning. Disable-ConsoleFormatting removes the key.

```yaml
Type: String
Parameter Sets: Default
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -LastOutputLimit
How many objects of the last displayed output to keep for Get-ConsoleLastOutput. Later objects are counted, not kept. Without it the current limit stays. Exclude LastOutput keeps nothing.

```yaml
Type: Int32
Parameter Sets: Default
Aliases: None
Possible values:

Required: False
Position: named
Default value: 1000
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoBuiltIn
Only takes over the types registered with Register-ConsoleView, not the built-in ones (files, processes, services, dictionaries, Compare-Object results). The built-in views still pick the columns of Show-ConsoleTable and the other commands.

```yaml
Type: SwitchParameter
Parameter Sets: Default
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -ProfileSnippet
Prints the lines to add to your PowerShell profile so every session starts with ConsoleMonster's formatting, with the options you passed, and changes nothing: the profile is never edited and formatting is not enabled. Pipe them to Add-Content $PROFILE yourself if you want them.

```yaml
Type: SwitchParameter
Parameter Sets: Default
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -Save
Also writes the feature, error layout, last output and built-in view choices to the settings file. Later, Enable-ConsoleFormatting without any of them uses the saved choices. Enable-ConsoleFormatting -Save without them saves the default set.

```yaml
Type: SwitchParameter
Parameter Sets: Default
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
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

- [https://consolemonster.dev/powershell/commands/enable-consoleformatting/](https://consolemonster.dev/powershell/commands/enable-consoleformatting/)
