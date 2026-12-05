---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/new-consoledocumentviewer/
schema: 2.0.0
---
# New-ConsoleDocumentViewer
## SYNOPSIS
Creates a document viewer for a region of Show-ConsoleApp.

## SYNTAX
### Markdown (Default)
```powershell
New-ConsoleDocumentViewer [-Key] <string> [[-Label] <string>] -Markdown <string> [-Height <int>] [-Disabled] [-TabIndex <int>] [-OnChange <scriptblock>] [-ValidationMessage <string>] [<CommonParameters>]
```

### Widget
```powershell
New-ConsoleDocumentViewer [-Key] <string> [[-Label] <string>] -Widget <IWidget> [-Height <int>] [-Disabled] [-TabIndex <int>] [-OnChange <scriptblock>] [-ValidationMessage <string>] [<CommonParameters>]
```

### Parts
```powershell
New-ConsoleDocumentViewer [-Key] <string> [[-Label] <string>] -Parts <IDictionary> [-Height <int>] [-Disabled] [-TabIndex <int>] [-OnChange <scriptblock>] [-ValidationMessage <string>] [<CommonParameters>]
```

## DESCRIPTION
Browse a widget or Markdown with a pinned heading path, an outline when there is room, folding headings, and find. Named parts appear as tabs. Alt+Down/Up changes panes inside the viewer, and Tab moves to the next app control. Use [ and ] to select a link, Enter to follow it, and Alt+Left/Right to go back and forward. The state value is the current heading title, or null before a heading.

## EXAMPLES

### EXAMPLE 1
```powershell
$runbook = "# Health" + [Environment]::NewLine + "Check the dashboard first."
Show-ConsoleApp -Content {
    New-ConsoleDocumentViewer -Key runbook -Markdown $runbook
    New-ConsoleButton -Key refresh -Label 'Refresh'
}
```

Put a runbook alongside other app controls.

## PARAMETERS

### -Disabled
Disables editing and removes the input from keyboard focus traversal.

```yaml
Type: SwitchParameter
Parameter Sets: Markdown, Widget, Parts
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -Height
Natural visible content rows.

```yaml
Type: Int32
Parameter Sets: Markdown, Widget, Parts
Aliases: None
Possible values:

Required: False
Position: named
Default value: 20
Accept pipeline input: False
Accept wildcard characters: False
```

### -Key
Unique key in the application's state and final hashtable.

```yaml
Type: String
Parameter Sets: Markdown, Widget, Parts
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
Parameter Sets: Markdown, Widget, Parts
Aliases: None
Possible values:

Required: False
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Markdown
Markdown source. Headings become outline entries and foldable sections.

```yaml
Type: String
Parameter Sets: Markdown
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -OnChange
Runs once per committed edit on the owning input thread. Receives param($Value, $State) and injected $Value, $State and $Control. State is a hashtable; add or assign keys to write back. Output is discarded. Retains closure variables.

```yaml
Type: ScriptBlock
Parameter Sets: Markdown, Widget, Parts
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Parts
A dictionary from tab title to Markdown text or a widget. Use an ordered dictionary to set tab order.

```yaml
Type: IDictionary
Parameter Sets: Parts
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TabIndex
Keyboard focus order. Equal values preserve layout declaration order.

```yaml
Type: Int32
Parameter Sets: Markdown, Widget, Parts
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
Parameter Sets: Markdown, Widget, Parts
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Widget
A widget to browse, such as a view returned by Show-Console -AsWidget.

```yaml
Type: IWidget
Parameter Sets: Widget
Aliases: None
Possible values:

Required: True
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

- `ConsoleMonster.Interactive.DocumentViewer`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/new-consoledocumentviewer/](https://consolemonster.dev/powershell/commands/new-consoledocumentviewer/)
