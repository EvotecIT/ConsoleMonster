param([Parameter(Mandatory)][string] $ModulePath, [switch] $Custom, [switch] $Async)

$ErrorActionPreference = 'Stop'
Import-Module $ModulePath -Force
Import-Module PSReadLine
$global:CMPSReadLineVersion = (Get-Module PSReadLine).Version
$global:CMAcceptCount = 0
if ($Custom) {
    Set-PSReadLineKeyHandler -Key Enter -BriefDescription 'FixtureAccept' -ScriptBlock {
        param($key, $arg)
        $global:CMAcceptCount++
        [Microsoft.PowerShell.PSConsoleReadLine]::AcceptLine($key, $arg)
    }
}
$global:CMOriginalEnter = (Get-PSReadLineKeyHandler -Bound | Where-Object Key -EQ 'Enter').Function
$segments = @{ time = @{ Format = "'CM_TRANSIENT_MARK'" } }
Set-ConsolePrompt -Layout TwoLine -Left path -Right @() -Transient time -Segments $segments -Hints -ShellIntegration:$false
if ($Async) { Set-ConsolePrompt -Left path,git -Hints:$false -Transient $null -Segments @{ git = @{ BudgetMilliseconds = '2000' } } }
Enable-ConsoleFormatting -Include Prompt -Exclude Output,FormatCommands,Errors,Streams,ReadLine
$enter = (Get-PSReadLineKeyHandler -Bound | Where-Object Key -EQ 'Enter').Function
$space = @(Get-PSReadLineKeyHandler -Bound | Where-Object Function -EQ 'ConsoleMonster:Spacebar').Count
[Console]::WriteLine("CM_EDITOR:$global:CMPSReadLineVersion|$enter|$space")
[Console]::WriteLine('CM_PROMPT_READY')
