param([Parameter(Mandatory)][string] $ModulePath, [switch] $Custom, [switch] $Async, [switch] $HintDemo, [switch] $Compact, [switch] $TransientData, [switch] $Repaint, [switch] $DebugPrompt, [switch] $WithoutEditor)

$ErrorActionPreference = 'Stop'
Import-Module $ModulePath -Force
Import-Module PSReadLine
if ($WithoutEditor) {
    Remove-Module PSReadLine
    $before = [bool](Get-Module PSReadLine)
    Enable-ConsoleFormatting -Include Prompt -Exclude Output,FormatCommands,Errors,Streams,ReadLine
    $after = [bool](Get-Module PSReadLine)
    Disable-ConsoleFormatting -Feature Prompt
    [Console]::WriteLine(('EDITOR_LOADED_BEFORE={0}|AFTER={1}' -f $before,$after))
    return
}
$global:CMPSReadLineVersion = (Get-Module PSReadLine).Version
Set-PSReadLineOption -HistorySaveStyle SaveNothing
if ($global:CMPSReadLineVersion -ge [version]'2.1') { Set-PSReadLineOption -PredictionSource None }
$global:CMAcceptCount = 0
if ($Custom) {
    Set-PSReadLineKeyHandler -Key Enter -BriefDescription 'FixtureAccept' -ScriptBlock {
        param($key, $arg)
        $global:CMAcceptCount++
        [Microsoft.PowerShell.PSConsoleReadLine]::AcceptLine($key, $arg)
    }
    Set-PSReadLineKeyHandler -Key Spacebar -BriefDescription 'FixtureSpace' -ScriptBlock {
        param($key, $arg)
        [Microsoft.PowerShell.PSConsoleReadLine]::SelfInsert($key, $arg)
    }
}
$global:CMOriginalEnter = (Get-PSReadLineKeyHandler -Bound | Where-Object Key -EQ 'Enter').Function
$global:CMOriginalSpace = (Get-PSReadLineKeyHandler -Bound | Where-Object Key -In 'Spacebar', 'Space', ' ').Function
$segments = @{ time = @{ Format = "'CM_TRANSIENT_MARK'" } }
Set-ConsolePrompt -Layout TwoLine -Left path -Right @() -Transient time -Segments $segments -Hints -ShellIntegration:$false
if ($Async) { Set-ConsolePrompt -Left path,git -Hints:$false -Transient $null -Segments @{ git = @{ BudgetMilliseconds = '2000' } } }
if ($HintDemo) {
    $layout = if ($Compact) { 'Compact' } else { 'TwoLine' }
    Set-ConsolePrompt -Layout $layout -Hints -Transient $null -Segments @{ path = @{ Style = 'Folder' }; aws = @{ Commands = 'Write-Output' } }
}
if ($TransientData) {
    Set-ConsolePrompt -Left path -Right @() -Hints:$false -Transient jobs,duration -Segments @{ duration = @{ Threshold = 0 } }
    $null = Start-ThreadJob { Start-Sleep -Seconds 45 }
}
if ($Repaint) {
    Set-ConsolePrompt -Left path,dotnet,node -Right @() -Hints:$false -Transient $null
}
if ($DebugPrompt) {
    Set-ConsolePrompt -Layout Compact -Left debug -Right @() -Hints:$false -Transient $null
}
Enable-ConsoleFormatting -Include Prompt -Exclude Output,FormatCommands,Errors,Streams,ReadLine
if ($Custom) {
    Set-ConsolePrompt -Hints:$false
    $spaceWithoutHints = (Get-PSReadLineKeyHandler -Bound | Where-Object Key -In 'Spacebar', 'Space', ' ').Function
    [Console]::WriteLine("CM_SPACE_RECONFIGURED:$($spaceWithoutHints -eq $global:CMOriginalSpace)")
    Set-ConsolePrompt -Hints
}
$enter = (Get-PSReadLineKeyHandler -Bound | Where-Object Key -EQ 'Enter').Function
$space = @(Get-PSReadLineKeyHandler -Bound | Where-Object Function -EQ 'ConsoleMonster:Spacebar').Count
[Console]::WriteLine("CM_EDITOR:$global:CMPSReadLineVersion|$enter|$space")
[Console]::WriteLine('CM_PROMPT_READY')
