---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/import-consoleprompt/
schema: 2.0.0
---
# Import-ConsolePrompt
## SYNOPSIS
Reads an oh-my-posh JSON theme and writes it as a ConsoleMonster prompt theme file.

## SYNTAX
### __AllParameterSets
```powershell
Import-ConsolePrompt [-Path] <string> [-OutFile <string>] [-Title <string>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Segments with a ConsoleMonster equivalent keep their side, order and colours, along with the options that map: path style, Git counts and stash, the duration threshold and the time format. A trailing line holding only literal text becomes the input marker, and tooltips become command hints. The result lists in Notes everything that was left out or approximated, such as segment text templates and segments without an equivalent. The command does not change the session; use Show-ConsolePrompt -Path to preview the result and Set-ConsolePrompt -Path to use it.

## EXAMPLES

### EXAMPLE 1
```powershell
# Requires an oh-my-posh JSON theme file.
$result = Import-ConsolePrompt -Path ./mytheme.omp.json
$result.Notes
Show-ConsolePrompt -Path $result.Path
```

Read an oh-my-posh theme, check what changed and preview it

## PARAMETERS

### -OutFile
The destination prompt theme. Defaults to the source directory and base name with .prompt.json, dropping a trailing .omp: mytheme.omp.json becomes mytheme.prompt.json. The source file cannot be overwritten.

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

### -Path
A literal oh-my-posh .json theme file. YAML and TOML themes are not read.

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

### -Title
The theme name stored in the file. Defaults to the source file name.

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

- `System.Management.Automation.PSObject`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/import-consoleprompt/](https://consolemonster.dev/powershell/commands/import-consoleprompt/)
