<#
.SYNOPSIS
Reviews a saved DnsClientX resolver health report.
.DESCRIPTION
Shows the query evidence and optional benchmark from a DnsClientX profile run. Use
-Interactive to sort the queries and open the answers and DNSSEC evidence for one result.
.PARAMETER Path
Path to the JSON written by DnsClientX.Cli --profile-save. Defaults to the bundled offline sample.
.PARAMETER Interactive
Opens a sortable, filterable terminal grid and lets you inspect a selected query.
.PARAMETER ReportPath
Exports the summary to a PNG, HTML, or other format supported by Export-ConsoleFrame.
.EXAMPLE
./Example-DnsResolverAssessment.ps1 -Path ./assessment.json -Interactive
.EXAMPLE
./Example-DnsResolverAssessment.ps1 -Path ./assessment.json -ReportPath ./assessment.png
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateNotNullOrEmpty()]
    [string] $Path = (Join-Path $PSScriptRoot 'DnsResolverAssessment.sample.json'),
    [switch] $Interactive,
    [string] $ReportPath
)

if (-not (Get-Module -Name ConsoleMonster)) { Import-Module -Name ConsoleMonster }

$report = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
if (!$report.ProfileName -or !$report.Queries) {
    throw 'The input must be a DnsClientX resolver health report with query results.'
}

$queries = foreach ($query in $report.Queries) {
    foreach ($result in $query.Results) {
        $verdict = if (!$result.Expectation) { 'Observed' }
        elseif ($null -eq $result.ExpectationMet) { 'Inconclusive' }
        elseif ($result.ExpectationMet) { 'Pass' }
        else { 'Fail' }
        $reply = if ($null -ne $result.ResponseCode) { $result.ResponseCode }
        else { 'No reply' }
        $transport = $result.Transport
        $wireBytes = $result.Explanation.WireResponseBytes
        if ($result.Explanation.TruncatedUdpResponseBytes) {
            $transport = 'UDP>{0}' -f $result.Transport.ToUpperInvariant()
            $wireBytes = '{0} -> {1}' -f $result.Explanation.TruncatedUdpResponseBytes,
                $(if ($wireBytes) { $wireBytes } else { 'no reply' })
        }
        [pscustomobject] @{
            Query = $query.Summary.Name
            Type = $query.Summary.RecordType
            Resolver = $result.Target
            Status = $verdict
            Reply = $reply
            Transport = $transport
            'Wire bytes' = $wireBytes
            AD = $result.Explanation.ResolverAuthenticData
            EDE = ($result.Explanation.ExtendedDnsErrors.Code -join ', ')
            'ms' = [math]::Round($result.ElapsedMs, 2)
            Result = $result
        }
    }
}
if (!$queries) { throw 'The report contains no resolver results.' }

$state = if ($report.PolicyPassed) { 'Pass' } else { 'Fail' }
$status = @{ Name = 'Status'; Expression = 'Status'; Presenter = 'StatusWord' }
$columns = 'Query', 'Type', 'Resolver', $status, 'Reply', 'Transport', 'Wire bytes', 'AD', 'EDE', 'ms'
$resultsTable = $queries | New-ConsoleTable -Property $columns -Title "$($report.ProfileName) | $state"
$widgets = @($resultsTable)

if ($report.Benchmark.Results) {
    $benchmark = foreach ($resolver in $report.Benchmark.Results) {
        [pscustomobject] @{
            Resolver = $resolver.Target
            Connections = $resolver.ConnectionMode
            Replies = '{0}/{1}' -f $resolver.ResponseCount, $resolver.TotalQueries
            Timeouts = $resolver.TimeoutCount
            'p50 (ms)' = $resolver.ResponseP50Ms
            'p95 (ms)' = $resolver.ResponseP95Ms
        }
    }
    $widgets += $benchmark | New-ConsoleTable -Property Resolver, Connections, Replies, Timeouts, 'p50 (ms)', 'p95 (ms)' -Title 'DNS reply latency'
}

$view = New-ConsoleRows -Gap 1 -Content $widgets
$view | Show-Console

if ($Interactive) {
    $selected = $queries | Show-ConsoleGrid -Property $columns -Title 'Resolver replies' -SortColumn 'ms' -OutputMode Single
    if ($selected) {
        $result = $selected.Result
        $expected = if ($result.Expectation) {
            $fields = 'ResponseCode', 'HasAnswer', 'RequiredAnswer', 'ForbiddenAnswer', 'AuthenticData', 'ExtendedDnsErrorCode'
            ($result.Expectation.PSObject.Properties | Where-Object { $_.Name -in $fields -and $null -ne $_.Value } |
                ForEach-Object { '{0} = {1}' -f $_.Name, $_.Value }) -join ', '
        } else { 'Observation only' }
        [pscustomobject] @{
            Query = "$($selected.Query) $($selected.Type)"
            Resolver = $result.Target
            Verdict = $selected.Status
            Expected = $expected
            Reply = $selected.Reply
            Answers = ($result.RequestedAnswers -join ', ')
            'Resolver AD' = $result.Explanation.ResolverAuthenticData
            'Local DNSSEC' = $result.Explanation.DnsSecValidationStatus
            'Truncated UDP bytes' = $result.Explanation.TruncatedUdpResponseBytes
            'Final DNS wire bytes' = $result.Explanation.WireResponseBytes
            'Extended DNS Errors' = (($result.Explanation.ExtendedDnsErrors | ForEach-Object { "$($_.Code) $($_.Text)".Trim() }) -join '; ')
            'Query error' = $result.Error
        } | Show-Console -View List -Title 'Selected resolver reply'
    }
}

if ($ReportPath) {
    $view | Export-ConsoleFrame -Path $ReportPath -Width 132 -Title "$($report.ProfileName) | $state" -PassThru
}
