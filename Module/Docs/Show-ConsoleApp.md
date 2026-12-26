---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/show-consoleapp/
schema: 2.0.0
---
# Show-ConsoleApp
## SYNOPSIS
Runs native input controls and dependent displays in a console application.

## SYNTAX
### __AllParameterSets
```powershell
Show-ConsoleApp [-Content] <scriptblock> [-Keys <AppHostKeys>] [-SignalKeys] [-KeyBinding <Object>] [-TerminalHandoff <TerminalHandoff>] [-Dialogs <AppDialogs>] [-Actions <AppActions>] [-Footer <Object>] [-Title <Object>] [-Subtitle <Object>] [-Detail <Object>] [-Status <StatusKind>] [-MinimumWidth <int>] [-MinimumHeight <int>] [-Inline] [-HeightPercent <int>] [-KeepView] [-PassThru] [-NoMouse] [-Command <AppCommand[]>] [-SelectionKey <string>] [-Mode <InteractionMode>] [-InputSource <IInputSource>] [-Capture <ScreenCapture>] [-Profile <TerminalProfile>] [-Theme <ITheme>] [-ReflowBelow <int>] [-ReducedMotion] [<CommonParameters>]
```

## DESCRIPTION
Show-ConsoleApp builds the layout once. Input, control callbacks, dependent builders and key bindings run on the caller's PowerShell thread.

App screens
-----------

Adjacent New-ConsoleScreen commands form a screen stack. The footer shows keys available to the focused control, the current screen and the app, including keys supplied through KeyBinding. Escape exits from the first screen. Cancellation restores the terminal. Use PassThru to receive the final app state as one ordinary hashtable when the app exits.

Static snapshot
---------------

Redirected output, CI and non-interactive sessions render the initialized app once. Mode Snapshot requests that view explicitly. CONSOLEMONSTER_SNAPSHOT=1 also selects it when there is no input source. CONSOLEMONSTER_INPUT supplies scripted keys for an app run.

## EXAMPLES

### EXAMPLE 1
```powershell
$servers = @(
    [pscustomobject]@{ Name = 'web01'; Status = 'Pass' }
    [pscustomobject]@{ Name = 'web02'; Status = 'Warn' }
)
$appOptions = @{
    PassThru = $true
    Content = {
        $textInputOptions = @{
            Key = 'Query'
            OnChange = { param($Value, $State) $State.Edits = 1 + $State.Edits }
        }
        New-ConsoleTextInput @textInputOptions
        $tableOptions = @{
            Bind = { $servers | Where-Object Name -Like "*$($State.Query)*" }
            Property = @('Name', 'Status')
        }
        New-ConsoleTable @tableOptions
        New-ConsoleBinding -Content { "Edits: $($State.Edits)" }
    }
}
Show-ConsoleApp @appOptions
```

Filter application data without leaving PowerShell

### EXAMPLE 2
```powershell
$appOptions = @{
    PassThru = $true
    Title = 'Counter'
    KeyBinding = ([ordered]@{
            '+' = 'add', { param($State) $State.Count = 1 + $State.Count }
            r = 'reset', { param($State) $State.Count = 0 }
        })
    Content = {
        New-ConsoleBinding -Content { "Count: $([int] $State.Count)" }
    }
}
Show-ConsoleApp @appOptions
```

Add app-wide keys; the footer lists them

### EXAMPLE 3
```powershell
$appOptions = @{
    Inline = $true
    PassThru = $true
    Content = {
        New-ConsoleTextInput -Key 'Query' -Placeholder 'Server name'
        New-ConsoleBinding -Content { 'web01', 'web02', 'sql01' -like "*$($State.Query)*" }
    }
}
Show-ConsoleApp @appOptions
```

Filter servers below the prompt and keep the scrollback in view

### EXAMPLE 4
```powershell
$appOptions = @{
    PassThru = $true
    Mode = 'Snapshot'
    Content = {
        $textInputOptions = @{
            Key = 'Query'
            Value = 'web'
        }
        New-ConsoleTextInput @textInputOptions
        New-ConsoleBinding -Content { "Query: $($State.Query)" }
    }
}
Show-ConsoleApp @appOptions
```

Print initialized values without reading keyboard input

### EXAMPLE 5
```powershell
Get-ConsoleDemo -Slug 'chart-table' | Select-Object -ExpandProperty Source
Get-ConsoleDemo -Slug 'help-sections' | Select-Object -ExpandProperty Source
```

Read any of these gallery scripts to see Show-ConsoleApp in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.

## PARAMETERS

### -Actions
App-thread action service for starting the shared worker from registry and dialog callbacks.

```yaml
Type: AppActions
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Capture
Memory capture instead of terminal output; also supplies default screen dimensions.

```yaml
Type: ScreenCapture
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Command
Shared command definitions for shortcuts and the in-app palette.

```yaml
Type: AppCommand[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Content
Layout script emitting stable inputs and widgets. Invoked once on the caller's thread.

```yaml
Type: ScriptBlock
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Detail
Current detail beside the application heading.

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

### -Dialogs
Typed modal form service attached for this app run.

```yaml
Type: AppDialogs
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Footer
A custom footer widget instead of the key hints built from the app's key bindings.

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

### -HeightPercent
The most of the window an inline app may take, in percent of its height. Taller content is cut there with the focused input in view. Lists, grids and a read-only New-ConsoleTextEditor scroll with the keyboard; plain text in New-ConsoleScrollView needs the mouse, which inline apps have on Windows only.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: 100
Accept pipeline input: False
Accept wildcard characters: False
```

### -Inline
Runs the app below the prompt instead of taking the whole window. The area is as tall as the content and disappears when the app ends; earlier output stays on screen. New output scrolls by above, or goes to the app's log or action output when it has one. On macOS and Linux an inline app has no mouse.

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

### -InputSource
Input source, including ScriptedInput for examples and tests. Uses the existing core input lease.

```yaml
Type: IInputSource
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -KeepView
Leaves the app's last view, without its footer, in the scrollback when the app ends.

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

### -KeyBinding
App-wide keys, as an ordered dictionary of key to 'label', { action }. They work after the focused input and the current screen; the action receives $State. '1-12' opens numbered items and passes the number first: param($Number, $State).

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

### -Keys
Host focus, cancel and palette gestures. Set a gesture to null to release it to the app registry.

```yaml
Type: AppHostKeys
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MinimumHeight
Minimum terminal height; zero permits any height.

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

### -MinimumWidth
Minimum terminal width; smaller windows show a resize message without losing focus.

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

### -Mode
Interaction mode override, as in Read-ConsoleText. Rich runs interactively when input is available; other modes print initialized values once.

```yaml
Type: InteractionMode
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Rich, Line, Accessible, None, Snapshot

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoMouse
Disables optional terminal mouse reporting while retaining keyboard operation.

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

### -PassThru
Returns final named values as one ordinary hashtable. Callback output is discarded.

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

### -Profile
Terminal capabilities and dimensions; defaults to the existing interactive profile resolution.

```yaml
Type: TerminalProfile
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ReducedMotion
Disables animation and limits live redraws to once a second without changing the layout. Accessible mode always enables reduced motion.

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

### -ReflowBelow
Default width below which columns stack; explicit column thresholds take precedence.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: 60
Accept pipeline input: False
Accept wildcard characters: False
```

### -SelectionKey
App-state key containing the selected row or row collection supplied to commands.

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

### -SignalKeys
Allows the terminal to generate Ctrl+C and Ctrl+backslash signals instead of app input events.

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

### -Status
Semantic status in the application heading.

```yaml
Type: StatusKind
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Pending, Running, Pass, Fail, Warn, Skip, Info, Unknown, None, Error, Investigate, NotRun

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Subtitle
Text qualifying the application title.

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

### -TerminalHandoff
Child-terminal and last-output service attached for this app run.

```yaml
Type: TerminalHandoff
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Theme
Core theme used to render controls and dependent widgets.

```yaml
Type: ITheme
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Title
Optional heading above the application content.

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `System.Collections.Hashtable`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/show-consoleapp/](https://consolemonster.dev/powershell/commands/show-consoleapp/)
