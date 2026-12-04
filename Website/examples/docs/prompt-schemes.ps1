Import-Module ConsoleMonster

# A preset takes its colours from the active theme, so one prompt follows every scheme.
$schemes = 'Dark', 'Catppuccin Mocha', 'Dracula', 'Gruvbox Dark', 'Nord', 'Tokyo Night Dark'
foreach ($scheme in $schemes) {
    Set-ConsoleTheme -Theme $scheme
    Write-Host $scheme
    Show-ConsolePrompt -Preset Developer -Width 100
}
