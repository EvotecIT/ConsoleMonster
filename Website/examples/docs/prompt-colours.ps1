Import-Module ConsoleMonster

# Segment colours and the input marker belong to the prompt theme and survive a scheme change.
$segments = @{
    admin = @{ Background = '#e06c75'; Foreground = '#282c34' }
    path  = @{ Background = '#61afef'; Foreground = '#282c34' }
    git   = @{ Background = '#98c379'; Foreground = '#282c34' }
}
Set-ConsolePrompt -Preset Diamond -Segments $segments -Marker '❯'
Show-ConsolePrompt -Width 100
