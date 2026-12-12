Describe 'ConsoleMonster exports' {
    BeforeAll {
        Import-Module (Join-Path $PSScriptRoot '..\ConsoleMonster.psd1') -Force
    }

    It 'exports a widget to a self-contained HTML page with both themes' {
        $path = Join-Path $TestDrive 'panel.html'
        New-ConsolePanel -Title 'Status' -Content { New-ConsoleText 'All <good> & "fine"' } | Export-ConsoleFrame -Path $path -Width 40
        $html = Get-Content -LiteralPath $path -Raw -Encoding UTF8
        $html | Should -Match '<!DOCTYPE html>'
        $screens = [regex]::Matches($html, '(?s)<pre\b[^>]*\bclass="([^"]*)"[^>]*>(.*?)</pre>')
        foreach ($theme in 'cm-dark', 'cm-light') {
            $screen = @($screens | Where-Object {
                $classes = $_.Groups[1].Value -split '\s+'
                $classes -contains 'cm-screen' -and $classes -contains $theme
            })
            $screen.Count | Should -Be 1
            $screen[0].Groups[2].Value | Should -Match 'All &lt;good&gt; &amp; &quot;fine&quot;'
        }
        $html | Should -Match 'prefers-color-scheme: light'
        $html | Should -Match 'All &lt;good&gt; &amp; &quot;fine&quot;'
        $html | Should -Not -Match '<script'
        $html | Should -Not -Match 'https?://(?!www\.w3\.org)'
    }

    It 'exports SVG and text, and picks the format from the extension' {
        $svg = Join-Path $TestDrive 'bar.svg'
        $file = New-ConsolePanel -Title 'Failures' -Content { New-ConsoleChart -InputObject @{ DNS = 3; Kerberos = 1 } -Type Bar } | Export-ConsoleFrame -Path $svg -Width 50 -Theme Dark -Title 'Chart' -ChromeStyle MacOS -PassThru
        $file | Should -BeOfType System.IO.FileInfo
        $content = Get-Content -LiteralPath $svg -Raw -Encoding UTF8
        $content | Should -Match '^<svg xmlns="http://www.w3.org/2000/svg"'
        $content | Should -Match '<title>Chart</title>'
        $content | Should -Match 'class="cm-t'
        $text = New-ConsolePanel -Title 'Failures' -Content { New-ConsoleChart -InputObject @{ DNS = 3 } -Type Bar } | Export-ConsoleFrame -Format Text -Width 40
        $text | Should -Match 'Failures'
        $text | Should -Match 'DNS'
    }

    It 'rejects frame writes to an existing recording even with an explicit text format' {
        $path = Join-Path $TestDrive 'session.CAST'
        $header = '{"version":2,"width":80,"height":24}'
        Set-Content -LiteralPath $path -Value $header
        { 'frame' | Export-ConsoleFrame -Path $path -ErrorAction Stop } | Should -Throw '*Export-ConsoleRecording*'
        { 'frame' | Export-ConsoleFrame -Path $path -Format Text -ErrorAction Stop } | Should -Throw '*Export-ConsoleRecording*'
        Get-Content -LiteralPath $path | Should -BeExactly $header
    }

    It 'exports constructed tables and plain objects as tables' {
        $rows = @([pscustomobject] @{ Name = 'FS01'; Free = 41 }, [pscustomobject] @{ Name = 'WEB01'; Free = 12 })
        $widget = $rows | New-ConsoleTable
        $widget.GetType().Name | Should -Be 'Table'
        $text = $widget | Export-ConsoleFrame -Format Text -Width 40
        $text | Should -Match 'Name'
        $text | Should -Match 'WEB01'
        $objects = $rows | Export-ConsoleFrame -Format Text -Width 40
        $objects | Should -Match 'FS01'
    }

    It 'drops javascript: links and keeps web links' {
        $safe = New-ConsoleText -Text 'docs' -Link 'https://example.org/docs' | Export-ConsoleFrame -Format Html -Width 20
        $safe | Should -Match '<a href="https://example.org/docs"'
        $bad = New-ConsoleText -Text 'click' -Link 'javascript:alert(1)' | Export-ConsoleFrame -Format Html -Width 20
        $bad | Should -Not -Match 'javascript'
        $bad | Should -Match 'click'
    }

    It 'exports a recording as an HTML player, an animated SVG and asciicast v3' {
        $recording = Join-Path $TestDrive 'run.jsonl'
        $lines = @(
            '{"consolemonster":"recording","version":1}'
            '{"t":100,"target":"build","op":"advance","value":2}'
            '{"t":600,"target":"build","op":"advance","value":3}'
            '{"t":1200,"target":"build","op":"advance","value":5}'
        )
        [IO.File]::WriteAllLines($recording, $lines)
        $dashboard = New-ConsoleDashboard -Title 'Build' -Content { New-ConsoleProgress -WidgetId build -Label 'Build' -Total 10 }

        $html = Export-ConsoleRecording -Dashboard $dashboard -RecordingPath $recording -Format Html -Width 60 -Height 8
        $html | Should -Match '<script>'
        $html | Should -Match '"frames":\[\[0,'
        $html | Should -Match 'ConsoleMonsterPlayer'
        $html | Should -Not -Match 'src="http'

        # Text keeps its existing dashboard HTML fallback; Markdown is owned by the bundled add-on.
        foreach ($extension in 'txt') {
            $fallbackPath = Join-Path $TestDrive ('run.' + $extension)
            Export-ConsoleRecording -Dashboard $dashboard -RecordingPath $recording -Path $fallbackPath -Width 60 -Height 8
            Get-Content -LiteralPath $fallbackPath -Raw -Encoding UTF8 | Should -Match 'ConsoleMonsterPlayer'
        }
        foreach ($extension in 'md', 'markdown') {
            $markdownPath = Join-Path $TestDrive ('run.' + $extension)
            Export-ConsoleRecording -Dashboard $dashboard -RecordingPath $recording -Path $markdownPath -Width 60 -Height 16
            $markdown = Get-Content -LiteralPath $markdownPath -Raw -Encoding UTF8
            $markdown | Should -Match '^### 00:00:00'
            $markdown | Should -Match '```text'
            $markdown | Should -Match 'Build'
            $markdown | Should -Not -Match '<html|ConsoleMonsterPlayer'
        }

        $dataPath = Join-Path $TestDrive 'run.json'
        $fenced = Export-ConsoleRecording -Dashboard $dashboard -RecordingPath $recording -Format FencedText -Width 60 -Height 8
        $fenced | Should -Be (Export-ConsoleRecording -Dashboard $dashboard -RecordingPath $recording -Format Markdown -Width 60 -Height 8)
        Export-ConsoleRecording -Dashboard $dashboard -RecordingPath $recording -Path $dataPath -Width 60 -Height 8
        $data = Get-Content -LiteralPath $dataPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $data.format | Should -Be 'consolemonster-player'
        $data.width | Should -Be 60
        @($data.frames).Count | Should -BeGreaterThan 1
        (Export-ConsoleRecording -Dashboard $dashboard -RecordingPath $recording -Format PlayerData -Width 60 -Height 8 | ConvertFrom-Json).height | Should -Be 8

        $svgPath = Join-Path $TestDrive 'run.svg'
        Export-ConsoleRecording -Dashboard $dashboard -RecordingPath $recording -Path $svgPath -Width 60 -Height 8
        $svg = Get-Content -LiteralPath $svgPath -Raw -Encoding UTF8
        $svg | Should -Match '@keyframes cm-play'
        $svg | Should -Not -Match '<script'

        $cast = Export-ConsoleRecording -Dashboard $dashboard -RecordingPath $recording -Format Asciicast -Width 60 -Height 8
        $castLines = @($cast -split "`n" | Where-Object { $_ })
        $header = $castLines[0] | ConvertFrom-Json
        $header.version | Should -Be 3
        $header.term.cols | Should -Be 60
        $header.term.rows | Should -Be 8
        foreach ($line in $castLines | Select-Object -Skip 1) {
            $line | Should -Match '^\[\d+(\.\d+)?,"o",".*"\]$'
        }
    }
}
