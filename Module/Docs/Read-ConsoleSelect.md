---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/read-consoleselect/
schema: 2.0.0
---
# Read-ConsoleSelect
## SYNOPSIS
Prompts for a selection and returns the selected objects.

## SYNTAX
### Single (Default)
```powershell
Read-ConsoleSelect [[-Title] <string>] [[-Choices] <Object[]>] [-Default <Object>] [-NoSummary] [-Display <Object>] [-GroupBy <Object>] [-Describe <Object>] [-Badge <Object>] [-Hotkey <Object>] [-DisabledReason <scriptblock>] [-Preview <scriptblock>] [-PageSize <int>] [-Description <string>] [-ParameterName <string>] [-Mode <InteractionMode>] [<CommonParameters>]
```

### Multiple
```powershell
Read-ConsoleSelect [[-Title] <string>] [[-Choices] <Object[]>] -Multiple [-Default <Object>] [-NoSummary] [-Minimum <Int32>] [-Maximum <Int32>] [-Collapsed] [-Display <Object>] [-GroupBy <Object>] [-Describe <Object>] [-Badge <Object>] [-Hotkey <Object>] [-DisabledReason <scriptblock>] [-Preview <scriptblock>] [-PageSize <int>] [-Description <string>] [-ParameterName <string>] [-Mode <InteractionMode>] [<CommonParameters>]
```

## DESCRIPTION
Typing filters the list (fuzzy, matches highlighted). Choices can be grouped (-GroupBy), described (-Describe, shown for the focused choice), tagged (-Badge), picked by a key (-Hotkey; '/' then filters), disabled with a reason (-DisabledReason) and previewed (-Preview, beside the list when the window is wide). The selected objects are returned. In remoting and the ISE the choices are numbered and the host reads the answer.

The default title is "Choose one" for a single selection and "Choose items" with -Multiple. Use -NoSummary to omit the confirmation text after a successful selection.

## EXAMPLES

### EXAMPLE 1
```powershell
$servers = @(
    [pscustomobject]@{ Name = 'web01'; Region = 'East'; Status = 'Pass' }
    [pscustomobject]@{ Name = 'web02'; Region = 'West'; Status = 'Warn' }
)
$selectOptions = @{
    Title = 'Server to inspect'
    Display = 'Name'
    Describe = 'Status'
    GroupBy = 'Region'
}
$server = $servers | Read-ConsoleSelect @selectOptions
```

Pick an object from a small inventory

### EXAMPLE 2
```powershell
$selectOptions = @{
    Title = 'Environment'
    Choices = @('Production', 'Staging', 'Lab')
    Default = 'Staging'
}
$environment = Read-ConsoleSelect @selectOptions
```

Choose from strings with a default

### EXAMPLE 3
```powershell
$checks = Read-ConsoleSelect -Choices 'DNS', 'TLS', 'HTTP' -Multiple -NoSummary
```

Choose checks and omit the confirmation text

### EXAMPLE 4
```powershell
Get-ConsoleDemo -Slug 'prompt-tour' | Select-Object -ExpandProperty Source
```

Read the gallery script to see Read-ConsoleSelect in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.

## PARAMETERS

### -Badge
Short right-aligned text per choice: a property name or a scriptblock.

```yaml
Type: Object
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Choices
The choices: any objects (strings, services, records). The chosen objects themselves are returned.

```yaml
Type: Object[]
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: 1
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -Collapsed
Starts with every group collapsed.

```yaml
Type: SwitchParameter
Parameter Sets: Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -Default
The default: one of the choices, or its displayed text. With -Multiple also several, or a script block that picks them ({ $_ -eq 'dev' }). Any other default is an error.

```yaml
Type: Object
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Describe
A sentence for the focused choice: a property name or a scriptblock.

```yaml
Type: Object
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Description
Help text under the question.

```yaml
Type: String
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -DisabledReason
Returns why a choice is unavailable ($_ is the choice), or nothing when it is available.

```yaml
Type: ScriptBlock
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Display
What to show for a choice: a property name or a scriptblock ($_ is the choice). Default: the choice as text.

```yaml
Type: Object
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -GroupBy
The group heading of a choice: a property name or a scriptblock.

```yaml
Type: Object
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Hotkey
A key that picks a choice directly: a property name or a scriptblock returning a letter.

```yaml
Type: Object
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Maximum
The most choices accepted.

```yaml
Type: Int32
Parameter Sets: Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Minimum
The fewest choices accepted.

```yaml
Type: Int32
Parameter Sets: Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Mode
Forces how to ask: Rich (in-place prompt), Line (question and typed answer), Accessible (numbered, no redraws) or None (use the default or fail).

```yaml
Type: InteractionMode
Parameter Sets: Single, Multiple
Aliases: None
Possible values: Rich, Line, Accessible, None, Snapshot

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Multiple
Allows multiple answers; Default supplies initial selected choices.

```yaml
Type: SwitchParameter
Parameter Sets: Multiple
Aliases: None
Possible values:

Required: True
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoSummary
Omits the confirmation text after a successful selection. The selected objects are still returned.

```yaml
Type: SwitchParameter
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: $false
Accept pipeline input: False
Accept wildcard characters: False
```

### -PageSize
The preferred number of visible rows.

```yaml
Type: Int32
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: 0
Accept pipeline input: False
Accept wildcard characters: False
```

### -ParameterName
The parameter of your script that supplies this value without a prompt (named in the non-interactive error, for example -Domain).

```yaml
Type: String
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Preview
Content for the preview pane ($_ is the focused choice): text, rich text, a widget, or an object shown as a list.

```yaml
Type: ScriptBlock
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Title
The prompt displayed above the choices.

```yaml
Type: String
Parameter Sets: Single, Multiple
Aliases: None
Possible values:

Required: False
Position: 0
Default value: Choose one (Single) or Choose items (Multiple)
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.Object[]`

## OUTPUTS

- `None`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/read-consoleselect/](https://consolemonster.dev/powershell/commands/read-consoleselect/)
