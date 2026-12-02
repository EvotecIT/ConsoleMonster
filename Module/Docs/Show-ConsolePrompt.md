---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/show-consoleprompt/
schema: 2.0.0
---
# Show-ConsolePrompt
## SYNOPSIS
Previews the ConsoleMonster shell prompt without installing it.

## SYNTAX
### __AllParameterSets
```powershell
Show-ConsolePrompt [-Preset <string>] [-Width <int>] [-AsWidget] [<CommonParameters>]
```

## DESCRIPTION
Previews the ConsoleMonster shell prompt without installing it.

## EXAMPLES

### EXAMPLE 1
```powershell
Show-ConsolePrompt -Preset *
```

Preview all built-in prompt presets

## PARAMETERS

### -AsWidget
Return the prompt widgets for composition or export.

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

### -Preset
A built-in preset. Use * to preview all presets, each under its name, or omit it to preview the current configuration.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Plain, Powerline, Diamond, *

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Width
The preview width in terminal columns. Zero uses the current output width.

```yaml
Type: Int32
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

- `ConsoleMonster.Widgets.ShellPrompt`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/show-consoleprompt/](https://consolemonster.dev/powershell/commands/show-consoleprompt/)
