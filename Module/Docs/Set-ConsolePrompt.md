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
### __AllParameterSets
```powershell
Set-ConsolePrompt [-Preset <string>] [-Style <PromptStyle>] [-Layout <PromptLayout>] [-Left <string[]>] [-Right <string[]>] [-Transient <string[]>] [-Hints] [-ShellIntegration] [-Segments <hashtable>] [-Save] [<CommonParameters>]
```

## DESCRIPTION
Changes the effective settings for this PowerShell session. Enable-ConsoleFormatting -Include Prompt installs the prompt. With Save, the configuration is also written to the Prompt section of the settings file.

## EXAMPLES

### EXAMPLE 1
```powershell
Set-ConsolePrompt -Preset Powerline -Save
```

Use a two-line prompt preset

## PARAMETERS

### -Hints
Enable or disable contextual command hints.

```yaml
Type: SwitchParameter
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
Whether the input marker shares the first line.

```yaml
Type: PromptLayout
Parameter Sets: __AllParameterSets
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
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Preset
Use Plain, Powerline or Diamond as the starting configuration.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Plain, Powerline, Diamond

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
Parameter Sets: __AllParameterSets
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
Parameter Sets: __AllParameterSets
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
Parameter Sets: __AllParameterSets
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
Parameter Sets: __AllParameterSets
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
Parameter Sets: __AllParameterSets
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
Parameter Sets: __AllParameterSets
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
