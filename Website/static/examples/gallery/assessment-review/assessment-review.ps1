# A fixture shaped like assessment results. It never contacts the sample hosts.
Import-Module -Name ConsoleMonster
$checks = @(
    [pscustomobject] @{ Check = 'Replication'; Target = 'dc-west-01'; Status = 'Pass'
        Detail = 'All partners responded' }
    [pscustomobject] @{ Check = 'Disk capacity'; Target = 'dc-west-01'; Status = 'Warn'
        Detail = '14% free on the system volume' }
    [pscustomobject] @{ Check = 'Name resolution'; Target = 'dc-east-02'; Status = 'Fail'
        Detail = 'No DNS response before the deadline' }
)
$statusColumn = @{ Name = 'Status'; Expression = 'Status'; Presenter = 'StatusWord' }
$table = $checks |
    Show-ConsoleTable -Property Check, Target, $statusColumn, Detail -Expand -AsWidget
$source = @'
# Check fixture
function Test-NameResolution {
    param([string] $Target)
    Resolve-DnsName -Name $Target -ErrorAction Stop
}
'@
$consoleParameters = @{
    View = 'Code'
    FunctionName = 'Test-NameResolution'
    Title = 'Name resolution check'
    Highlight = 4
    AsWidget = $true
}
$excerpt = $source |
    Show-Console @consoleParameters
New-ConsoleRows -Gap 1 -Content {
    New-ConsoleRule -Title '[accent bold]Assessment review[/]'
    $table
    $excerpt
} | Show-Console
