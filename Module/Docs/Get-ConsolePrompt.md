---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/get-consoleprompt/
schema: 2.0.0
---
# Get-ConsolePrompt
## SYNOPSIS
Gets the prompt configuration or the most recent segment observations.

## SYNTAX
### __AllParameterSets
```powershell
Get-ConsolePrompt [-Segment] [<CommonParameters>]
```

## DESCRIPTION
Gets the prompt configuration or the most recent segment observations.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-ConsolePrompt -Segment | Sort-Object -Property Duration -Descending
```

Check the most recent segment values and probe timings

## PARAMETERS

### -Segment
Report each observed segment's last value, probe duration, age and staleness.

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `ConsoleMonster.Prompts.PromptConfiguration`
- `ConsoleMonster.Prompts.PromptSegmentReading`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/get-consoleprompt/](https://consolemonster.dev/powershell/commands/get-consoleprompt/)
