---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/new-consoletable/
schema: 2.0.0
---
# New-ConsoleTable
## SYNOPSIS
Creates a console table from pipeline objects.

## SYNTAX
### Objects (Default)
```powershell
New-ConsoleTable [[-InputObject] <psobject[]>] [-Property <Object[]>] [-GroupBy <Object>] [-ShowTotals] [-CardsBelow <int>] [-NoSort] [-Wrap] [-ShowGroupColumn] [-StatusProperty <string>] [-Title <Object>] [-Caption <Object>] [-Border <TableBorder>] [-NoHeaderSeparator] [-Expand] [-MaxRows <int>] [<CommonParameters>]
```

### Live
```powershell
New-ConsoleTable [[-WidgetId] <string>] [[-InputObject] <psobject[]>] -Live [-Property <Object[]>] [-GroupBy <Object>] [-ShowTotals] [-CardsBelow <int>] [-NoSort] [-Wrap] [-ShowGroupColumn] [-StatusProperty <string>] [-Title <Object>] [-Caption <Object>] [-Border <TableBorder>] [-NoHeaderSeparator] [-Expand] [-KeyProperty <string>] [-Table <Table>] [-MaxRows <int>] [-SortColumn <Object>] [-Filter <string>] [-Descending] [<CommonParameters>]
```

### Bind
```powershell
New-ConsoleTable -Bind <scriptblock> [-Property <Object[]>] [-GroupBy <Object>] [-ShowTotals] [-CardsBelow <int>] [-NoSort] [-Wrap] [-ShowGroupColumn] [-StatusProperty <string>] [-Title <Object>] [-Caption <Object>] [-Border <TableBorder>] [-NoHeaderSeparator] [-Expand] [-MaxRows <int>] [<CommonParameters>]
```

## DESCRIPTION
Columns come from -Property or from the first object's properties (or hashtable keys). Property descriptors accept presenter names or configured C# ICellPresenter instances. Columns size to their content, numbers are right-aligned, long values wrap. A -StatusProperty column shows status markers (pass, fail, warn...) as the row's one colour signal.

## EXAMPLES

### EXAMPLE 1
```powershell
@(
    [pscustomobject]@{ Name = 'web01'; Status = 'Pass'; Region = 'East' }
    [pscustomobject]@{ Name = 'web02'; Status = 'Warn'; Region = 'West' }
) | New-ConsoleTable -Property Name, Status, Region -StatusProperty 'Status' -Title 'Servers' | Show-Console
```

Build a table widget from two server records and display it. Property orders the columns. StatusProperty maps the values in Status to markers. A dashboard or layout can consume the same widget in its Content block.

### EXAMPLE 2
```powershell
$items = @(
    [pscustomobject]@{ Name = 'web01'; Status = 'Pass' }
    [pscustomobject]@{ Name = 'web02'; Status = 'Warn' }
)
Show-ConsoleApp -Content {
    New-ConsoleTextInput -Key Query
    $tableOptions = @{
        Bind = { $items | Where-Object Name -Like "*$($State.Query)*" }
        Property = @('Name', 'Status')
        StatusProperty = 'Status'
    }
    New-ConsoleTable @tableOptions
}
```

Filter rows as the app's Query field changes. New-ConsoleTextInput writes to the state key named Query. The Bind script block reads that key from the current $State hashtable and emits matching records, which the table turns into rows. Start with an empty query to see both rows, then type web02.

### EXAMPLE 3
```powershell
Get-ConsoleDemo -Slug 'server-estate' | Select-Object -ExpandProperty Source
Get-ConsoleDemo -Slug 'live-filter' | Select-Object -ExpandProperty Source
```

Read any of these gallery scripts to see New-ConsoleTable in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.

## PARAMETERS

### -Bind
Application-dependent object producer. Receives param($State) and injected $State as a native hashtable on the owning input thread. Emit objects, not widgets; columns and formatting use the same builder as ordinary tables.

```yaml
Type: ScriptBlock
Parameter Sets: Bind
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Border
Border: Rounded, Square, Double, Minimal or None.

```yaml
Type: TableBorder
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values: Rounded, Square, Double, Minimal, None, Rule

Required: False
Position: named
Default value: Rounded
Accept pipeline input: False
Accept wildcard characters: False
```

### -Caption
A muted caption below the table.

```yaml
Type: Object
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -CardsBelow
Uses cards below this width; zero keeps a grid.

```yaml
Type: Int32
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values:

Required: False
Position: named
Default value: 60
Accept pipeline input: False
Accept wildcard characters: False
```

### -Descending
For Live, sorts larger values first.

```yaml
Type: SwitchParameter
Parameter Sets: Live
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -Expand
Fill the available width. The text columns share the spare width in proportion to their widths, while number, date and status columns keep their natural width; a column hashtable's Weight (or Flexible) decides the share instead, and Width or MaxWidth holds.

```yaml
Type: SwitchParameter
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -Filter
Only displays rows whose cell values match every literal word before formatting, ignoring case. The live table retains hidden rows.

```yaml
Type: String
Parameter Sets: Live
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -GroupBy
Groups rows by a property or script block. In a live table, rows added later join their group, and a changed row moves when it brings another value.

```yaml
Type: Object
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -InputObject
The objects to show, one row each.

```yaml
Type: PSObject[]
Parameter Sets: Objects, Live
Aliases: None
Possible values:

Required: False
Position: 0
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -KeyProperty
For Live, the input property used as the stable row key; omitted uses the first column.

```yaml
Type: String
Parameter Sets: Live
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Live
Creates a keyed live table using the same column and row configuration.

```yaml
Type: SwitchParameter
Parameter Sets: Live
Aliases: None
Possible values:

Required: True
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaxRows
For Live, keeps this many recent rows; zero keeps all.

```yaml
Type: Int32
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values:

Required: False
Position: named
Default value: 0
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoHeaderSeparator
Underline the header instead of drawing a separator row under it.

```yaml
Type: SwitchParameter
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoSort
Keeps groups in input order.

```yaml
Type: SwitchParameter
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -Property
Property names, patterns or column hashtables to show, in order. Patterns such as Disk* expand when there are input objects; a live table that starts empty needs the exact names. Besides Name and Expression, a column hashtable takes Header, Alignment (Align), Width, MinWidth, MaxWidth, Priority, Key, Flexible, Weight, Overflow, MaxLines, Presenter, Unit, Aggregate, Highlight and FormatString (Format). FailAbove, WarnAbove, PassAbove, FailBelow, WarnBelow and PassBelow colour a number by threshold, and Role takes rules such as @{ Equals = 'Stopped'; Role = 'Fail' }. To decide the colour in a script, return markup from Expression and set Markup = $true.

```yaml
Type: Object[]
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: True
```

### -ShowGroupColumn
Keeps the grouping property in the table columns.

```yaml
Type: SwitchParameter
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -ShowTotals
Adds totals for numeric columns.

```yaml
Type: SwitchParameter
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -SortColumn
For Live, the column index or header used for sorting.

```yaml
Type: Object
Parameter Sets: Live
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -StatusProperty
A property whose values are statuses (pass/fail/warn/skip/running).

```yaml
Type: String
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Table
For Live, a table model supplying columns and presentation options. Presentation parameters given beside it override the model.

```yaml
Type: Table
Parameter Sets: Live
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Title
A title above the table.

```yaml
Type: Object
Parameter Sets: Objects, Live, Bind
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -WidgetId
The live widget identifier; default table.

```yaml
Type: String
Parameter Sets: Live
Aliases: None
Possible values:

Required: False
Position: 0
Default value: table
Accept pipeline input: False
Accept wildcard characters: False
```

### -Wrap
Wraps long cell values without limiting their line count.

```yaml
Type: SwitchParameter
Parameter Sets: Objects, Live, Bind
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

- `System.Management.Automation.PSObject[]`

## OUTPUTS

- `ConsoleMonster.Widgets.Table`
- `ConsoleMonster.Interactive.AppBinding`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/new-consoletable/](https://consolemonster.dev/powershell/commands/new-consoletable/)
