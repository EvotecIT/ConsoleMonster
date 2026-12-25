---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/invoke-consoledebugger/
schema: 2.0.0
---
# Invoke-ConsoleDebugger
## SYNOPSIS
Debugs a PowerShell script in a full-screen terminal view.

## SYNTAX
### File (Default)
```powershell
Invoke-ConsoleDebugger [-ScriptPath] <string> [-Parameters <hashtable>] [-ArgumentList <Object[]>] [-Breakpoint <int[]>] [-NoInitialStop] [-StopOnError] [-PassThru] [-NoMouse] [<CommonParameters>]
```

### ScriptBlock
```powershell
Invoke-ConsoleDebugger [-ScriptBlock] <scriptblock> [-Parameters <hashtable>] [-ArgumentList <Object[]>] [-Breakpoint <int[]>] [-NoInitialStop] [-StopOnError] [-PassThru] [-NoMouse] [<CommonParameters>]
```

## DESCRIPTION
Invoke-ConsoleDebugger runs a script file or script block and stops before its first statement. The screen shows the source with the line about to run, the variables of the selected stack frame, the call stack, the breakpoints and the script's output. It needs only a terminal, so it works over SSH and on Server Core.

Keys
----

The function keys are the ones Visual Studio Code uses, and the letters are for terminals that keep function keys to themselves. F5 or c continues, F10 or v steps over, F11 or s steps into, Shift+F11 or o steps out, and Shift+F5 or q stops the script. F9 or b sets a breakpoint, Shift+F9 or B gives it a condition, F6 or p pauses a running script, and F7 or e stops where an error is thrown. A colon goes to the expression line, which runs PowerShell in the scope where the script stopped. Escape leaves.

Where the script runs
---------------------

The script runs in a session of its own, in the current folder. It loads modules as usual but does not see variables, functions or aliases defined in your session, and cannot change them. Pass what it needs with Parameters or ArgumentList. Read-Host, Get-Credential and mandatory parameters ask in a dialog.

Without a terminal
------------------

Redirected output, CI and non-interactive sessions print the source once with its breakpoints marked. The script does not run, and a warning says so. Scripted input, such as a test supplies, counts as a terminal, so the script can run there.

## EXAMPLES

### EXAMPLE 1
```powershell
Invoke-ConsoleDebugger ./deploy.ps1 -Parameters @{ Server = 'web01'; Retries = 3 }
```

Debug a script with parameters

### EXAMPLE 2
```powershell
Invoke-ConsoleDebugger ./deploy.ps1 -Breakpoint 42 -NoInitialStop -StopOnError
```

Run to a line, and stop where an error is thrown

### EXAMPLE 3
```powershell
$totals = Invoke-ConsoleDebugger -PassThru -ArgumentList 5 -ScriptBlock {
    param($Count)
    foreach ($i in 1..$Count) { $i * $i }
}
```

Debug a script block and keep its output

## PARAMETERS

### -ArgumentList
Arguments passed to the script by position.

```yaml
Type: Object[]
Parameter Sets: File, ScriptBlock
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Breakpoint
Lines to stop at. A line that never runs, such as a comment, moves to the next one that does. Add conditions on the screen.

```yaml
Type: Int32[]
Parameter Sets: File, ScriptBlock
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoInitialStop
Runs until a breakpoint, an error with StopOnError, or a pause, instead of stopping before the first statement.

```yaml
Type: SwitchParameter
Parameter Sets: File, ScriptBlock
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoMouse
Disables optional terminal mouse reporting while retaining keyboard operation.

```yaml
Type: SwitchParameter
Parameter Sets: File, ScriptBlock
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -Parameters
The script's parameters, by name. Values keep their type.

```yaml
Type: Hashtable
Parameter Sets: File, ScriptBlock
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -PassThru
Returns what the script wrote to the pipeline, after the debugger closes. Only the last run counts, up to the point where it ended.

```yaml
Type: SwitchParameter
Parameter Sets: File, ScriptBlock
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -ScriptBlock
The script block to debug. A block from a saved script shows that whole file.

```yaml
Type: ScriptBlock
Parameter Sets: ScriptBlock
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ScriptPath
The script file to debug.

```yaml
Type: String
Parameter Sets: File
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -StopOnError
Stops where an error is thrown, also when the script catches it. F7 or e changes it on the screen.

```yaml
Type: SwitchParameter
Parameter Sets: File, ScriptBlock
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

- `System.Management.Automation.PSObject`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/invoke-consoledebugger/](https://consolemonster.dev/powershell/commands/invoke-consoledebugger/)
