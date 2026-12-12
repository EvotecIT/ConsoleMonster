Describe 'Show-ConsoleCode, Show-Console -View Json and smart highlighting' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Support\Invoke-TestChild.ps1')
        $script:ModulePath = Join-Path $PSScriptRoot '..\ConsoleMonster.psd1'
        $script:Runtime = [System.Diagnostics.Process]::GetCurrentProcess().Path
        Import-Module $script:ModulePath -Force

        function Invoke-HighlightChild {
            param([Parameter(Mandatory)][string] $Script)
            $lines = @(
                "foreach (`$n in 'NO_COLOR', 'CONSOLEMONSTER_COLOR', 'CONSOLEMONSTER_GLYPHS', 'CONSOLEMONSTER_MODE', 'CI', 'GITHUB_ACTIONS', 'TF_BUILD', 'TERM', 'WT_SESSION', 'COLUMNS', 'LINES') { [Environment]::SetEnvironmentVariable(`$n, `$null) }"
                "Import-Module '$($script:ModulePath)' -Force"
                $Script
            )
            (Invoke-TestChild -Runtime $script:Runtime -Script ($lines -join "`n")) -join "`n"
        }
    }

    It 'shows a file with its name, line numbers and a marked range' {
        $file = Join-Path $TestDrive 'deploy.ps1'
        Set-Content -LiteralPath $file -Value "param(`$Path)`nGet-Item `$Path`nWrite-Host 'done'" -Encoding UTF8
        $text = Invoke-HighlightChild "Show-Console -View Code -Path '$file' -LineNumbers -Highlight '2-3' -Width 60"
        $text | Should -Match 'deploy\.ps1'
        $text | Should -Match 'param\(\$Path\)'
        $text | Should -Match 'Get-Item \$Path'
    }

    It 'returns a view with -AsWidget, detects the language and rejects unknown languages' {
        $view = '{ "a": 1 }' | Show-Console -AsWidget -View Code
        $view.GetType().Name | Should -Be 'CodeView'
        $view.Highlighter.Name | Should -Be 'json'
        { 'x' | Show-Console -Language Klingon -View Code } | Should -Throw '*Unknown language*'
    }

    It 'preserves indentation and the complete function boundary lines without evaluating the script' {
        $scriptText = "# header`n    if (1) { function Test-Selected {`n        throw 'Do not invoke'`n    } }`nfunction Test-Other { 2 }`n"
        $code = $scriptText | Show-Console -View Code -FunctionName Test-Selected -AsWidget -Culture en-US
        $code.Child.FirstLine | Should -Be 2
        $code.Child.Text | Should -Match '(?m)^    if \(1\) \{ function Test-Selected \{$'
        $code.Child.Text | Should -Not -Match 'Test-Other'
        $target = Join-Path $TestDrive 'slide.svg'
        $pages = @($code | Export-ConsoleFrame -Format Svg -LinesPerPage 2 -Path $target -PassThru)
        $pages.Name | Should -Be @('slide-001.svg', 'slide-002.svg')
        (Get-Content -LiteralPath $pages[0].FullName -Raw) | Should -Match 'Donotinvoke'
    }

    It 'rejects a selected source range outside the input' {
        { "one`ntwo" | Show-Console -View Code -SourceLines 2,3 -AsWidget -ErrorAction Stop } |
            Should -Throw '*range must be within the source*'
    }

    It 'keeps PowerShell functions and top-level statements together in paged exports inside the selection' {
        $source = @'
# outside the selection
function Get-First {
    'one'
    'two'
}
if ($true) {
    'three'
    'four'
    'five'
}
function Get-Last {
    'six'
    'seven'
}
# outside again
'@
        $code = $source | Show-Console -View Code -Language PowerShell -SourceLines 2,14 -AsWidget
        $files = @($code | Export-ConsoleFrame -LinesPerPage 6 -Path (Join-Path $TestDrive 'structures.svg') -PassThru)
        $sourcePages = @($files | ForEach-Object { Import-ConsoleCodeFrame -Path $_.FullName })
        $sourcePages.FirstLine | Should -Be @(2, 6, 11)
        $sourcePages.LastLine | Should -Be @(5, 10, 14)
        $sourcePages[0].Source | Should -Match '(?s)^function Get-First.*\}\s*$'
        $sourcePages[1].Source | Should -Match '(?s)^if .*five.*\}\s*$'
        $sourcePages[2].Source | Should -Match '(?s)^function Get-Last.*\}\s*$'

        $advanced = @'
# Script help
# Invocation
param()
begin {
    'one'
    'two'
    'three'
}
process {
    'four'
    'five'
    'six'
}
'@
        $scriptView = $advanced | Show-Console -View Code -Language PowerShell -AsWidget -IndentationGuides
        $scriptPages = @($scriptView.Paginate(6))
        $scriptPages.FirstLine | Should -Be @(1, 4, 9)
        $guide = [char]0x2502
        ($scriptPages[1] | Export-ConsoleFrame -Format Text) | Should -Match "(?m)^${guide}   'one'"
    }

    It 'includes attached help without swallowing unrelated comments or extending ordinary function selection' {
        $source = @'
# Project notes

# .SYNOPSIS
# Reads an item.

function Get-First {
    throw 'Do not execute'
}

# Unrelated note
function Get-Second {
    <#
    .SYNOPSIS
    Uses in-body help.
    #>
}

<#
.SYNOPSIS
Attached block help.
#>
<#
.DESCRIPTION
A second adjacent help section.
#>
function Get-Third { 3 }
'@
        $regular = $source | Show-Console -View Code -FunctionName Get-First -AsWidget
        $regular.FirstLine | Should -Be 6
        $withHelp = $source | Show-Console -View Code -FunctionName Get-First -IncludeHelp -AsWidget
        $withHelp.FirstLine | Should -Be 3
        $withHelp.Text | Should -Match '(?s)^# \.SYNOPSIS.*Reads an item.*Do not execute'
        $withHelp.Text | Should -Not -Match 'Project notes|Get-Second'
        $inside = $source | Show-Console -View Code -FunctionName Get-Second -IncludeHelp -AsWidget
        $inside.FirstLine | Should -Be 11
        $inside.Text | Should -Match 'Uses in-body help'
        $inside.Text | Should -Not -Match 'Unrelated note'
        $block = $source | Show-Console -View Code -FunctionName Get-Third -IncludeHelp -AsWidget
        $block.FirstLine | Should -Be 18
        $block.Text | Should -Match 'Attached block help'
        $block.Text | Should -Match 'A second adjacent help section'
        { $source | Show-Console -View Code -SourceLines 1,2 -IncludeHelp -AsWidget -ErrorAction Stop } |
            Should -Throw '*IncludeHelp requires FunctionName*'
    }

    It 'renders opt-in scope guides without changing the source or the original widget' {
        $source = "function Get-ItemFrame {`n    if (`$true) {`n        @{`n            Status = 'Ready'`n        }`n    }`n}"
        $code = $source | Show-Console -View Code -Language PowerShell -AsWidget
        $guide = [char]0x2502
        ($code | Export-ConsoleFrame -Format Text) | Should -Not -Match $guide
        $shown = $source | Show-Console -View Code -Language PowerShell -IndentationGuides -AsWidget
        ($shown | Export-ConsoleFrame -Format Text) | Should -Match "(?m)^${guide}   ${guide}   ${guide}   Status"
        ($code | Export-ConsoleFrame -Format Text -IndentationGuides) | Should -Match "(?m)^${guide}   ${guide}   ${guide}   Status"
        $code.IndentationGuides | Should -BeFalse

        $target = Join-Path $TestDrive 'scopes.svg'
        $shown | Export-ConsoleFrame -Path $target
        $restored = Import-ConsoleCodeFrame -Path $target
        $restored.Source | Should -BeExactly $source
        $restored.Language | Should -BeExactly 'powershell'
        $shown | Export-ConsoleFrame -Path $target -NoCodeSource
        { Import-ConsoleCodeFrame -Path $target -ErrorAction Stop } | Should -Throw '*no ConsoleMonster code source*'
    }

    It 'retires unedited pages when a shorter code export replaces them' {
        $target = Join-Path $TestDrive 'code.txt'
        $code = "one`ntwo`nthree" | Show-Console -View Code -AsWidget
        $second = Join-Path $TestDrive 'code-002.txt'
        $edited = Join-Path $TestDrive 'code-003.txt'
        $unrelated = Join-Path $TestDrive 'code-007.txt'
        $code | Export-ConsoleFrame -LinesPerPage 1 -Path $target -PassThru |
            ForEach-Object { if ($_.FullName -eq $edited) { Set-Content -LiteralPath $_.FullName -Value 'edited after export' } }
        Test-Path -LiteralPath $second | Should -BeTrue
        Set-Content -LiteralPath $unrelated -Value 'independent file'
        $code | Export-ConsoleFrame -LinesPerPage 3 -Path $target
        Get-Content -LiteralPath $target -Raw | Should -Match '(?s)one.*two.*three'
        Test-Path -LiteralPath (Join-Path $TestDrive 'code-001.txt') | Should -BeFalse
        Test-Path -LiteralPath $second | Should -BeFalse
        Get-Content -LiteralPath $edited | Should -Be 'edited after export'
        Get-Content -LiteralPath $unrelated | Should -Be 'independent file'
        $retired = @(Get-ChildItem -LiteralPath (Join-Path $TestDrive '.consolemonster-retired') -Recurse -Force -Filter 'code-002.txt')
        $retired.Count | Should -Be 1
        Get-Content -LiteralPath $retired[0].FullName -Raw | Should -Match 'two'
    }

    It 'checks all numbered pages before publishing and replaces only unedited exports' {
        $target = Join-Path $TestDrive 'report.txt'
        $first = Join-Path $TestDrive 'report-001.txt'
        $second = Join-Path $TestDrive 'report-002.txt'
        $original = "before`nsecond" | Show-Console -View Code -AsWidget
        $updated = "after`nrevised" | Show-Console -View Code -AsWidget
        Set-Content -LiteralPath $second -Value 'unrelated'
        { $original | Export-ConsoleFrame -LinesPerPage 1 -Path $target -ErrorAction Stop } | Should -Throw '*report-002.txt*'
        Test-Path -LiteralPath $first | Should -BeFalse
        Get-Content -LiteralPath $second | Should -BeExactly 'unrelated'

        Move-Item -LiteralPath $second -Destination (Join-Path $TestDrive 'unrelated.txt')
        $original | Export-ConsoleFrame -LinesPerPage 1 -Path $target
        $updated | Export-ConsoleFrame -LinesPerPage 1 -Path $target
        Get-Content -LiteralPath $first -Raw | Should -Match 'after'
        Get-Content -LiteralPath $second -Raw | Should -Match 'revised'

        Set-Content -LiteralPath $second -Value 'edited after export'
        { $original | Export-ConsoleFrame -LinesPerPage 1 -Path $target -ErrorAction Stop } | Should -Throw '*report-002.txt*'
        Get-Content -LiteralPath $first -Raw | Should -Match 'after'
        Get-Content -LiteralPath $second | Should -BeExactly 'edited after export'
    }

    It 'stops before publishing if a directory blocks a page or the receipt' {
        $folder = (New-Item -ItemType Directory -Path (Join-Path $TestDrive 'partial-export')).FullName
        $target = Join-Path $folder 'partial.txt'
        $first = Join-Path $folder 'partial-001.txt'
        $blocked = Join-Path $folder 'partial-002.txt'
        $null = New-Item -ItemType Directory -Path $blocked
        $code = "one`ntwo`nthree" | Show-Console -View Code -AsWidget
        { $code | Export-ConsoleFrame -LinesPerPage 1 -Path $target -ErrorAction Stop } | Should -Throw
        Test-Path -LiteralPath $first | Should -BeFalse
        Test-Path -LiteralPath $blocked -PathType Container | Should -BeTrue

        Move-Item -LiteralPath $blocked -Destination (Join-Path $folder 'previous-block')
        $receipt = Join-Path (Join-Path $folder '.consolemonster-pages') 'partial.txt'
        $null = New-Item -ItemType Directory -Path $receipt
        { $code | Export-ConsoleFrame -LinesPerPage 1 -Path $target -ErrorAction Stop } | Should -Throw
        Test-Path -LiteralPath $first | Should -BeFalse
    }

    It 'records page ownership before publishing and keeps the last receipt through a write failure' {
        $folder = (New-Item -ItemType Directory -Path (Join-Path $TestDrive 'receipt-failure')).FullName
        $target = Join-Path $folder 'owned.txt'
        $assembly = (Get-Command Export-ConsoleFrame).ImplementingType.Assembly
        $writer = $assembly.GetType('ConsoleMonster.PowerShell.PagedFrameFiles', $true)
        $flags = [Reflection.BindingFlags]'Instance,NonPublic'
        $ctor = $writer.GetConstructor($flags, $null, [type[]] @([string], [int]), $null)
        $files = $ctor.Invoke([object[]] @($target.PSObject.BaseObject, 2))
        $writePage = $writer.GetMethod('WritePage', $flags)
        $receipt = Join-Path (Join-Path $folder '.consolemonster-pages') 'owned.txt'
        $saved = Join-Path $folder 'saved-receipt'
        try {
            $writeFirst = [Action[string]] { param($path) [IO.File]::WriteAllText($path, 'first') }
            $firstPage = $writePage.Invoke($files, [object[]] @(0, $writeFirst.PSObject.BaseObject))
            [IO.File]::Move($receipt, $saved)
            $null = [IO.Directory]::CreateDirectory($receipt)
            try {
                $writeSecond = [Action[string]] { param($path) [IO.File]::WriteAllText($path, 'second') }
                { $writePage.Invoke($files, [object[]] @(1, $writeSecond.PSObject.BaseObject)) } | Should -Throw
                Test-Path -LiteralPath (Join-Path $folder 'owned-002.txt') | Should -BeFalse
            } finally {
                [IO.Directory]::Delete($receipt)
                [IO.File]::Move($saved, $receipt)
            }
        } finally {
            $files.Dispose()
        }
        'replacement' | Show-Console -View Code -AsWidget | Export-ConsoleFrame -Path $target
        Test-Path -LiteralPath $firstPage | Should -BeFalse
        Get-Content -LiteralPath $target -Raw | Should -Match 'replacement'
    }

    It 'converts objects to JSON with Show-ConsoleJson' {
        $view = [pscustomobject] @{ Name = 'alpha'; Count = 7; Tags = @('a', 'b') } | Show-Console -AsWidget -View Json
        $view.Text | Should -Match '"Name":\s+"alpha"'
        $view.Highlighter.Name | Should -Be 'json'
        $text = Invoke-HighlightChild "'{""ok"": true}' | Show-Console -View Json"
        $text | Should -Match '"ok": true'
    }

    It 'writes JSON through the shared value rules: re-indented strings, mixed arrays, any key, cycles, no warnings' {
        $text = Invoke-HighlightChild @'
'== string'; '{"a":1,"b":[1,2]}' | Show-Console  -View Json -AsWidget | Export-ConsoleFrame -Format Text
'== plain'; 'hello' | Show-Console  -View Json -AsWidget | Export-ConsoleFrame -Format Text
'== mixed'; Show-Console -InputObject @(1, 'two', @{ k = 3 }, $null)  -View Json -AsWidget | Export-ConsoleFrame -Format Text
'== keys'; @{ 1 = 'one'; [guid]::Empty = 2 } | Show-Console  -View Json -AsWidget | Export-ConsoleFrame -Format Text
'== cycle'; $a = [pscustomobject] @{ Name = 'a' }; $a | Add-Member -NotePropertyName Self -NotePropertyValue $a; $a | Show-Console  -View Json -AsWidget | Export-ConsoleFrame -Format Text
'@
        $parts = $text -split '== \w+'
        $parts[1] | Should -Match '"b": \[\s*1,\s*2\s*\]'
        $parts[2].Trim() | Should -Be '"hello"'
        $parts[3] | Should -Match '\[\s*1,\s*"two",\s*\{\s*"k": 3\s*\},\s*null\s*\]'
        $parts[4] | Should -Match '"1": "one"'
        $parts[4] | Should -Match '"00000000-0000-0000-0000-000000000000": 2'
        $parts[5] | Should -Match '"Self": "\(cycle\)"'
        $parts[5] | Should -Not -Match 'WARNING|truncated'
    }

    It 'highlights table columns and log markup with Smart' {
        $text = Invoke-HighlightChild @'
[pscustomobject] @{ Host = 'srv1'; Address = '10.0.0.12'; Seen = '2026-10-17 14:03' } | Show-ConsoleTable -Property Host, @{ Name = 'Address'; Highlight = 'Smart' }, @{ Name = 'Seen'; Highlight = 'Smart' }
try { [pscustomobject] @{ A = 1 } | Show-ConsoleTable -Property @{ Name = 'A'; Highlight = 'Nope' } } catch { "ERR=$($_.Exception.Message)" }
'@
        $text | Should -Match '10\.0\.0\.12'
        $text | Should -Match 'ERR=.*Unknown highlight language'
        $markup = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Highlighting.HighlightStyles'))::ToMarkup('took 412ms from 10.0.0.12 [x]', ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Highlighting.Highlighters'))::Smart)
        $markup | Should -Be 'took [series3]412ms[/] from [series6]10.0.0.12[/] [[x]]'
    }
}
