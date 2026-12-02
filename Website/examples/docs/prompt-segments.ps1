Import-Module ConsoleMonster

# A compact Powerline prompt with optional toolchain, Kubernetes and battery segments, for this session only.
$prompt = @{
    Style  = 'Powerline'
    Layout = 'Compact'
    Left   = 'path', 'git', 'dotnet'
    Right  = 'status', 'kubectl', 'battery'
}
Set-ConsolePrompt @prompt
Show-ConsolePrompt -Width 100
