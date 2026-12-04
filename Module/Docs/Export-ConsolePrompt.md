---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/export-consoleprompt/
schema: 2.0.0
---
# Export-ConsolePrompt
## SYNOPSIS
Writes the prompt configuration or a built-in preset as a prompt theme file to share.

## SYNTAX
### __AllParameterSets
```powershell
Export-ConsolePrompt [-Path] <string> [-Preset <string>] [-Title <string>] [-Description <string>] [-PassThru] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Writes JSON that Set-ConsolePrompt -Path and Show-ConsolePrompt -Path read. Without Preset, the file holds the effective configuration of this session. The parent directory must already exist; an existing file is replaced after ShouldProcess approval.

## EXAMPLES

### EXAMPLE 1
```powershell
Export-ConsolePrompt -Path ./team.prompt.json -WhatIf
```

Preview exporting the current prompt

### EXAMPLE 2
```powershell
$promptOptions = @{
    Preset = 'Developer'
    Path = './developer.prompt.json'
    WhatIf = $true
}
Export-ConsolePrompt @promptOptions
```

Preview exporting a preset as a starting point

## PARAMETERS

### -Description
A one-line description stored in the file.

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

### -PassThru
Returns the written file as a FileInfo. Without this switch the command produces no pipeline output.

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

### -Path
The literal .json destination.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Preset
A built-in preset to export instead of the current configuration.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Plain, Powerline, Diamond, Minimal, Focus, Timeline, Developer, Cloud

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Title
The theme name stored in the file. Defaults to the preset name or the file name.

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `System.IO.FileInfo`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/export-consoleprompt/](https://consolemonster.dev/powershell/commands/export-consoleprompt/)
