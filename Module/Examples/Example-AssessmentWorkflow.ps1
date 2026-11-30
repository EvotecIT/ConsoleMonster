[CmdletBinding()]
param(
    [ValidateNotNullOrEmpty()]
    [psobject[]] $Checks,
    [switch] $Interactive,
    [switch] $NoLive,
    [string] $ReportPath
)

if (-not (Get-Module -Name ConsoleMonster)) { Import-Module -Name ConsoleMonster }

# Replay supplied results or use the built-in fixture.
if (!$PSBoundParameters.ContainsKey('Checks')) {
    $Checks = @(
        [pscustomobject] @{ Check = 'Replication'; Target = 'dc-west-01'; Group = 'Health'; Status = 'Pass'; Detail = 'All partners responded' }
        [pscustomobject] @{ Check = 'Name resolution'; Target = 'dc-east-02'; Group = 'DNS'; Status = 'Fail'; Detail = 'No DNS response before the deadline' }
        [pscustomobject] @{ Check = 'Disk capacity'; Target = 'dc-west-01'; Group = 'Health'; Status = 'Warn'; Detail = '14% free on the system volume' }
    )
}
$run = Start-ConsoleRun -InputObject $checks -Title 'Assessment' -Label Check -Target Target -Group Group -NoLive:$NoLive
$cancelled = $false
try {
    for ($i = 0; $i -lt $checks.Count; $i++) {
        if ($run.Cancellation.IsCancellationRequested) { break }
        Update-Console -Run $run -Index $i -Status Running -Label 'Reading result'
        if (!$NoLive) { Start-Sleep -Milliseconds 100 }
        if ($run.Cancellation.IsCancellationRequested) { break }
        Update-Console -Run $run -Index $i -Status $checks[$i].Status -Detail $checks[$i].Detail
    }
}
finally {
    $cancelled = $run.Cancellation.IsCancellationRequested
    Complete-ConsoleRun -Run $run
}
if ($cancelled) { return }

$statusColumn = @{ Name = 'Status'; Expression = 'Status'; Presenter = 'StatusWord' }
$table = $checks | Show-ConsoleTable -Property Check, Target, $statusColumn, Detail -Title 'Assessment results' -AsWidget
$table | Show-Console

if ($Interactive) {
    try {
        $scope = Read-ConsoleSelect -Title 'Review scope' -Choices 'Needs attention', 'All checks' -Default 'Needs attention'
    } catch {
        if ($_.FullyQualifiedErrorId -like 'PromptCanceled,*') { return }
        throw
    }
    if (!$scope) { return }
    $form = New-ConsoleForm -Title 'Find a check' -NoReview -SubmitText 'Find' -Content {
        New-ConsoleField -Key Filter -Label 'Filter by check, target, or result' -Default 'Fail'
    }
    $answer = Read-ConsoleForm -Form $form
    if (!$answer) { return }
    $rows = if ($scope -eq 'Needs attention') { $checks | Where-Object Status -In 'Fail', 'Warn' } else { $checks }
    $selected = $rows | Show-ConsoleGrid -Property Check, Target, Status, Detail -Filter $answer.Filter -OutputMode Single
    if (!$selected) { return }
    $selected | Show-Console -View List -Property Check, Target, Status, Detail -Title 'Selected check'
    if ($ReportPath -and !(Read-ConsoleConfirm 'Export the assessment report?' -Default $false)) { return }
}

if ($ReportPath) {
    $table | Export-ConsoleFrame -Path $ReportPath -Format Html -Width 88 -Title 'Assessment results' -PassThru
}
