# Renders the same local fixture through the installed baseline or candidate.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $ModulePath,
    [Parameter(Mandatory)][string] $OutputDirectory,
    [switch] $Baseline
)

$ErrorActionPreference = 'Stop'
Import-Module -Name $ModulePath -Force
$null = New-Item -ItemType Directory -Path $OutputDirectory -Force

function Save-Frame {
    param([string] $Name, [object] $Widget, [int] $Width = 64, [int] $Height = 0)
    $phase = if ($Baseline) { 'before' } else { 'after' }
    $Widget | Export-ConsoleFrame -Format Png -Theme Dark -Width $Width -Height $Height -Path (
        Join-Path $OutputDirectory "$Name-$phase.png"
    )
}

$core = [ConsoleMonster.Terminal].Assembly
$prompt = [Activator]::CreateInstance($core.GetType('ConsoleMonster.Widgets.ShellPrompt'))
$prompt.Path = '/home/dev/assessment/checks'
$prompt.Home = '/home/dev'
$prompt.Branch = 'feature/check-results'
$prompt.Succeeded = $false
if (!$Baseline) { $prompt.Layout = 'TwoLine' }
Save-Frame 'prompt' $prompt 58

$runItemType = $core.GetType('ConsoleMonster.Live.RunItem')
$items = [Array]::CreateInstance($runItemType, 4)
$items[0] = [Activator]::CreateInstance($runItemType, @('Replication', 'dc-west-01', 'Health'))
$items[1] = [Activator]::CreateInstance($runItemType, @('Name resolution', 'dc-east-02', 'DNS'))
$items[2] = [Activator]::CreateInstance($runItemType, @('Disk capacity', 'dc-west-01', 'Health'))
$items[3] = [Activator]::CreateInstance($runItemType, @('Services', 'dc-east-02', 'Health'))
$tracker = [Activator]::CreateInstance($core.GetType('ConsoleMonster.Live.RunTracker'), @($items, [Func[TimeSpan]] { [TimeSpan]::FromSeconds(4) }))
$null = $tracker.FinishItem(0, 'Pass', 'All partners responded', [TimeSpan]::FromSeconds(1))
$null = $tracker.FinishItem(1, 'Fail', 'No DNS response before the deadline', [TimeSpan]::FromSeconds(2))
$null = $tracker.FinishItem(2, 'Warn', '14% free on the system volume', [TimeSpan]::FromSeconds(1))
$dashboard = [Activator]::CreateInstance($core.GetType('ConsoleMonster.Widgets.RunDashboard'), @(,$tracker))
$dashboard.Title = 'Assessment'
Save-Frame 'short-run' $dashboard 64 3

$listing = [Activator]::CreateInstance($core.GetType('ConsoleMonster.Interactive.Grid'), @('Assessment results'))
$null = $listing.Column('Check')
$null = $listing.Column('Status')
$gridRowType = $core.GetType('ConsoleMonster.Interactive.GridRow')
$gridRows = [Array]::CreateInstance($gridRowType, 3)
$gridRows[0] = [Activator]::CreateInstance($gridRowType, @('Replication', [object[]] @('Replication', 'Pass')))
$gridRows[1] = [Activator]::CreateInstance($gridRowType, @('Disk capacity', [object[]] @('Disk capacity', 'Warn')))
$gridRows[2] = [Activator]::CreateInstance($gridRowType, @('Name resolution', [object[]] @('Name resolution', 'Fail')))
foreach ($row in $gridRows) {
    $row.Id = $row.Item
    $null = $listing.Row($row)
}
$grid = New-ConsoleDataGrid -Key results -Grid $listing -Height 5
try {
    $grid.Move(2)
    $grid.Filter = 'no-such-check'
    $refreshed = [Array]::CreateInstance($gridRowType, 3)
    $refreshed[0], $refreshed[1], $refreshed[2] = $gridRows[1], $gridRows[2], $gridRows[0]
    $grid.SetRows($refreshed)
    $grid.Filter = ''
    $selected = New-ConsoleText -Text ("Selected check: " + $grid.CurrentRow.Item) -Role Accent
    Save-Frame 'grid-focus' (New-ConsoleRows -Gap 1 -Content { $grid; $selected })
}
finally { $grid.Dispose() }

$source = @'
# Check source
function Test-NameResolution {
    param([string] $Target)
    Resolve-DnsName -Name $Target -ErrorAction Stop
}

function Format-Outcome { param($Outcome) $Outcome.Status }
'@
$codeOptions = @{ View = 'Code'; Language = 'PowerShell'; LineNumbers = $true; AsWidget = $true; Highlight = 4; Title = 'Checks.ps1' }
if (!$Baseline) { $codeOptions.FunctionName = 'Test-NameResolution' }
$code = $source | Show-Console @codeOptions
Save-Frame 'source-excerpt' $code
if (!$Baseline) {
    $code | Export-ConsoleFrame -Format Png -Theme Light -Preset Slide16x9 -LinesPerPage 2 -Width 76 -Path (
        Join-Path $OutputDirectory 'source-slide.png'
    )
}
