---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/invoke-consoleshell/
schema: 2.0.0
---
# Invoke-ConsoleShell
## SYNOPSIS
Starts a PowerShell session that keeps everything the last command showed, so you can copy it as text.

## SYNTAX
### __AllParameterSets
```powershell
Invoke-ConsoleShell [-LineLimit <int>] [-NoProfile] [<CommonParameters>]
```

## DESCRIPTION
Copy-ConsoleLastOutput and Get-ConsoleLastOutput -AsText normally return what passed through PowerShell. In this session they return what the terminal showed, so warnings, Write-Host and programs such as git and dotnet are included. Type exit to return to the session you came from.

What is kept
------------

The text of the last command that showed anything, as it looked when the command ended: a progress line that was redrawn counts once, text that was erased is gone, and a line that wrapped at the edge is one line again. Full-screen programs such as vim leave nothing. A command that replaces your prompt may keep the upper lines of the new prompt once. Your input is not kept, except where the terminal echoes it to a running program. The text stays in memory, is replaced when another command shows something and is gone when the session ends. Nothing is written to disk. Use Invoke-ConsoleRecording to record a session to a file.

The session
-----------

It is a new process of the same PowerShell in the current folder. It runs your profile, but does not see variables, functions or modules of the session you came from. To start every terminal this way, add the command to the terminal's own settings rather than to your profile, which the new session runs as well. $LASTEXITCODE holds the session's exit code afterwards.

What it needs
-------------

A terminal and PSReadLine, which PowerShell loads itself in a terminal. Windows needs Windows 10 version 1809 or later.

## EXAMPLES

### EXAMPLE 1
```powershell
Invoke-ConsoleShell
git status
Copy-ConsoleLastOutput
```

Copy the output of a native program

### EXAMPLE 2
```powershell
Invoke-ConsoleShell -LineLimit 50000
```

Keep longer output

## PARAMETERS

### -LineLimit
How many lines to keep of one command's output, counted as rows of the terminal. Of longer output the last lines are kept.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: 10000
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoProfile
Starts the session without your profile.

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `System.Void`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/invoke-consoleshell/](https://consolemonster.dev/powershell/commands/invoke-consoleshell/)
