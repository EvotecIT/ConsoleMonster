Describe 'Scripts stop when they have no answer' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Support/Invoke-TestChild.ps1')
        $script:Runtime = [Diagnostics.Process]::GetCurrentProcess().Path
        Import-Module (Join-Path $PSScriptRoot '../ConsoleMonster.psd1') -Force
        $script:Import = "Import-Module '$((Join-Path $PSScriptRoot '../ConsoleMonster.psd1').Replace("'", "''"))'`n"
        $script:Cancel = "[ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Interactive.InteractiveOptions')::Default.Input = [ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Input.ScriptedInput')::new('Escape')`n"
    }

    It 'stops at <Name> with exit code 1, and catch sees <Id>' -TestCases @(
        @{ Name = 'a cancelled prompt'; Id = 'PromptCanceled'; Cancelled = $true; Line = "Read-ConsoleText 'Database to drop'" }
        @{ Name = 'a prompt nobody can answer'; Id = 'PromptNeedsValue'; Line = "Read-ConsoleText 'Database to drop'" }
        @{ Name = 'a default that is not a choice'; Id = 'ConsoleMonsterDefaultNotAChoice'; Line = "Read-ConsoleSelect 'Environment' -Choices dev, prod -Default prd" }
        @{ Name = 'a form field default that is not a choice'; Id = 'ConsoleMonsterDefaultNotAChoice'; Line = "New-ConsoleField Environment -Kind Select -Choices dev, prod -Default prd" }
        @{ Name = 'a failed dashboard script'; Id = 'ConsoleMonsterDashboardScriptFailed'; Line = "Invoke-ConsoleDashboard (New-ConsoleDashboard -Title Build -Content { New-ConsoleProgress build -Total 1 }) { 'partial'; throw 'boom' } | ForEach-Object { `"GOT=`$_`" }" }
    ) {
        param($Name, $Id, $Cancelled, $Line)
        $start = $script:Import
        if ($Cancelled) { $start += $script:Cancel }
        $text = (Invoke-TestChild -Runtime $script:Runtime -Script ($start + $Line + "`n'WENT ON'")) -join "`n"
        $LASTEXITCODE | Should -Be 1 -Because $text
        $text | Should -Not -Match 'WENT ON'
        if ($Line -match 'partial') { $text | Should -Match 'GOT=partial' }

        $caught = (Invoke-TestChild -Runtime $script:Runtime -Script ($start + "try { $Line } catch { `"ID=`$(`$_.FullyQualifiedErrorId)`" }`n'WENT ON'")) -join "`n"
        $LASTEXITCODE | Should -Be 0 -Because $caught
        $caught | Should -Match "ID=$Id,ConsoleMonster\.PowerShell\."
        $caught | Should -Match 'WENT ON'
    }

    It 'reports every failed item of a parallel dashboard and keeps the other results' {
        $text = (Invoke-TestChild -Runtime $script:Runtime -Script ($script:Import + @'
$dashboard = New-ConsoleDashboard -Title Build -Content { New-ConsoleProgress build -Total 3 }
$done = 1, 2, 3 | Invoke-ConsoleDashboard $dashboard -Parallel { param($n) "r$n"; if ($n -ne 2) { throw "bad $n" } } -ErrorVariable failures -ErrorAction SilentlyContinue
"DONE=$(($done | Sort-Object) -join ',') FAILED=$(($failures | ForEach-Object { $_.Exception.Message } | Sort-Object -Unique) -join ',')"
'@)) -join "`n"
        $text | Should -Match 'DONE=r1,r2,r3 FAILED=bad 1,bad 3'
    }

    It 'gives each parallel dashboard item as the first argument and as $_' {
        $text = (Invoke-TestChild -Runtime $script:Runtime -Script ($script:Import + @'
$done = 1, 2 | Invoke-ConsoleDashboard (New-ConsoleText 'Build') -Parallel { param($n, $unit) "$n/$_/$unit" } -ArgumentList 'ms'
"DONE=$(($done | Sort-Object) -join ',')"
'@)) -join "`n"
        $text | Should -Match 'DONE=1/1/ms,2/2/ms'
    }

    It 'names the caller''s variables that a dashboard script would find empty, and nothing else' {
        $text = (Invoke-TestChild -Runtime $script:Runtime -Script ($script:Import + @'
$servers = 'web01'; $rows = 1; $options = @{ Text = 'x' }; $known = 1; $item = 2; $failed = 3; $value = 4
Invoke-ConsoleDashboard (New-ConsoleText 'Build') { "$servers $($rows.Count)"; New-ConsoleText @options } -WarningVariable missing -WarningAction SilentlyContinue | Out-Null
Invoke-ConsoleDashboard (New-ConsoleText 'Build') {
    param($value)
    $known = $using:known
    foreach ($item in 1, 2) { "$item $known $value $undefined $PID $HOME $($ConsoleSession.GetType().Name)" }
    Get-Item . -ErrorVariable failed; $failed
} -WarningVariable quiet -WarningAction SilentlyContinue | Out-Null
"MISSING=$missing"
"QUIET=$($quiet.Count)"
'@)) -join "`n"
        $text | Should -Match 'MISSING=.*\$servers, \$rows, \$options are empty.*\$using:servers, \$using:rows, \$using:options'
        $text | Should -Match 'QUIET=0'
    }

    It 'rejects a form field default that is not a choice, and accepts one that is' {
        { New-ConsoleField Environment -Kind Select -Choices dev, prod -Default prd -ErrorAction Stop } | Should -Throw -ErrorId 'ConsoleMonsterDefaultNotAChoice,*'
        (New-ConsoleField Environment -Kind Select -Choices dev, prod -Default prod).Default | Should -Be 'prod'
        { New-ConsoleField Printer -Kind Select -Choices @() -Default HP } | Should -Throw -ErrorId 'ConsoleMonsterDefaultNotAChoice,*'
        { New-ConsoleField Server -Kind Select -Choices ([pscustomobject]@{ Name = 'Alpha' }) -Display Name -Default ([pscustomobject]@{ Name = 'Zeta' }) } | Should -Throw -ExpectedMessage '*Name=Zeta*'
    }

    It 'rejects a Read-ConsoleSelect default that <Name>' -TestCases @(
        @{ Name = 'is disabled'; Select = @{ Default = 'dev'; DisabledReason = { if ($_ -eq 'dev') { 'offline' } } } }
        @{ Name = 'is a script block without -Multiple'; Select = @{ Default = { $_ -eq 'dev' } } }
    ) {
        param($Select)
        { Read-ConsoleSelect Environment -Choices dev, prod @Select } | Should -Throw -ErrorId 'ConsoleMonsterDefaultNotAChoice,*'
    }

    It 'accepts the choice object itself as the default when -CommandValue replaces it' {
        $servers = [pscustomobject]@{ Id = 'a'; Name = 'Alpha' }, [pscustomobject]@{ Id = 'b'; Name = 'Beta' }
        (New-ConsoleField Server -Kind Select -Choices $servers -Display Name -CommandValue Id -Default $servers[1]).Default | Should -Be 'b'
        (New-ConsoleField Server -Kind Select -Multiple -Choices $servers -Display Name -CommandValue Id -Default $servers).Default | Should -Be 'a', 'b'
    }
}

Describe 'Property wildcards' {
    BeforeAll {
        Import-Module (Join-Path $PSScriptRoot '../ConsoleMonster.psd1') -Force
        $script:Item = [pscustomobject]@{ Path = 'a'; Width = 1; 'Size[MB]' = 5; Other = 'x' }
        function Get-TableText { param($Property) (New-ConsoleTable -InputObject $script:Item -Property $Property -WarningVariable +warnings -WarningAction SilentlyContinue | Export-ConsoleFrame -Format Text) -join "`n" }
    }

    It 'selects <Expected> for <Property>' -TestCases @(
        @{ Property = '[PW]*'; Expected = 'Path, Width' }
        @{ Property = 'Size[MB]'; Expected = 'Size[MB]' }
        @{ Property = '*th'; Expected = 'Path, Width' }
    ) {
        param($Property, $Expected)
        $text = Get-TableText $Property
        $names = 'Path', 'Width', 'Size[MB]', 'Other' | Where-Object { $text.Contains($_) }
        $names -join ', ' | Should -Be $Expected
    }

    It 'warns instead of failing when nothing matches' {
        $warnings = @()
        $text = New-ConsoleTable -InputObject $script:Item -Property 'Zz*' -WarningVariable warnings -WarningAction SilentlyContinue | Export-ConsoleFrame -Format Text
        "$warnings" | Should -Be "No property matches 'Zz*'."
        "$text".Trim() | Should -BeNullOrEmpty
    }

    It 'names a property that no object has and the closest one, and stays quiet when some rows have it' {
        $rows = [pscustomobject]@{ Name = 'a' }, [pscustomobject]@{ Name = 'b'; Note = 'late' }
        $null = $rows | New-ConsoleTable -Property 'Nmae' -WarningVariable typo -WarningAction SilentlyContinue
        "$typo" | Should -Be "No object has a property named 'Nmae'. Did you mean 'Name'?"
        $null = @{ Name = 'a' } | New-ConsoleTable -Property 'Nmae' -WarningVariable typo -WarningAction SilentlyContinue
        "$typo" | Should -Match "'Name'"
        $null = $rows | New-ConsoleTable -Property 'name', 'Note' -WarningVariable quiet -WarningAction SilentlyContinue
        $quiet | Should -BeNullOrEmpty
    }

    It 'names a group property that no object has, in a table and in a list' {
        $rows = [pscustomobject]@{ Name = 'a'; Site = 'West' }, [pscustomobject]@{ Name = 'b' }
        $null = $rows | New-ConsoleTable -GroupBy Stie -WarningVariable table -WarningAction SilentlyContinue
        "$table" | Should -Be "No object has a property named 'Stie'. Did you mean 'Site'?"
        $null = $rows | Show-Console -View List -GroupBy Stie -AsWidget -WarningVariable list -WarningAction SilentlyContinue
        "$list" | Should -Be "No object has a property named 'Stie'. Did you mean 'Site'?"
        $null = $rows | New-ConsoleTable -GroupBy site -WarningVariable quiet -WarningAction SilentlyContinue
        $null = $rows | New-ConsoleTable -GroupBy { $_.Missing } -WarningVariable +quiet -WarningAction SilentlyContinue
        $quiet | Should -BeNullOrEmpty
    }

    It 'writes group headings like the cells, and keeps groups apart that would read the same' {
        $before = [Globalization.CultureInfo]::CurrentCulture
        try {
            [Globalization.CultureInfo]::CurrentCulture = 'pl-PL'
            $rows = foreach ($second in 10, 20) { foreach ($hour in 8, 9) { [pscustomobject] @{ Id = "$hour-$second"; Ratio = 1.5; When = [datetime]::new(2026, 3, 1, $hour, 15, 10); Near = [datetime]::new(2026, 3, 1, 8, 15, $second) } } }
            $text = $rows | New-ConsoleTable -Property Id, Ratio -GroupBy Ratio -ShowGroupColumn | Export-ConsoleFrame -Format Text
            $text | Should -Not -Match '1\.5'
            $text | Should -Match '(?m)^\W*1,5\W+4\W*$'
            $text = $rows | New-ConsoleTable -Property Id, When -GroupBy When -ShowGroupColumn | Export-ConsoleFrame -Format Text
            $text | Should -Not -Match '08:15:10'
            ([regex]::Matches($text, '2026-03-01 08:15')).Count | Should -Be 3
            ($rows | Show-Console -View List -Property Id -GroupBy When -AsWidget | Export-ConsoleFrame -Format Text) | Should -Not -Match '08:15:10'
            $text = $rows | New-ConsoleTable -Property Id -GroupBy Near | Export-ConsoleFrame -Format Text
            $text | Should -Match '(?s)08:15:10.*08:15:20'
            $live = $rows | New-ConsoleTable -Live -Property Id, Ratio -GroupBy Ratio -ShowGroupColumn
            ($live | Export-ConsoleFrame -Format Text) | Should -Match '(?m)^\W*1,5\W+4\W*$'
        } finally { [Globalization.CultureInfo]::CurrentCulture = $before }
    }
}
