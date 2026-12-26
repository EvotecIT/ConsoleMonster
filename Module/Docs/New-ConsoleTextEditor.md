---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/new-consoletexteditor/
schema: 2.0.0
---
# New-ConsoleTextEditor
## SYNOPSIS
Creates a text editor for Show-ConsoleApp.

## SYNTAX
### __AllParameterSets
```powershell
New-ConsoleTextEditor [-Key] <string> [[-Label] <string>] [-Value <string>] [-Syntax <string>] [-LineNumbers] [-ReadOnly] [-Height <int>] [-IndentSize <int>] [-MaxLength <int>] [-Line <int>] [-Disabled] [-TabIndex <int>] [-OnChange <scriptblock>] [-ValidationMessage <string>] [<CommonParameters>]
```

## DESCRIPTION
The editor colours the text, wraps long lines, and has undo and redo, find and replace, go to a line, and selection with Shift and the arrows or the mouse. The app's state holds the text under the editor's key, with \n between lines. The app decides when and where to save.

Tab indents, so Shift+Tab leaves the editor. Ctrl+Z and Ctrl+Y undo and redo, Ctrl+F finds, F6 or Ctrl+H replaces, Ctrl+G goes to a line, Ctrl+A selects everything, Alt+C copies and Ctrl+X cuts. The footer shows the line and column, with a star after a change.

## EXAMPLES

### EXAMPLE 1
```powershell
$path = Join-Path ([IO.Path]::GetTempPath()) 'service.json'
Set-Content -Path $path -Value '{ "name": "web", "port": 8080 }'
$appOptions = @{
    Title = 'service.json'
    KeyBinding = [ordered]@{
        'Ctrl+S' = 'save', { param($State) Set-Content -Path $path -Value $State.Text -NoNewline }
    }
    Content = {
        $editorOptions = @{
            Key = 'Text'
            Label = 'service.json'
            Value = Get-Content -Path $path -Raw
            Syntax = 'json'
            LineNumbers = $true
        }
        New-ConsoleTextEditor @editorOptions
    }
}
Show-ConsoleApp @appOptions
```

Edit a configuration file and save it with Ctrl+S

### EXAMPLE 2
```powershell
$appOptions = @{
    Inline = $true
    PassThru = $true
    Content = { New-ConsoleTextEditor -Key 'Message' -Label 'Commit message' -Syntax 'markdown' -Height 6 }
}
(Show-ConsoleApp @appOptions).Message
```

Write a commit message below the prompt, without leaving the scrollback

### EXAMPLE 3
```powershell
$source = Get-Content -Path $PROFILE -Raw -ErrorAction SilentlyContinue
Show-ConsoleApp -Content { New-ConsoleTextEditor -Key 'Script' -Value $source -Syntax 'powershell' -LineNumbers -ReadOnly }
```

Show a script that can be searched but not changed

## PARAMETERS

### -Disabled
Disables editing and removes the input from keyboard focus traversal.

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

### -Height
Rows the editor asks for. A layout that gives it more room shows more.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: 12
Accept pipeline input: False
Accept wildcard characters: False
```

### -IndentSize
Spaces Tab inserts, up to the next stop. Zero inserts a tab character. Tabs already in the text stay.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: 4
Accept pipeline input: False
Accept wildcard characters: False
```

### -Key
Unique key in the application's state and final hashtable.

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

### -Label
Visible label; defaults to the name using the core control's labels.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Line
Line the caret starts on, counting from 1.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: 1
Accept pipeline input: False
Accept wildcard characters: False
```

### -LineNumbers
Shows line numbers beside the text.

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

### -MaxLength
Maximum text length in UTF-16 units. An edit past it is refused, never cut.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: 2147483647
Accept pipeline input: False
Accept wildcard characters: False
```

### -OnChange
Runs once per committed edit on the owning input thread. Receives param($Value, $State) and injected $Value, $State and $Control. State is a hashtable; add or assign keys to write back. Output is discarded. Retains closure variables.

```yaml
Type: ScriptBlock
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ReadOnly
Allows moving, selecting and finding, but no edits.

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

### -Syntax
Language to colour, such as powershell, csharp, json, yaml or markdown. Omit it for plain text.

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

### -TabIndex
Keyboard focus order. Equal values preserve layout declaration order.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: 0
Accept pipeline input: False
Accept wildcard characters: False
```

### -ValidationMessage
Initial validation text displayed below the input.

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

### -Value
Initial text; empty by default. Windows line ends become \n.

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

- `System.Management.Automation.PSObject`

## OUTPUTS

- `ConsoleMonster.Interactive.TextEditor`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/new-consoletexteditor/](https://consolemonster.dev/powershell/commands/new-consoletexteditor/)
