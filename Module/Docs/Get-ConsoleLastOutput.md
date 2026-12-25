---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/get-consolelastoutput/
schema: 2.0.0
---
# Get-ConsoleLastOutput
## SYNOPSIS
Returns the objects the last command displayed, without running it again.

## SYNTAX
### __AllParameterSets
```powershell
Get-ConsoleLastOutput [<CommonParameters>]
```

## DESCRIPTION
Enable-ConsoleFormatting keeps the original objects of the last command that displayed any, so you can sort, filter or browse them after they were shown. Pipe them to Show-ConsoleGrid or Show-ConsoleObject to open them, or to any other command.

What is kept
------------

Only objects shown at a local console prompt are kept, while the Output feature is on. A long view leaves rows out (+N more); they were sent to the prompt too, so they are kept. Objects styled by Format-Table, Format-List and Format-Wide are kept as they were before formatting. With the FormatCommands feature excluded those commands are PowerShell's own and count as commands that only draw a view. Errors, warnings, output that is assigned, redirected or captured, and the text of native programs that write to the terminal themselves are not. Commands that display nothing leave the previous objects in place, and so do commands that only draw a view, such as Show-ConsoleTable without -PassThru and Show-ConsoleGrid -OutputMode None. When you display these objects at the prompt again, the ones you display become the last output. A command stopped with Ctrl+C keeps the objects it had sent to the prompt, also when they were not drawn yet.

How long it is kept
------------------

The first 1000 objects are kept and the rest are counted; a warning says when some are missing. Enable-ConsoleFormatting -LastOutputLimit changes the limit and -Exclude LastOutput keeps nothing. The objects are released when another command displays its first object, when Disable-ConsoleFormatting turns the feature off, when the module is removed and when the session ends. They are the same objects, not copies, so a changed or disposed object is returned in its current state.

## EXAMPLES

### EXAMPLE 1
```powershell
Enable-ConsoleFormatting
Get-Process
Get-ConsoleLastOutput | Show-ConsoleGrid -OutputMode None
```

Browse the objects of the previous command in the grid

### EXAMPLE 2
```powershell
Get-ConsoleLastOutput | Where-Object WorkingSet64 -gt 200MB | Sort-Object WorkingSet64 -Descending
```

Filter what was just displayed

### EXAMPLE 3
```powershell
Get-ConsoleLastOutput | Show-ConsoleObject
```

Explore the members of the displayed objects

## PARAMETERS

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `System.Object`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/get-consolelastoutput/](https://consolemonster.dev/powershell/commands/get-consolelastoutput/)
