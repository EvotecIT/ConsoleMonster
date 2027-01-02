Describe 'ConsoleMonster Markdown and HTML output' {
    BeforeAll {
        Import-Module (Join-Path $PSScriptRoot '..\ConsoleMonster.psd1') -Force
    }

    It 'exports every display view as one Markdown string or HTML page' {
        $commands = @(
            @{ Name = 'New-ConsoleTable'; Input = [pscustomobject] @{ Name = 'export-marker'; Count = 12 } }
            @{ Name = 'Show-Console'; View = 'List'; Input = [pscustomobject] @{ Name = 'export-marker'; Count = 12 } }
            @{ Name = 'Show-Console'; View = 'Tree'; Input = [pscustomobject] @{ Name = 'export-marker'; Count = 12 } }
            @{ Name = 'Show-Console'; View = 'Code'; Input = 'export-marker' }
            @{ Name = 'Show-Console'; View = 'Json'; Input = '{"Name":"export-marker"}' }
            @{ Name = 'Show-Console'; View = 'Error'; Input = [InvalidOperationException]::new('export-marker') }
        )
        foreach ($command in $commands) {
            foreach ($format in 'FencedText', 'Markdown', 'Html') {
                $viewArgs = @{}
                if ($command.ContainsKey('View')) { $viewArgs.View = $command.View }
                if ($command.Name -eq 'Show-Console') { $viewArgs.AsWidget = $true }
                $result = @($command.Input | & $command.Name @viewArgs | Export-ConsoleFrame -Format $format -Width 70)
                $result.Count | Should -Be 1 -Because $command.Name
                $result[0] | Should -BeOfType string
                $result[0] | Should -Match 'export-marker'
                if ($format -eq 'FencedText') {
                    $result[0] | Should -Match '^```text\n'
                    $result[0] | Should -Match '\n```\n$'
                } elseif ($format -eq 'Html') {
                    $result[0] | Should -Match '^<!DOCTYPE html>'
                } elseif ($command.Name -eq 'New-ConsoleTable') {
                    $result[0] | Should -Match '(?m)^\|.*\|$'
                    $result[0] | Should -Match '(?m)^\| :---'
                } elseif ($command.View -eq 'Tree') {
                    $result[0] | Should -Match '(?m)^\s*- '
                }
                $result[0] | Should -Not -Match ([char] 27)
            }
        }
    }

    It 'rejects incompatible output switches before processing even empty input' {
        foreach ($view in 'List', 'Tree', 'Code', 'Json', 'Error', 'Markdown') {
            { Show-Console -View $view -AsWidget -PassThru -ErrorAction Stop } | Should -Throw '*Choose AsWidget or PassThru*'
        }
    }

    It 'preserves widget, string and input-object contracts' {
        $row = [pscustomobject] @{ Name = 'source-marker'; Count = 12 }
        ($row | New-ConsoleTable ) | Should -BeOfType ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Widgets.Table'))
        ($row | New-ConsoleTable  | Export-ConsoleFrame -Format Text) | Should -BeOfType string
        $pass = @($row | Show-ConsoleTable -PassThru)
        $pass.Count | Should -Be 1
        [object]::ReferenceEquals($row, $pass[0]) | Should -BeTrue
        ($row | New-ConsoleTable   | Export-ConsoleFrame -Format Markdown) | Should -Match 'source-marker'
    }

    It 'infers semantic Markdown paths and escapes literal markup and embedded backticks' {
        $path = Join-Path $TestDrive 'literal.md'
        '````' | Export-ConsoleFrame -Path $path
        $document = Get-Content -LiteralPath $path -Raw -Encoding UTF8
        $document | Should -Be ('\`\`\`\`' + "`n`n")
        '[pass]literal[/] <tag>' | Export-ConsoleFrame -Format Markdown | Should -Match ([regex]::Escape('\[pass\]literal\[/\] &lt;tag&gt;'))
    }

    It 'exports mixed frames widgets and objects in pipeline order' {
        $options = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Export.ExportOptions'))::new()
        $options.Width = 30
        $frame = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Export.ConsoleExporter'))::Render((New-ConsoleText 'frame-marker'), $options, [ConsoleMonster.Styling.Theme]::Dark)
        $document = @(
            $frame
            New-ConsoleText 'widget-marker'
            [pscustomobject] @{ Name = 'object-marker' }
        ) | Export-ConsoleFrame -Format Markdown -Width 70
        $document.IndexOf('frame-marker') | Should -BeLessThan $document.IndexOf('widget-marker')
        $document.IndexOf('widget-marker') | Should -BeLessThan $document.IndexOf('object-marker')
    }

    It 'exports registered views through the canonical frame exporter without enabling takeover' {
        $row = [pscustomobject] @{ Name = 'view-marker'; Secret = 'must-stay-hidden' }
        $row.PSObject.TypeNames.Insert(0, 'ConsoleMonster.Tests.ExportRecord')
        try {
            Register-ConsoleView -TypeName 'ConsoleMonster.Tests.ExportRecord' -Property Name
            foreach ($format in 'Markdown', 'Html') {
                $document = @($row | Export-ConsoleFrame -Format $format -Width 65)
                $document.Count | Should -Be 1
                $document[0] | Should -Match 'view-marker'
                $document[0] | Should -Not -Match 'must-stay-hidden'
            }
        } finally {
            Unregister-ConsoleView -TypeName 'ConsoleMonster.Tests.ExportRecord'
        }
    }

    It 'keeps fallback objects and different registered views in their original order' {
        $first = [pscustomobject] @{ Name = 'first-marker' }
        $last = [pscustomobject] @{ Name = 'last-marker' }
        $first.PSObject.TypeNames.Insert(0, 'ConsoleMonster.Tests.ExportFirst')
        $last.PSObject.TypeNames.Insert(0, 'ConsoleMonster.Tests.ExportLast')
        try {
            Register-ConsoleView -TypeName 'ConsoleMonster.Tests.ExportFirst' -Property Name
            Register-ConsoleView -TypeName 'ConsoleMonster.Tests.ExportLast' -Property Name
            $document = @($first; 'middle-marker'; $last) | Export-ConsoleFrame -Format Markdown
            $document.IndexOf('first-marker') | Should -BeLessThan $document.IndexOf('middle-marker')
            $document.IndexOf('middle-marker') | Should -BeLessThan $document.IndexOf('last-marker')
        } finally {
            Unregister-ConsoleView -TypeName 'ConsoleMonster.Tests.ExportFirst', 'ConsoleMonster.Tests.ExportLast'
        }
    }

    It 'keeps every column of a wide table in a <Format> export' -ForEach @(@{ Format = 'Html' }, @{ Format = 'Text' }) {
        $row = [ordered] @{}
        1..12 | ForEach-Object { $row["Column$_"] = "value-$_-of-it" }
        $export = ([pscustomobject] $row), ([pscustomobject] $row) | New-ConsoleTable | Export-ConsoleFrame -Format $Format
        1..12 | ForEach-Object { "$export".Contains("value-$_-of-it") | Should -BeTrue -Because "column $_ belongs in the file" }
        $narrow = ([pscustomobject] $row), ([pscustomobject] $row) | New-ConsoleTable | Export-ConsoleFrame -Format Text -Width 60
        $names = ($narrow -split 'columns \(')[1]
        "$narrow" | Should -Match 'Column12'
        $names | Should -Not -BeNullOrEmpty
    }

    It 'does not replace a file with -NoClobber and writes nothing with -WhatIf' {
        $path = Join-Path $TestDrive 'existing.txt'
        'mine' | Set-Content $path
        $table = [pscustomobject] @{ Name = 'new' } | New-ConsoleTable
        { $table | Export-ConsoleFrame -Path $path -NoClobber -ErrorAction Stop } | Should -Throw
        $table | Export-ConsoleFrame -Path $path -WhatIf
        Get-Content $path | Should -Be 'mine'
        $table | Export-ConsoleFrame -Path (Join-Path $TestDrive 'free.txt') -NoClobber
        Get-Content (Join-Path $TestDrive 'free.txt') -Raw | Should -Match 'new'
    }

    It 'does not replace the last page with -NoClobber when the first one is gone' {
        $path = Join-Path $TestDrive 'pages.txt'
        $last = Join-Path $TestDrive 'pages-002.txt'
        $code = "first`nsecond" | Show-Console -View Code -AsWidget
        $code | Export-ConsoleFrame -LinesPerPage 1 -Path $path
        $before = Get-Content $last -Raw
        Remove-Item (Join-Path $TestDrive 'pages-001.txt')
        $other = "first`nchanged" | Show-Console -View Code -AsWidget
        { $other | Export-ConsoleFrame -LinesPerPage 1 -Path $path -NoClobber -ErrorAction Stop } | Should -Throw '*already exists*'
        Get-Content $last -Raw | Should -Be $before
    }

    It 'writes the date when a rendering that was on the screen is kept and saved later' {
        $show = [AppDomain]::CurrentDomain.GetAssemblies() | ForEach-Object { $_.GetType('ConsoleMonster.PowerShell.ConsoleRendering') } | Where-Object { $_ } | Select-Object -First 1
        $format = $show.Assembly.GetType('ConsoleMonster.PowerShell.WidgetFormatter').GetMethod('Format')
        $table = [pscustomobject] @{ When = [datetime]::new(2020, 1, 2, 3, 4, 5) } | New-ConsoleTable -Property @{ Name = 'When'; Presenter = 'DateRelative' }
        $rendering = $show.GetConstructors()[0].Invoke(@($table.PSObject.BaseObject, 60, $null))
        $show.GetProperty('OnScreen', [Reflection.BindingFlags] 'Instance, NonPublic').SetValue($rendering, $true)
        $saved = [ConsoleMonster.Terminal]::Profile
        try {
            # A terminal that is not redirected, as when the command was typed at the prompt.
            [ConsoleMonster.Terminal]::Profile = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Capabilities.TerminalProfile'))::Fixed(80, 20)
            $first = $format.Invoke($null, @($rendering, $null, 'PlainText')) -join "`n"
            $second = $format.Invoke($null, @($rendering, $null, 'PlainText')) -join "`n"
        } finally { [ConsoleMonster.Terminal]::Profile = $saved }
        $first | Should -Not -Match '2020-01-02'
        $second | Should -Match '2020-01-02 03:04'
    }

    It 'returns no document for empty export input' {
        @(@() | Export-ConsoleFrame -Format Markdown).Count | Should -Be 0
    }




}
