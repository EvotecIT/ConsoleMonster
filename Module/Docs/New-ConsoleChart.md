---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/new-consolechart/
schema: 2.0.0
---
# New-ConsoleChart
## SYNOPSIS
Creates one numeric chart representation from records or samples.

## SYNTAX
### __AllParameterSets
```powershell
New-ConsoleChart [[-InputObject] <psobject>] [-Type <ChartType>] [-WidgetId <string>] [-Unit <string>] [-Title <Object>] [-Property <Object[]>] [-Label <Object>] [-Height <Int32>] [-Minimum <Double>] [-Maximum <Double>] [-Role <ThemeToken>] [-Shape <BarShape>] [-Warning <Double>] [-Critical <Double>] [-NoLatest] [-Edges <double[]>] [-Labels <string[]>] [-Values <double[]>] [-ValueColumn <ColumnFormat>] [-CountColumn <ColumnFormat>] [-PercentColumn <ColumnFormat>] [-LabelColumn <ColumnFormat>] [-Content <scriptblock>] [-Series <Object[]>] [-NoValues] [-Signed] [-NoLegend] [-NoTotal] [-NoSwatches] [-ColorPassing] [-MaxLegendColumns <int>] [-Capacity <Int32>] [<CommonParameters>]
```

## DESCRIPTION
Type selects Bar, Stacked, Line, Scatter, Histogram or Sparkline. The shared C# Chart factory rejects options that do not apply to the selected kind. InputObject accepts chart records (Label and Value; Key, Label, Values and Role for series); Content emits the same records. For Bar, Histogram and Sparkline, -Property picks the number from ordinary objects and -Label (Bar only, default Name) their label. Plain numbers work for every kind but Stacked and Scatter; a Line chart draws them as one series. A dictionary gives a Line chart one series for each name. Use Update-Console for live changes.

## EXAMPLES

### EXAMPLE 1
```powershell
$servers = @(
    [pscustomobject]@{ Name = 'web01'; Cpu = 42 }
    [pscustomobject]@{ Name = 'web02'; Cpu = 27 }
)
$servers | New-ConsoleChart -Property Cpu -Label 'Name' -Unit '%' | Show-Console
```

Draw two bars from ordinary records. Property is a one-element array in this input mode. Its first entry selects Cpu, the numeric value for each bar. Label selects Name for the bar labels. The command returns a chart widget; Show-Console renders it outside a layout.

### EXAMPLE 2
```powershell
[pscustomobject] @{ Label = 'Cloudflare'; Value = 12 } | New-ConsoleChart -Type 'Bar' -Unit ' ms' | Show-Console
```

Show resolver latency

### EXAMPLE 3
```powershell
Get-ConsoleDemo -Slug 'license-usage' | Select-Object -ExpandProperty Source
Get-ConsoleDemo -Slug 'update-compliance' | Select-Object -ExpandProperty Source
Get-ConsoleDemo -Slug 'chart-table' | Select-Object -ExpandProperty Source
Get-ConsoleDemo -Slug 'disk-usage' | Select-Object -ExpandProperty Source
```

Read any of these gallery scripts to see New-ConsoleChart in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.

## PARAMETERS

### -Capacity
Retained Line, Scatter or Sparkline samples; omitted uses the selected kind default.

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

### -ColorPassing
Draws the Stacked passing share in the pass colour instead of the neutral one.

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

### -Content
A script block emitting the same records accepted by InputObject.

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

### -CountColumn
Stacked count-column settings.

```yaml
Type: ColumnFormat
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Critical
The critical threshold for Bar.

```yaml
Type: Double
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Edges
Strictly ascending Histogram bucket edges. Without them the chart divides the range of the values into even buckets.

```yaml
Type: Double[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Height
Plot rows; omitted uses the selected kind default.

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

### -InputObject
Records, numeric samples or a dictionary of labels to values/series.

```yaml
Type: PSObject
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: 0
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -Label
For Bar with -Property: the label property or expression; default Name.

```yaml
Type: Object
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: Name
Accept pipeline input: False
Accept wildcard characters: False
```

### -LabelColumn
Stacked legend-label settings.

```yaml
Type: ColumnFormat
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Labels
Sparkline point labels or Histogram bucket-edge labels, in sample or edge order.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Maximum
The upper numeric limit. Bar charts with a positive Maximum use a Line bar and full-width track, showing a percentage for 100 or value/whole otherwise.

```yaml
Type: Double
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaxLegendColumns
Maximum Stacked legend columns; zero fits the available width.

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

### -Minimum
The lower numeric limit.

```yaml
Type: Double
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoLatest
Hides the latest Sparkline value.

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

### -NoLegend
Hides the Stacked-chart legend.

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

### -NoSwatches
Leaves out the Stacked legend swatches, so an entry with a status shows only its coloured status symbol.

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

### -NoTotal
Leaves out the Stacked-chart total after the bar, for example when a panel title already gives it.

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

### -NoValues
Hides Bar-chart numeric value labels.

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

### -PercentColumn
Stacked percent-column settings.

```yaml
Type: ColumnFormat
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Property
One-element array for Bar, Histogram or Sparkline. Its first entry selects the numeric value from each input object. Supply a name, a pattern resolving to one property, or one calculated-property descriptor.

```yaml
Type: Object[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Role
The chart theme role.

```yaml
Type: ThemeToken
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Text, Muted, Subtle, Accent, Accent2, Pass, Fail, Warn, Info, Skip, Running, Pending, Border, Title, Header, Highlight, Surface, SurfaceAccent, Series1, Series2, Series3, Series4, Series5, Series6, Focus, Strong, Low, Critical, Gap

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Series
Initial Line/Scatter series names, or records with Key, Label, Role and Values.

```yaml
Type: Object[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Shape
The comparison bar shape, Block by default. A positive Bar Maximum selects Line with a track.

```yaml
Type: BarShape
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Block, Line

Required: False
Position: named
Default value: Block
Accept pipeline input: False
Accept wildcard characters: False
```

### -Signed
Shows signed Bar values on both sides of zero.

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

### -Title
The Sparkline caption shown before the trend.

```yaml
Type: Object
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Type
The numeric chart kind: Bar, Stacked, Line, Scatter, Histogram or Sparkline.

```yaml
Type: ChartType
Parameter Sets: __AllParameterSets
Aliases: Kind
Possible values: Bar, Stacked, Line, Scatter, Histogram, Sparkline

Required: False
Position: named
Default value: Bar
Accept pipeline input: False
Accept wildcard characters: False
```

### -Unit
The unit on numeric labels.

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

### -ValueColumn
Bar numeric-column settings.

```yaml
Type: ColumnFormat
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Values
Initial numeric samples for Histogram or Sparkline. A histogram skips samples without a value with a warning; a sparkline refuses them.

```yaml
Type: Double[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Warning
The warning threshold for Bar.

```yaml
Type: Double
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -WidgetId
The live identifier; omitted uses the selected kind default.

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

- `ConsoleMonster.Layout.IWidget`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/new-consolechart/](https://consolemonster.dev/powershell/commands/new-consolechart/)
