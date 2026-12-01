Describe 'Invoke-ConsolePester' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Support\Invoke-TestChild.ps1')
        $script:ModulePath = Join-Path $PSScriptRoot '..\ConsoleMonster.psd1'
        $script:Runtime = [System.Diagnostics.Process]::GetCurrentProcess().Path
        $script:PesterPath = Join-Path (Get-Module Pester).ModuleBase 'Pester.psd1'
        $script:Fixtures = Join-Path $TestDrive 'fixtures'
        New-Item -ItemType Directory -Path $script:Fixtures -Force | Out-Null
        Set-Content -LiteralPath (Join-Path $script:Fixtures 'Sample.Tests.ps1') -Encoding UTF8 -Value @'
Describe 'Math' {
    It 'adds' { 1 + 1 | Should -Be 2 }
    It 'fails number' { 3 | Should -Be 4 }
    It 'skips' -Skip { 1 | Should -Be 1 }
    Context 'nested' {
        It 'writes' { Write-Host 'from the test'; $true | Should -BeTrue }
    }
}
'@

        # Runs a script in a child process with redirected output (a stream terminal), the module and the same Pester
        # version as this run imported, and detection inputs cleared.
        function Invoke-PesterChild {
            param([Parameter(Mandatory)][string] $Script, [switch] $WithoutPester)
            $lines = @(
                "foreach (`$n in 'NO_COLOR', 'CONSOLEMONSTER_COLOR', 'CONSOLEMONSTER_GLYPHS', 'CONSOLEMONSTER_MODE', 'CONSOLEMONSTER_CI', 'GITLAB_CI', 'CI', 'GITHUB_ACTIONS', 'TF_BUILD', 'TERM', 'WT_SESSION', 'COLUMNS', 'LINES') { [Environment]::SetEnvironmentVariable(`$n, `$null) }"
                if ($WithoutPester) {
                    "`$env:PSModulePath = Join-Path `$PSHOME 'Modules'"
                } else {
                    # PS 5.1 and PS 7 search different user-module folders. Use the running Pester's path so a child
                    # cannot silently miss this version and let the adapter discover a different installation.
                    "Import-Module '$($script:PesterPath.Replace("'", "''"))' -Force -ErrorAction Stop"
                }
                "Import-Module '$($script:ModulePath)' -Force"
                "`$fixtures = '$($script:Fixtures)'"
                $Script
            )
            $output = Invoke-TestChild -Runtime $script:Runtime -Script ($lines -join "`n")
            ($output | ForEach-Object { "$_" }) -join "`n"
        }
    }

    It 'returns the Pester result object with -PassThru, with the same counts as Invoke-Pester' {
        $text = Invoke-PesterChild @'
$plain = Invoke-Pester -Path $fixtures -PassThru -Output None
$r = Invoke-ConsolePester -Path $fixtures -PassThru
"TYPE=$($r.PSObject.Properties.Name -contains 'Containers')"
"COUNTS=$($r.Result);$($r.PassedCount);$($r.FailedCount);$($r.SkippedCount)"
"PLAIN=$($plain.Result);$($plain.PassedCount);$($plain.FailedCount);$($plain.SkippedCount)"
'@
        $text | Should -Match 'TYPE=True'
        $text | Should -Match 'COUNTS=Failed;2;1;1'
        $text | Should -Match 'PLAIN=Failed;2;1;1'
    }

    It 'annotates real Pester failures with source positions and appends a semantic summary before exit policy' {
        $text = Invoke-PesterChild @'
$env:GITHUB_ACTIONS = 'true'
$env:GITHUB_STEP_SUMMARY = Join-Path $fixtures 'summary.md'
$null = Invoke-ConsolePester -Path $fixtures -PassThru
'SUMMARY-BEGIN'
Get-Content -LiteralPath $env:GITHUB_STEP_SUMMARY
'SUMMARY-END'
Remove-Item -LiteralPath $env:GITHUB_STEP_SUMMARY
'@
        $text | Should -Match '::error file=.*Sample\.Tests\.ps1,line=3,title=fails number::Expected 4, but got 3\.'
        $text | Should -Match '\| File \| Tests \| Passed \| Failed \| Skipped \| Test time \|'
        $text | Should -Match '\|.*Sample.Tests.ps1.*\|.*4.*\|.*2.*\|.*1.*\|.*1.*\|'
        $text | Should -Match '\| Math / fails number \| Expected 4, but got 3\.'
    }

    It 'limits automatic annotations to ten and keeps the complete summary, while NoJobSummary only suppresses the file' {
        $text = Invoke-PesterChild @'
$many = Join-Path $fixtures 'Many.Tests.ps1'
Set-Content -LiteralPath $many -Value "Describe 'Many' { It 'failure <_>' -ForEach (1..13) { 1 | Should -Be 2 } }"
$env:CONSOLEMONSTER_CI = 'github'
$env:GITHUB_ACTIONS = 'true'
$env:GITHUB_STEP_SUMMARY = Join-Path $fixtures 'many-summary.md'
$null = Invoke-ConsolePester -Path $many -NoLive -Output Normal -PassThru
"SUMMARY-FAILURES=$(@(Select-String -LiteralPath $env:GITHUB_STEP_SUMMARY -Pattern '^\| Many / failure ').Count)"
Remove-Item -LiteralPath $env:GITHUB_STEP_SUMMARY
Invoke-ConsolePester -Path $many -NoJobSummary -Output None
"SUMMARY-EXISTS=$(Test-Path -LiteralPath $env:GITHUB_STEP_SUMMARY)"
'OFF-BEGIN'
$env:CONSOLEMONSTER_CI = 'none'
Invoke-ConsolePester -Path $many -NoLive -NoJobSummary -Output Normal
'OFF-END'
Remove-Item -LiteralPath $many
'@
        @([regex]::Matches($text, '(?m)^::error(?: |::)')).Count | Should -Be 20
        @([regex]::Matches($text, '(?m)^3 additional errors omitted from CI annotations\.')).Count | Should -Be 2
        $text | Should -Match 'SUMMARY-FAILURES=13'
        $text | Should -Match 'SUMMARY-EXISTS=False'
        [regex]::Match($text, '(?s)OFF-BEGIN(.*?)OFF-END').Groups[1].Value | Should -Not -Match '::error|##vso'
    }

    It 'writes one line per failure and a summary line in redirected output' {
        $text = Invoke-PesterChild 'Invoke-ConsolePester -Path $fixtures'
        $text | Should -Match 'Math . fails number: expected 4, actual 3 \(Sample\.Tests\.ps1:3\)'
        $text | Should -Match 'Tests failed: 1 failed . 2 passed . 1 skipped . 4 tests'
        $text | Should -Match 'from the test'
        $text | Should -Not -Match 'Running tests from'
    }

    It 'exits nonzero for ANSI-bearing failures with test report export enabled' {
        $text = Invoke-PesterChild @'
$test = Join-Path (Split-Path -Parent $fixtures) 'Ansi.Tests.ps1'
@"
Describe 'ANSI diagnostics' {
    It 'fails' { 'none' | Should -Be 'q' -Because ([string][char]27 + '[?1h') }
}
"@ | Set-Content -LiteralPath $test -Encoding UTF8
$configuration = New-PesterConfiguration
$configuration.Run.Path = $test
$configuration.Run.Exit = $true
$configuration.TestResult.Enabled = $true
$configuration.TestResult.OutputPath = Join-Path $fixtures 'ansi-results.xml'
Invoke-ConsolePester -Configuration $configuration
'@
        $LASTEXITCODE | Should -Be 1
        # A Pester version that can serialize the diagnostic still returns a normal failed result.
        $text | Should -Match '(?m)^. (?:Tests failed|Pester run incomplete \(no result\)): 1 failed\b'
    }

    It 'reports an incomplete run and exits nonzero when Pester returns no result' {
        $text = Invoke-PesterChild @'
# Force the missing-result path independently of Pester's XML exporter.
& (Get-Module Pester) {
    function script:Invoke-Pester {
        param($Configuration)
        Write-Host 'PESTER-RETURNED-NOTHING'
    }
}
$configuration = New-PesterConfiguration
$configuration.Run.Path = $fixtures
$configuration.Run.Exit = $true
$configuration.Run.PassThru = $true
$env:CONSOLEMONSTER_CI = 'github'
$env:GITHUB_ACTIONS = 'true'
$env:GITHUB_STEP_SUMMARY = Join-Path $fixtures 'incomplete.md'
$html = Join-Path $fixtures 'incomplete.html'
$result = @(Invoke-ConsolePester -Configuration $configuration -ExportHtml $html -ErrorVariable runErrors)
"ERROR-ID=$($runErrors.FullyQualifiedErrorId -join ';')"
"PASS-THROUGH=$($result.Count)"
"JOB-SUMMARY=$((Get-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Raw) -match 'Pester run incomplete \(no result\)')"
"HTML-STATUS=$((Get-Content -LiteralPath $html -Raw) -match 'Pester run incomplete \(no result\)')"
'@
        $LASTEXITCODE | Should -Be 1
        $text | Should -Match '(?m)^PESTER-RETURNED-NOTHING$'
        $text | Should -Match '(?m)^ERROR-ID=ConsoleMonsterPesterResultMissing(?:,.*)?$'
        $text | Should -Match '(?m)^PASS-THROUGH=0$'
        $text | Should -Match '(?m)^. Pester run incomplete \(no result\):'
        $text | Should -Not -Match '(?m)^. Tests passed:'
        $text | Should -Match '(?m)^JOB-SUMMARY=True$'
        $text | Should -Match '(?m)^HTML-STATUS=True$'
    }

    It 'returns nothing without -PassThru and restores the Pester screen plugin afterwards' {
        $text = Invoke-PesterChild @'
$pester = Get-Module Pester
$before = (& $pester { ${function:Get-WriteScreenPlugin} }).ToString()
$out = @(Invoke-ConsolePester -Path $fixtures)
"OUT=$($out.Count)"
"RESTORED=$((& $pester { ${function:Get-WriteScreenPlugin} }).ToString() -eq $before)"
'@
        $text | Should -Match 'OUT=0'
        $text | Should -Match 'RESTORED=True'
    }

    It 'falls back to a plain Pester run when the internals it relies on change' {
        $text = Invoke-PesterChild @'
$pester = Get-Module Pester
$original = & $pester { ${function:Get-WriteScreenPlugin} }
& $pester { param($o) $script:CmOriginal = $o; function script:Get-WriteScreenPlugin { & $script:CmOriginal @args } } $original
$r = Invoke-ConsolePester -Path $fixtures -PassThru -WarningVariable warnings -WarningAction SilentlyContinue
"WARN=$($warnings -join ' ')"
"COUNTS=$($r.Result);$($r.PassedCount);$($r.FailedCount);$($r.SkippedCount)"
'@
        $text | Should -Match 'WARN=Invoke-ConsolePester runs Pester .* with its own output: Pester internals changed: Get-WriteScreenPlugin has no Verbosity parameter'
        $text | Should -Match 'COUNTS=Failed;2;1;1'
        $text | Should -Match '(?s)Tests Passed: 2,.*Failed: 1'
    }

    It 'runs quietly with -Output None and with -NoLive keeps Pester''s own output' {
        $text = Invoke-PesterChild @'
$quiet = Invoke-ConsolePester -Path $fixtures -Output None -PassThru
"QUIET=$($quiet.FailedCount)"
'---'
$plain = Invoke-ConsolePester -Path $fixtures -NoLive -PassThru
"PLAIN=$($plain.FailedCount)"
'@
        $quietPart, $plainPart = $text -split '---'
        $quietPart | Should -Match 'QUIET=1'
        $quietPart | Should -Not -Match 'Tests failed'
        $plainPart | Should -Match '(?s)Tests Passed: 2,.*Failed: 1'
        $plainPart | Should -Match 'Tests failed: 1 failed'
        $plainPart | Should -Match 'PLAIN=1'
    }

    It 'accepts a configuration and saves the final dashboard with -ExportHtml' {
        $text = Invoke-PesterChild @'
$c = New-PesterConfiguration
$c.Run.Path = $fixtures
$c.Run.PassThru = $true
$c.Filter.FullName = '*adds*'
$path = Join-Path $fixtures 'run.html'
$r = Invoke-ConsolePester -Configuration $c -ExportHtml $path
"COUNTS=$($r.Result);$($r.PassedCount);$($r.FailedCount)"
"HTML=$((Get-Content -LiteralPath $path -Raw) -match 'Sample\.Tests\.ps1')"
'@
        $text | Should -Match 'COUNTS=Passed;1;0'
        $text | Should -Match 'HTML=True'
    }

    It 'warns about a report on a missing drive and still writes the summary and the result' {
        $text = Invoke-PesterChild @'
$c = New-PesterConfiguration
$c.Run.Path = $fixtures
$c.Run.PassThru = $true
$c.Filter.FullName = '*adds*'
$r = Invoke-ConsolePester -Configuration $c -ExportHtml 'NoSuchDriveCm:\run.html' -WarningVariable reportWarnings 3>$null
"COUNTS=$($r.Result);$($r.PassedCount)"
"WARNED=$(@($reportWarnings | Where-Object { $_ -match 'HTML report could not be saved' }).Count)"
'@
        $text | Should -Match 'COUNTS=Passed;1'
        $text | Should -Match 'WARNED=1'
    }

    It 'stops with a clear error when Pester 5 or later is not installed' {
        $text = Invoke-PesterChild -WithoutPester @'
$preview = Join-Path $fixtures 'preview/never.html'
Invoke-ConsolePester -Path $fixtures -ExportHtml $preview -WhatIf -ErrorAction Stop
if (Get-Module Pester) { throw 'WhatIf imported Pester' }
if (Test-Path (Split-Path $preview -Parent)) { throw 'WhatIf created report output' }
'PESTER_PREVIEW_OK'
try { Invoke-ConsolePester -Path $fixtures; 'NO ERROR' } catch { "ERROR=$($_.FullyQualifiedErrorId)|$($_.Exception.Message)" }
'@
        $text | Should -Match 'PESTER_PREVIEW_OK'
        $text | Should -Match 'ERROR=ConsoleMonsterPesterNotFound'
        $text | Should -Match 'needs Pester 5 or later'
    }
}

Describe 'CI Pester NUnit report validation' {
    BeforeAll {
        $script:ReportValidator = Join-Path $PSScriptRoot '../../.github/scripts/Assert-PesterNUnitReport.ps1'
    }

    It 'accepts a complete NUnit report with recorded failures' {
        $report = Join-Path $TestDrive 'failing.xml'
        Set-Content -LiteralPath $report -Value '<test-results total="1" errors="0" failures="1"><test-suite /></test-results>'
        { & $script:ReportValidator -Path $report } | Should -Not -Throw
    }

    It 'rejects a missing NUnit report' {
        $report = Join-Path $TestDrive 'missing.xml'
        { & $script:ReportValidator -Path $report } | Should -Throw -ExpectedMessage '*report was not found*'
    }

    It 'rejects an invalid NUnit report (<Reason>)' -ForEach @(
        @{
            Reason = 'truncated after its opening elements'
            Xml = '<test-results total="1" errors="0" failures="0"><test-suite><results>'
            Message = '*malformed XML*'
        }
        @{
            Reason = 'wrong XML format'
            Xml = '<results><test-suite /></results>'
            Message = '*test-results root*'
        }
        @{
            Reason = 'missing suite'
            Xml = '<test-results total="0" errors="0" failures="0" />'
            Message = '*test-suite*'
        }
        @{
            Reason = 'invalid failure count'
            Xml = '<test-results total="1" errors="0" failures="-1"><test-suite /></test-results>'
            Message = "*invalid 'failures' count*"
        }
        @{
            Reason = 'DTD'
            Xml = '<!DOCTYPE test-results [<!ENTITY value "0">]><test-results total="0" errors="0" failures="&value;"><test-suite /></test-results>'
            Message = '*malformed XML*'
        }
    ) {
        $report = Join-Path $TestDrive 'invalid.xml'
        Set-Content -LiteralPath $report -Value $Xml
        { & $script:ReportValidator -Path $report } | Should -Throw -ExpectedMessage $Message
    }
}
