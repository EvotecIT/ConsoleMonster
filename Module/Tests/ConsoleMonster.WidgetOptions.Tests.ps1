Describe 'ConsoleMonster widget options' {
    BeforeAll {
        Import-Module (Join-Path $PSScriptRoot '../ConsoleMonster.psd1') -Force -ErrorAction Stop
    }

    It 'keeps -Height a height beside other children' {
        $columns = New-ConsoleColumns {
            New-ConsolePanel -Height 4 -Weight 3 -Content 'left'
            New-ConsolePanel -Content { 1..6 | ForEach-Object { "line $_" } }
        }
        $rows = ($columns | Export-ConsoleFrame -Format Text -Width 80) -split '\r?\n'
        # Three quarters of the width, and closed on its fourth row while the right panel goes on.
        $rows[3].Substring(0, 59) | Should -Match '^\S+$'
        $rows[4].Substring(0, 59).Trim() | Should -BeNullOrEmpty
        $rows[7].TrimStart().Length | Should -Be 20
    }

    It 'keeps -Height with a fixed width' {
        $columns = New-ConsoleColumns -FixedWidth 20 { New-ConsolePanel -Height 4 -Content 'left'; New-ConsolePanel -Height 6 -Content 'right' }
        $rows = ($columns | Export-ConsoleFrame -Format Text -Width 60).TrimEnd() -split '\r?\n'
        $rows.Count | Should -Be 6
        $rows[3].Substring(0, 20) | Should -Match '^\S+$'
    }

    It 'shows totals in a live table that starts without rows' {
        $table = New-ConsoleTable -Live -Property K, N -ShowTotals
        $table.Set('a', [object[]] @('a', 20))
        $table.Set('b', [object[]] @('b', 22))
        $table | Export-ConsoleFrame -Format Text -Width 80 | Should -Match 'Total\D+42'
        $plain = New-ConsoleTable -Live -Property K, N
        $plain.Set('a', [object[]] @('a', 20))
        $plain | Export-ConsoleFrame -Format Text -Width 80 | Should -Not -Match 'Total'
    }

    It 'refuses a <Type> chart with a missing sample instead of inventing a value' -ForEach @(
        @{ Type = 'Sparkline'; Data = @{ Values = 1, $null, 3 } }
        @{ Type = 'Sparkline'; Data = @{ Values = 1, '', 3 } }
        @{ Type = 'Sparkline'; Data = @{ InputObject = 1, $null, 3 } }
        @{ Type = 'Line'; Data = @{ Series = @{ A = 1, $null, 3 } } }
        @{ Type = 'Scatter'; Data = @{ InputObject = @{ Key = 'A'; Values = 1, $null, 3 } } }
    ) {
        { New-ConsoleChart -Type $Type @Data } | Should -Throw '*cannot show a gap, and 1 sample has no value*'
    }

    It 'leaves missing samples out of a histogram and says so' {
        $chart = New-ConsoleChart -Type Histogram -Edges 0, 2, 4 -Values 1, $null, 3 -WarningAction SilentlyContinue -WarningVariable warnings
        @($chart.Counts) | Should -Be @(1, 1)
        $warnings[0] | Should -Match '1 rows without chartable values skipped'
    }

    It 'takes samples of any number type' {
        @((New-ConsoleChart -Type Sparkline -Values 1, '2.5', 3.5d).Values) | Should -Be @(1, 2.5, 3.5)
        @((New-ConsoleChart -Type Sparkline -Values 7).Values) | Should -Be @(7)
        @((New-ConsoleChart -Type Sparkline -Values ([System.Collections.Generic.List[int]] (1, 2))).Values) | Should -Be @(1, 2)
    }

    It 'refuses a negative gap in <_>' -ForEach 'New-ConsoleRows', 'New-ConsoleColumns', 'New-ConsoleDashboard' {
        { & $_ -Gap -1 -Content { 'first'; 'last' } } | Should -Throw '*Gap*'
    }

    It 'keeps decorations, backgrounds and links under a gradient' {
        $html = New-ConsoleText -Markup "[bold]hi[/] [on navy]there[/]`n[link=https://example.com]site[/]" -Gradient Red, Blue | Export-ConsoleFrame -Format Html -Width 40
        $html | Should -Match 'font-weight:\s*bold'
        $html | Should -Match 'https://example.com'
        $text = New-ConsoleText -Markup '[bold]hi[/] [on navy]there[/]' -Gradient Red, Blue
        $text.PlainText | Should -BeExactly 'hi there'
        $text.Segments[0].Style.Decoration | Should -Be 'Bold'
        $text.Segments[3].Style.Decoration | Should -Be 'None'
        $text.Segments[3].Style.BackgroundColor.IsDefault | Should -BeFalse
        $text.Segments[0].Style.Color | Should -Not -Be $text.Segments[-1].Style.Color
    }
}
