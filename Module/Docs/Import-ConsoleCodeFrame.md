---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/import-consolecodeframe/
schema: 2.0.0
---
# Import-ConsoleCodeFrame
## SYNOPSIS
Recovers the embedded source from a ConsoleMonster SVG code frame.

## SYNTAX
### __AllParameterSets
```powershell
Import-ConsoleCodeFrame [-Path] <string> [<CommonParameters>]
```

## DESCRIPTION
Returns the original Source, Language, FirstLine and LastLine. The SVG is read as data and the recovered source is never executed.

## EXAMPLES

### EXAMPLE 1
```powershell
(Import-ConsoleCodeFrame -Path ./function.svg).Source
```

Recover the source of a code frame

## PARAMETERS

### -Path
The literal path to an SVG containing ConsoleMonster source metadata.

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `ConsoleMonster.Export.CodeFrameSource`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/import-consolecodeframe/](https://consolemonster.dev/powershell/commands/import-consolecodeframe/)
