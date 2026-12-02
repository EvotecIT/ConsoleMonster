---
external help file: ConsoleMonster-help.xml
Module Name: ConsoleMonster
online version: https://consolemonster.dev/powershell/commands/set-consolesetting/
schema: 2.0.0
---
# Set-ConsoleSetting
## SYNOPSIS
Changes a ConsoleMonster setting for this session, and with -Save for every session.

## SYNTAX
### __AllParameterSets
```powershell
Set-ConsoleSetting [-Name] <string> [-Value] <string> [-Save] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Sets Theme, Color, Glyphs, Border, Density, StatusMarkers, Motion, Mouse, Accessible, Hyperlinks, Secrets, Language or Culture. Border, Density and StatusMarkers override the theme's own style: the frame around panels, tables and inputs, Comfortable or Compact spacing, and Symbols or Words ([OK] [FAIL] [WARN]) for statuses. Secrets Shown turns off the masking of passwords, tokens and keys in everyday views. Compact reduces default padding and gaps; explicit spacing stays as authored. The value applies at once to everything ConsoleMonster draws in this session, above any CONSOLEMONSTER_* environment variable. -Save also writes it to the settings file, so new sessions and other tools built on ConsoleMonster use it too; nothing needs to be added to your profile. Theme takes a built-in theme, a catalogue scheme or paired family, or the path of a .json or .psd1 theme file (see Export-ConsoleTheme). Store an accessible catalogue choice with its suffix, for example Dracula · accessible. Show-ConsoleSetting chooses settings with a live preview.

## EXAMPLES

### EXAMPLE 1
```powershell
$settingOptions = @{
    Save = $true
    Name = 'Theme'
    Value = 'ColorBlindSafe'
}
Set-ConsoleSetting @settingOptions
```

Use the colour-blind-safe theme from now on

### EXAMPLE 2
```powershell
$settingOptions2 = @{
    Name = 'Motion'
    Value = 'Reduced'
}
Set-ConsoleSetting @settingOptions2;
$settingOptions = @{
    Name = 'Mouse'
    Value = 'Off'
}
Set-ConsoleSetting @settingOptions
```

Keep animations still and leave the mouse to the terminal, for this session only

### EXAMPLE 3
```powershell
$settingOptions2 = @{
    Save = $true
    Name = 'Border'
    Value = 'Single'
}
Set-ConsoleSetting @settingOptions2;
$settingOptions = @{
    Save = $true
    Name = 'StatusMarkers'
    Value = 'Words'
}
Set-ConsoleSetting @settingOptions
```

Square frames and status words instead of symbols, from now on

### EXAMPLE 4
```powershell
# Requires an existing team-theme.json file, for example from Export-ConsoleTheme.
$settingOptions = @{
    Save = $true
    Name = 'Theme'
    Value = './team-theme.json'
}
Set-ConsoleSetting @settingOptions
```

Use a team theme file in every session

## PARAMETERS

### -Name
The setting: Theme, Color, Glyphs, Border, Density, StatusMarkers, Motion, Mouse, Accessible, Hyperlinks, Secrets, Language or Culture.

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

### -Save
Also writes the value to the settings file, for every new session.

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

### -Value
The value. Get-ConsoleSetting lists the values each setting takes; Theme also takes a theme file path; catalogue choices can end in · accessible. Language and Culture take a culture name such as pl or de-DE.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: True
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `None`

## RELATED LINKS

- [https://consolemonster.dev/powershell/commands/set-consolesetting/](https://consolemonster.dev/powershell/commands/set-consolesetting/)
