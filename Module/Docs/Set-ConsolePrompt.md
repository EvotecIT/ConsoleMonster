---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/set-consoleprompt/
schema: 2.0.0
---
# Set-ConsolePrompt
## SYNOPSIS
Sets the shell prompt's presentation and segments.

## SYNTAX
### Preset (Default)
```powershell
Set-ConsolePrompt [-Preset <string>] [-Marker <string>] [-Style <PromptStyle>] [-Layout <PromptLayout>] [-Left <string[]>] [-Right <string[]>] [-Transient <string[]>] [-Hints] [-ShellIntegration] [-Segments <hashtable>] [-Save] [<CommonParameters>]
```

### Path
```powershell
Set-ConsolePrompt -Path <string> [-Marker <string>] [-Style <PromptStyle>] [-Layout <PromptLayout>] [-Left <string[]>] [-Right <string[]>] [-Transient <string[]>] [-Hints] [-ShellIntegration] [-Segments <hashtable>] [-Save] [<CommonParameters>]
```

## DESCRIPTION
Changes the effective settings for this PowerShell session. Enable-ConsoleFormatting -Include Prompt installs the prompt. With Save, the configuration is also written to the Prompt section of the settings file. Start from a built-in preset or a prompt theme file; other parameters change only what they name.

## EXAMPLES

### EXAMPLE 1
```powershell
Set-ConsolePrompt -Preset Powerline -Save
```

Use a two-line prompt preset

### EXAMPLE 2
```powershell
# Requires a prompt theme file, such as one written by Export-ConsolePrompt or Import-ConsolePrompt.
Set-ConsolePrompt -Path ./team.prompt.json -Marker '$'
```

Use a shared prompt theme file with a different marker

## PARAMETERS

### -Hints
Enable or disable contextual command hints.

```yaml
Type: SwitchParameter
Parameter Sets: Preset, Path
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Layout
Whether the input marker shares the first line.

```yaml
Type: PromptLayout
Parameter Sets: Preset, Path
Aliases: None
Possible values: Compact, TwoLine

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Left
The names of segments on the left.

```yaml
Type: String[]
Parameter Sets: Preset, Path
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Marker
The input marker, up to eight characters. Terminals that cannot draw it show >.

```yaml
Type: String
Parameter Sets: Preset, Path
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Path
A literal prompt theme JSON file to start from.

```yaml
Type: String
Parameter Sets: Path
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Preset
A built-in preset to start from. Every preset takes its colours from the active theme.

```yaml
Type: String
Parameter Sets: Preset
Aliases: None
Possible values: Plain, Powerline, Diamond, Minimal, Focus, Timeline, Developer, Cloud

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Right
The names of segments on the right.

```yaml
Type: String[]
Parameter Sets: Preset, Path
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Save
Save the prompt configuration to the ConsoleMonster settings file.

```yaml
Type: SwitchParameter
Parameter Sets: Preset, Path
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Segments
A hashtable of segment names and their option hashtables.

```yaml
Type: Hashtable
Parameter Sets: Preset, Path
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ShellIntegration
Enable or disable terminal marks and current-directory integration.

```yaml
Type: SwitchParameter
Parameter Sets: Preset, Path
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Style
Presentation of the selected segments.

```yaml
Type: PromptStyle
Parameter Sets: Preset, Path
Aliases: None
Possible values: Plain, Powerline, Diamond

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Transient
Segments to keep after accepting input. An empty array keeps only the input marker. Null disables transient prompts.

```yaml
Type: String[]
Parameter Sets: Preset, Path
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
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

- [https://consolemonster.dev/powershell/commands/set-consoleprompt/](https://consolemonster.dev/powershell/commands/set-consoleprompt/)
