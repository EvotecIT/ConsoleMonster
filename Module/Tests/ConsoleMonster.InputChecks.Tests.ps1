BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '../ConsoleMonster.psd1') -Force
}
Describe 'Input that is shown as it is or refused with a reason' {
    It 'formats numbers and dates of a property list in the culture of the presentation' {
        $list = New-ConsoleKeyValue -InputObject ([ordered] @{ None = $null; Day = [datetime] '2026-02-01 05:00'; Share = 0.5; Port = 8080 }) -Presentation @{ Culture = 'pl-PL' }
        $text = $list | Export-ConsoleFrame -Format Text -Width 60
        $text | Should -Match 'None\s+[-—–]'
        $text | Should -Match '2026-02-01 05:00'
        $text | Should -Match '0,5'
        $text | Should -Match '8080'
    }
    It 'names a property of -<Parameter> that no object has' -ForEach @(
        @{ Parameter = 'Key'; Values = @{ Key = 'Nmae' } }
        @{ Parameter = 'CompareProperty'; Values = @{ Key = 'Name'; CompareProperty = 'Nmae' } }
    ) {
        $before = [pscustomobject] @{ Name = 'a'; Value = 1 }
        $after = [pscustomobject] @{ Name = 'a'; Value = 2 }
        $null = Compare-ConsoleObject $before $after @Values -PassThru -WarningVariable warnings -WarningAction SilentlyContinue
        "$warnings" | Should -Match "'Nmae'.*-$Parameter"
        $null = Compare-ConsoleObject $before $after -Key Name -CompareProperty Value -PassThru -WarningVariable quiet -WarningAction SilentlyContinue
        $quiet | Should -BeNullOrEmpty
        $null = Compare-ConsoleObject @{ 'A.B' = 'x'; Value = 1 } @{ 'A.B' = 'x'; Value = 2 } -Key 'A.B' -PassThru -WarningVariable quiet -WarningAction SilentlyContinue
        $quiet | Should -BeNullOrEmpty
    }
    It 'hides the time left of a summary bar with -NoElapsed' {
        New-ConsoleSummaryBar -Value 9 -Total 12 -ElapsedSeconds 90 | Export-ConsoleFrame -Format Text -Width 60 | Should -Match 'left'
        New-ConsoleSummaryBar -Value 9 -Total 12 -ElapsedSeconds 90 -NoElapsed | Export-ConsoleFrame -Format Text -Width 60 | Should -Not -Match 'left'
    }
    It 'takes numbers as the steps of a flow' {
        $text = 41, 42 | New-ConsoleFlow | Export-ConsoleFrame -Format Text -Width 40
        $text | Should -Match '41.*42'
    }
    It 'refuses to write a frame as <Extension> unless the content is named' -ForEach @(@{ Extension = '.pdf' }) {
        $path = Join-Path $TestDrive "frame$Extension"
        { New-ConsoleTable -InputObject ([pscustomobject] @{ A = 1 }) | Export-ConsoleFrame -Path $path -ErrorAction Stop } | Should -Throw "*$Extension*"
        $path | Should -Not -Exist
    }
    It 'names the parameter that a chart does not support' {
        { New-ConsoleChart -Type Bar -NoLegend -InputObject @{ a = 1 } -ErrorAction Stop } | Should -Throw '*NoLegend*NoValues*'
    }
    It 'explains that a sparkline needs numbers' {
        { New-ConsoleChart -Type Sparkline -InputObject @{ a = 5 } -ErrorAction Stop } | Should -Throw '*hashtable*Values*'
    }
    It 'points to the code view for a damaged JSON file' {
        $path = Join-Path $TestDrive 'damaged.json'
        Set-Content -LiteralPath $path -Value '{"a":1,'
        { Show-Console -View Json -Path $path -ErrorAction Stop } | Should -Throw '*-View Code*'
    }
}
