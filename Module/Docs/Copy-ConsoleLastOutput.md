---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/copy-consolelastoutput/
schema: 2.0.0
---
# Copy-ConsoleLastOutput
## SYNOPSIS
Copies what the last command showed to the clipboard as plain text, without running it again.

## SYNTAX
### __AllParameterSets
```powershell
Copy-ConsoleLastOutput [<CommonParameters>]
```

## DESCRIPTION
Enable-ConsoleFormatting keeps what the last command showed at the prompt: ConsoleMonster's views as they were drawn, PowerShell's own tables, and errors. This command copies it in the same order, without colours, trailing spaces and surrounding blank lines, ready for a ticket or a chat. Copying shows one line that says how much was copied and leaves the last output as it is.

What is not copied
------------------

Text that goes to the terminal without passing through the pipeline: warnings, Write-Host, Write-ConsoleText and native programs that write to the terminal themselves. Pass a native program's text through the pipeline to keep it, for example git status | Write-Output, or start a session with Invoke-ConsoleShell, where everything the terminal showed is copied. Get-ConsoleLastOutput explains what is kept and for how long; -LastOutputLimit of Enable-ConsoleFormatting also limits the objects PowerShell draws itself.

Where it goes
-------------

The clipboard of this computer: the Windows clipboard, pbcopy on macOS, and wl-copy or xclip on Linux. Over SSH the text is sent to your terminal, which puts it on the clipboard of the computer you sit at if it supports OSC 52 and allows it. The terminal does not confirm this.

## EXAMPLES

### EXAMPLE 1
```powershell
Enable-ConsoleFormatting
Get-Item ./README.md, ./missing.txt
Copy-ConsoleLastOutput
```

Copy the table and the error of the previous command

### EXAMPLE 2
```powershell
Enable-ConsoleFormatting -LastOutputCopyKey F7
```

Copy with a key while you type the next command

## PARAMETERS

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `System.Void`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/copy-consolelastoutput/](https://consolemonster.dev/powershell/commands/copy-consolelastoutput/)
