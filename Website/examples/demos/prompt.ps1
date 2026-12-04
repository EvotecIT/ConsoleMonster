Import-Module ConsoleMonster

# A two-line Powerline prompt: the folder and Git on the left, the last command's result and duration on the right.
# After Enter, the prompt left in scrollback keeps only its status. Typing a tool's name shows that tool's segment.
$prompt = @{
    Preset    = 'Powerline'
    Left      = 'path', 'git'
    Right     = 'status', 'duration'
    Transient = 'status'
    Hints     = $true
    Segments  = @{
        git    = @{ BudgetMilliseconds = 1000 }
        dotnet = @{ BudgetMilliseconds = 1000 }
    }
}
Set-ConsolePrompt @prompt
Enable-ConsoleFormatting -Include Prompt
