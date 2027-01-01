Describe 'Structured Show-Console cmdlets' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Support\Invoke-TestChild.ps1')
        $script:ModulePath = Join-Path $PSScriptRoot '..\ConsoleMonster.psd1'
        $script:Runtime = [System.Diagnostics.Process]::GetCurrentProcess().Path

        # Runs a script in a child process of the same runtime with redirected output, plain mode and en-US culture, so the
        # output is deterministic text without escape codes.
        function Invoke-FormatChild {
            param([Parameter(Mandatory)][string] $Script)
            $lines = [System.Collections.Generic.List[string]]::new()
            $lines.Add("foreach (`$n in 'NO_COLOR', 'CONSOLEMONSTER_COLOR', 'CONSOLEMONSTER_GLYPHS', 'CONSOLEMONSTER_MODE', 'CI', 'GITHUB_ACTIONS', 'TF_BUILD', 'TERM', 'COLORTERM', 'WT_SESSION', 'COLUMNS', 'LINES') { [Environment]::SetEnvironmentVariable(`$n, `$null) }")
            $lines.Add("`$env:CONSOLEMONSTER_MODE = 'plain'")
            $lines.Add("[System.Threading.Thread]::CurrentThread.CurrentCulture = [System.Globalization.CultureInfo]::GetCultureInfo('en-US')")
            $lines.Add("Import-Module '$($script:ModulePath)' -Force")
            $lines.Add('$artifacts = @(')
            $lines.Add("    [pscustomobject] @{ Name = 'ConsoleMonster.2.0.0.nupkg'; Kind = 'NuGet'; Length = 1482113; Time = [timespan]::FromSeconds(48); Path = 'C:\Build\Artefacts\Packed\ConsoleMonster.2.0.0.nupkg'; Notes = '' }")
            $lines.Add("    [pscustomobject] @{ Name = 'ConsoleMonster-2.0.0.zip'; Kind = 'Module'; Length = 2904576; Time = [timespan]::FromSeconds(12); Path = 'C:\Build\Artefacts\Packed\ConsoleMonster-2.0.0.zip'; Notes = 'signed' }")
            $lines.Add("    [pscustomobject] @{ Name = 'Docs.zip'; Kind = 'Module'; Length = 51302; Time = [timespan]::FromSeconds(1); Path = 'C:\Build\Artefacts\Packed\Docs.zip'; Notes = `$null }")
            $lines.Add(')')
            $lines.Add($Script)
            $output = Invoke-TestChild -Runtime $script:Runtime -Script ($lines -join "`n")
            ($output | ForEach-Object { "$_" }) -join "`n"
        }
    }

    It 'selects tree members through the current Property contract' {
        Import-Module $script:ModulePath -Force
        $text = [pscustomobject]@{ Name = 'one'; Secret = 'hidden'; Port = 8080 } | Show-Console -View Tree -Property Port -AsWidget | Export-ConsoleFrame -Format Text
        $text | Should -Match '8080'
        $text | Should -Not -Match 'hidden'
        $script:calculatedReads = 0
        $item = [pscustomobject]@{
            Name = 'one'; Count = 3; Secret = 'hidden'
            Child = [pscustomobject]@{ Name = 'inner'; Count = 7; Secret = 'nested-hidden' }
        }
        $twice = @{ Name = 'Twice'; Expression = { $script:calculatedReads++; $_.Count * 2 } }
        $mixed = $item | Show-Console -View Tree -Property Name, $twice -AsWidget | Export-ConsoleFrame -Format Text
        $mixed | Should -Match 'Twice\s+6'
        $script:calculatedReads | Should -Be 1

        $script:calculatedReads = 0
        $nested = $item | Show-Console -View Tree -Property Name, $twice, 'Ch*' -Depth 3 -AsWidget | Export-ConsoleFrame -Format Text
        $nested | Should -Match 'Child'
        $nested | Should -Match 'Name\s+inner'
        ([regex]::Matches($nested, 'Twice')).Count | Should -Be 1
        $script:calculatedReads | Should -Be 1
        $nested | Should -Not -Match 'hidden'

        $script:calculatedReads = 0
        $excluded = $item | Show-Console -View Tree -Property Name, $twice, 'Ch*' -Exclude Twice -Depth 3 -AsWidget | Export-ConsoleFrame -Format Text
        $excluded | Should -Match 'Name\s+inner'
        $excluded | Should -Not -Match 'Twice|hidden'
        $script:calculatedReads | Should -Be 0

        $alias = $item | Show-Console -View Tree -Property @{ Name = 'Name'; Expression = { 'selected-name' } } -AsWidget | Export-ConsoleFrame -Format Text
        $alias | Should -Match 'Name\s+selected-name'
        $empty = $item | Show-Console -View Tree -Property @{ Name = 'EmptyValue'; Expression = { $null } } -AsWidget | Export-ConsoleFrame -Format Text
        $empty | Should -Match ('EmptyValue\s+' + [char]0x2014)
    }

    It 'keeps collection element identities at the tree depth limit' {
        $text = Invoke-FormatChild -Script @'
$item = [pscustomobject]@{ Name = 'root'; Children = @([pscustomobject]@{ Name = 'alpha' }, [pscustomobject]@{ Name = 'beta' }) }
$item | Show-Console -View Tree -Depth 1  -AsWidget | Export-ConsoleFrame -Format Text
'@
        $text | Should -Match 'alpha'
        $text | Should -Match 'beta'
        $text | Should -Not -Match 'PSCustomObject \(depth limit\)'
    }

    It 'uses a registered key for root and depth-limit identities' {
        $text = Invoke-FormatChild -Script @'
Register-ConsoleView -TypeName 'Example.Identity' -Property @{ Name = 'Label'; Expression = { $_.Label }; Key = $true }, 'Name'
$child = [pscustomobject]@{ Name = 'fallback'; Label = 'preferred' }
$child.PSObject.TypeNames.Insert(0, 'Example.Identity')
$child | Show-Console -View Tree -Depth 1  -AsWidget | Export-ConsoleFrame -Format Text
[pscustomobject]@{ Children = @($child) } | Show-Console -View Tree -Depth 1  -AsWidget | Export-ConsoleFrame -Format Text
'@
        @([regex]::Matches($text, 'preferred')).Count | Should -BeGreaterThan 1
    }

    It 'uses registered property names as the default tree fields' {
        $text = Invoke-FormatChild -Script @'
$item = [pscustomobject]@{ Name = 'root'; Label = 'shown'; Extra = 'hidden' }
$item.PSObject.TypeNames.Insert(0, 'Example.Fields')
Register-ConsoleView -TypeName 'Example.Fields' -Property 'Label'
$item | Show-Console -View Tree -Depth 1  -AsWidget | Export-ConsoleFrame -Format Text
'@
        $text | Should -Match 'Label\s+shown'
        $text | Should -Not -Match 'Extra\s+hidden'
    }

    It 'uses calculated registered fields as the default tree fields' {
        $text = Invoke-FormatChild -Script @'
$item = [pscustomobject]@{ Name = 'root'; Used = 12; Extra = 'hidden' }
$item.PSObject.TypeNames.Insert(0, 'Example.Calculated')
Register-ConsoleView -TypeName 'Example.Calculated' -Property 'Name', @{ Name = 'Utilization'; Expression = { $_.Used * 2 } }
$item | Show-Console -View Tree -Depth 1  -AsWidget | Export-ConsoleFrame -Format Text
'@
        $text | Should -Match 'Utilization\s+24'
        $text | Should -Not -Match 'Extra\s+hidden'
    }

    It 'shows file and folder names in the Unix file view tree' -Skip:$IsWindows {
        $folder = Join-Path ([IO.Path]::GetTempPath()) ("cm-tree-" + [guid]::NewGuid().ToString('N'))
        $null = New-Item -ItemType Directory -Path $folder
        try {
            Set-Content -LiteralPath (Join-Path $folder 'tree-file.txt') -Value 'x'
            $text = Invoke-FormatChild -Script @"
Get-Item -LiteralPath '$folder' | Show-Console -View Tree -Depth 1 -AsWidget | Export-ConsoleFrame -Format Text
Get-Item -LiteralPath '$(Join-Path $folder 'tree-file.txt')' | Show-Console -View Tree -Depth 1 -AsWidget | Export-ConsoleFrame -Format Text
"@
            # The registered view's Name column returns a table cell; the tree shows the name, never the cell's members.
            $text | Should -Match ('(?m)^' + [regex]::Escape((Split-Path $folder -Leaf)) + '\s*$') -Because $text
            $text | Should -Match '(?m)^tree-file\.txt\s*$' -Because $text
            $text | Should -Not -Match 'TableCell|Markup|HasValue|\[accent\]' -Because $text
        } finally {
            Remove-Item -LiteralPath $folder -Recurse -Force
        }
    }

    It 'does not evaluate calculated fields or unrelated getters when excluding members' {
        $text = Invoke-FormatChild -Script @'
$script:reads = 0
$item = [pscustomobject]@{ Name = 'root'; Secret = 'hidden' }
$item | Add-Member ScriptProperty Other { $script:reads++; 'unrelated' }
$item.PSObject.TypeNames.Insert(0, 'Example.CalculatedFiltered')
Register-ConsoleView -TypeName 'Example.CalculatedFiltered' -Property 'Name', @{ Name = 'Computed'; Expression = { $script:reads++; $_.Secret } }
$item | Show-Console -View Tree -Depth 1 -Exclude Secret -WarningAction SilentlyContinue  -AsWidget | Export-ConsoleFrame -Format Text
"READS=$script:reads"
'@
        $text | Should -Match 'Name\s+root'
        $text | Should -Match 'READS=0'
    }

    It 'uses a meaningful ToString when the object has no identity fields' {
        $text = Invoke-FormatChild -Script @'
Add-Type 'public sealed class LabelOnly { public override string ToString() { return "friendly label"; } }'
[LabelOnly]::new() | Show-Console -View Tree -Depth 1  -AsWidget | Export-ConsoleFrame -Format Text
'@
        $text | Should -Match 'friendly label'
    }

    It 'preserves allowed depth-limit identities without reading excluded identity getters' {
        $text = Invoke-FormatChild -Script @'
$script:reads = 0
$child = [pscustomobject]@{ Secret = 'hidden' }
$child | Add-Member ScriptProperty Name { $script:reads++; 'alpha' }
$root = [pscustomobject]@{ Child = $child }
$root | Show-Console -View Tree -Depth 0 -Exclude Secret  -AsWidget | Export-ConsoleFrame -Format Text
$script:reads = 0
$root | Show-Console -View Tree -Depth 0 -Exclude Name  -AsWidget | Export-ConsoleFrame -Format Text
"READS=$script:reads"
'@
        $text | Should -Match 'Child\s+alpha'
        $text | Should -Match 'READS=0'
    }

    It 'uses an allowed default display property at the depth limit' {
        $text = Invoke-FormatChild -Script @'
$child = [pscustomobject]@{ Label = 'friendly'; Secret = 'hidden' }
$default = [System.Management.Automation.PSNoteProperty]::new('DefaultDisplayProperty', 'Label')
$child | Add-Member MemberSet PSStandardMembers ([System.Management.Automation.PSMemberInfo[]] @($default))
[pscustomobject]@{ Child = $child } | Show-Console -View Tree -Depth 0 -Exclude Secret  -AsWidget | Export-ConsoleFrame -Format Text
'@
        $text | Should -Match 'Child\s+friendly'
        $text | Should -Not -Match 'hidden'
    }

    It 'bounds root identity reads and reports the node limit accurately' {
        $text = Invoke-FormatChild -Script @'
$script:reads = 0
$item = [pscustomobject]@{}
$item | Add-Member ScriptProperty Name { $script:reads++; 'alpha' }
$item | Add-Member ScriptProperty DisplayName { $script:reads++; 'Alpha Service' }
$item | Show-Console -View Tree -MaxNodes 1  -AsWidget | Export-ConsoleFrame -Format Text
"READS=$script:reads"
'@
        $text | Should -Match 'READS=1'
        $text | Should -Match 'node limit reached'
        $text | Should -Not -Match 'time budget reached'
    }

    It 'summarizes empty fields and repeated getter errors across tree roots' {
        $text = Invoke-FormatChild -Script @'
$items = 1..2 | ForEach-Object {
    $item = [pscustomobject]@{ Name = "item$_"; Empty = $null }
    $item | Add-Member ScriptProperty Broken { throw 'sensitive error details' }
    $item
}
$items | Show-Console -View Tree -Depth 1  -AsWidget | Export-ConsoleFrame -Format Text
'@
        $text | Should -Match '\+1 empty'
        @([regex]::Matches($text, 'Broken unavailable for 2 items')).Count | Should -Be 1
        $text | Should -Not -Match 'sensitive error details'
    }

    It 'keeps explicitly requested empty fields while shortening a getter error' {
        $text = Invoke-FormatChild -Script @'
$item = [pscustomobject]@{ Name = 'item'; Empty = $null }
$item | Add-Member ScriptProperty Broken { throw 'sensitive error details' }
$item | Show-Console -View Tree -Property * -Depth 1  -AsWidget | Export-ConsoleFrame -Format Text
'@
        $text | Should -Match 'Empty'
        $text | Should -Match 'unavailable'
        $text | Should -Not -Match 'sensitive error details'
    }

    It 'identifies access-denied getters without displaying their exception details' {
        $text = Invoke-FormatChild -Script @'
$item = [pscustomobject]@{ Name = 'item' }
$item | Add-Member ScriptProperty Secret { throw 'Access is denied. Private details.' }
$item | Show-Console -View Tree -Property * -Depth 1  -AsWidget | Export-ConsoleFrame -Format Text
'@
        $text | Should -Match 'access denied'
        $text | Should -Not -Match 'Private details'
    }

    It 'uses default display properties for a tree and allows all properties explicitly' {
        $text = Invoke-FormatChild -Script @'
$item = [pscustomobject] @{ Name = 'web01'; Label = 'selected'; Extra = 'hidden' }
$set = New-Object System.Management.Automation.PSPropertySet('DefaultDisplayPropertySet', [string[]]@('Label'))
$item | Add-Member -MemberType MemberSet -Name PSStandardMembers -Value $set -ErrorAction Stop
"DEFAULT_BEGIN"
$item | Show-Console -View Tree   -AsWidget | Export-ConsoleFrame -Format Text -Width 80
"ALL_BEGIN"
$item | Show-Console -View Tree -Property *   -AsWidget | Export-ConsoleFrame -Format Text -Width 80
'@
        $parts = $text -split 'ALL_BEGIN'
        $parts[0] | Should -Match 'web01'
        $parts[0] | Should -Match 'Label\s+selected'
        $parts[0] | Should -Not -Match 'Extra\s+hidden'
        $parts[1] | Should -Match 'Extra\s+hidden'
    }

    It 'does not read excluded identity getters and retains full object-explorer members' {
        $text = Invoke-FormatChild -Script @'
$global:identityReads = 0
$item = [pscustomobject] @{ Label = 'shown'; Extra = 'available' }
$item | Add-Member -MemberType ScriptProperty -Name Name -Value { $global:identityReads++; 'hidden' }
$set = New-Object System.Management.Automation.PSPropertySet('DefaultDisplayPropertySet', [string[]]@('Label'))
$item | Add-Member -MemberType MemberSet -Name PSStandardMembers -Value $set -ErrorAction Stop
$null = $item | Show-Console -View Tree -Exclude Name  -AsWidget | Export-ConsoleFrame -Format Text
"READS=$global:identityReads"
$item | Show-Console -View Tree -Property * -AsWidget | Export-ConsoleFrame -Format Text -Width 80
'@
        $text | Should -Match 'READS=0'
        $text | Should -Match 'Extra\s+available'
    }

    It 'formats a table with presenters and a totals row as plain text' {
        $text = Invoke-FormatChild -Script "`$artifacts | Show-ConsoleTable -ShowTotals -Width 100 -Property Name, Kind, @{ Name = 'Length'; Header = 'Size'; Presenter = 'Bytes' }, @{ Name = 'Time'; Presenter = 'Duration' }"
        $text | Should -Match 'Size'
        $text | Should -Match '1\.41 MB'
        $text | Should -Match 'Total\s+\|\s+\|\s+4\.23 MB\s+\|\s+1 m 01 s'
        $text.IndexOf([char] 27) | Should -Be -1
    }

    It 'formats numbers with -Culture and CONSOLEMONSTER_CULTURE instead of the current culture' {
        $props = "Name, @{ Name = 'Length'; Header = 'Size'; Presenter = 'Bytes' }"
        $polish = Invoke-FormatChild -Script "`$artifacts | Show-ConsoleTable -Culture pl-PL -Width 100 -Property $props"
        $polish | Should -Match '1,41 MB'
        $env:CONSOLEMONSTER_CULTURE = 'pl-PL'
        try {
            $fromEnvironment = Invoke-FormatChild -Script "`$artifacts | Show-ConsoleTable -Width 100 -Property $props"
            $explicit = Invoke-FormatChild -Script "`$artifacts | Show-ConsoleTable -Culture en-US -Width 100 -Property $props"
        } finally {
            $env:CONSOLEMONSTER_CULTURE = $null
        }
        $fromEnvironment | Should -Match '1,41 MB'
        $explicit | Should -Match '1\.41 MB'
    }

    It 'hides low-priority columns with a footer and switches to cards when narrow' {
        $props = "Name, Kind, @{ Name = 'Length'; Presenter = 'Bytes'; Priority = 5 }, @{ Name = 'Path'; Overflow = 'TruncateMiddle'; Priority = 0; MinWidth = 24 }"
        $hidden = Invoke-FormatChild -Script "`$artifacts | Show-ConsoleTable -Width 60 -CardsBelow 0 -Property $props"
        $hidden | Should -Match '\+1 column \(Path\)'
        $cards = Invoke-FormatChild -Script "`$artifacts | Show-ConsoleTable -Width 40 -Property $props"
        $cards | Should -Match '3 records'
        $cards | Should -Match 'Docs\.zip'
        $cards | Should -Match 'Path\s+C:\\Build'
    }

    It 'evaluates calculated properties, groups with subtotals and limits to the top rows' {
        $text = Invoke-FormatChild -Script "`$artifacts | Show-ConsoleTable -GroupBy Kind -ShowTotals -MaxRows 2 -Width 90 -Property Name, @{ Name = 'KB'; Expression = { [math]::Round(`$_.Length / 1KB) }; Aggregate = 'Sum' }"
        # Groups are sorted by key: the two Module rows come first and -Top 2 shows only them.
        $text | Should -Match 'Module\D{1,8}2'
        $text | Should -Not -Match 'nupkg'
        $text | Should -Match 'Subtotal\s+\|\s+2,886'
        $text | Should -Match 'Showing 2 of 3'
    }

    It 'keeps the input order of groups with -NoSort' {
        $text = Invoke-FormatChild -Script "`$artifacts | Show-ConsoleTable -GroupBy Kind -NoSort -ShowTotals -MaxRows 2 -Width 90 -Property Name, @{ Name = 'KB'; Expression = { [math]::Round(`$_.Length / 1KB) }; Aggregate = 'Sum' }"
        $text | Should -Match 'NuGet\D{1,8}1'
        $text | Should -Match 'Subtotal\s+\|\s+1,447'
        $text | Should -Match 'Showing 2 of 3'
    }

    It 'hides the column that repeats the group key, compared by where its values come from' {
        # The process view's ProcessName column is an alias of Name; a calculated { $_.Kind } column reads Kind.
        $text = Invoke-FormatChild -Script @'
$p = Get-Process -Id $PID
'== byname'; @($p, $p) | Show-ConsoleTable -GroupBy Name -Width 100
'== byalias'; @($p, $p) | Show-ConsoleTable -GroupBy ProcessName -Width 100
'== shown'; @($p, $p) | Show-ConsoleTable -GroupBy Name -ShowGroupColumn -Width 100
'== single'; $p | Show-ConsoleTable -GroupBy Name -Width 100
'== calculated'; $artifacts | Show-ConsoleTable -GroupBy Kind -Width 100 -Property @{ Name = 'Label'; Expression = { $_.Kind } }, Name
'@
        $parts = $text -split '== \w+'
        $parts[1] | Should -Not -Match 'ProcessName'
        $parts[1] | Should -Match '(pwsh|powershell)\D{1,4}2'
        $parts[2] | Should -Not -Match 'ProcessName'
        $parts[3] | Should -Match 'ProcessName'
        # A single row stays a table, under its group heading.
        $parts[4] | Should -Match '(pwsh|powershell)\D{1,4}1'
        $parts[4] | Should -Not -Match 'ProcessName'
        $parts[5] | Should -Not -Match 'Label'
        $parts[5] | Should -Match 'Module\D{1,4}2'
    }

    It 'shows the numbers of a column with the decimals the column needs' {
        $text = Invoke-FormatChild -Script "@([pscustomobject] @{ Name = 'a'; Cpu = 7.0 }, [pscustomobject] @{ Name = 'b'; Cpu = 11.75 }, [pscustomobject] @{ Name = 'c'; Cpu = 3 }) | Show-ConsoleTable -Width 60"
        $text | Should -Match '\|\s+7\.00 \|'
        $text | Should -Match '\|\s+11\.75 \|'
        $text | Should -Match '\|\s+3\.00 \|'
    }

    It 'wraps long text onto three lines unless -Wrap is given, and keeps short values whole' {
        $script = "`$rows = @([pscustomobject] @{ Name = 'a'; Enabled = `$true; Notes = ('word ' * 60) }, [pscustomobject] @{ Name = 'b'; Enabled = `$false; Notes = 'short' })"
        $default = Invoke-FormatChild -Script "$script; `$rows | Show-ConsoleTable -Width 50"
        $all = Invoke-FormatChild -Script "$script; `$rows | Show-ConsoleTable -Width 50 -Wrap"
        @($default -split "`n" | Where-Object { $_ -match '^\|' }).Count | Should -Be 5
        $default | Should -Match '\.\.\. \|'
        @($all -split "`n" | Where-Object { $_ -match '^\|' }).Count | Should -BeGreaterThan 5
        $default | Should -Match '\| yes\s+\|'
    }

    It 'marks status fields in Show-Console -View List records too' {
        $text = Invoke-FormatChild -Script "[pscustomobject] @{ Name = 'a'; Status = 'Failed'; Health = 'Healthy' } | Show-Console -View List -Width 60"
        $text | Should -Match '(?m)Status\s+\[FAIL\]\s*$'
        $text | Should -Match '(?m)Health\s+\[OK\] Healthy\s*$'
    }

    It 'marks status columns with PowerShell''s own words in Show-ConsoleTable' {
        $text = Invoke-FormatChild -Script "@([pscustomobject] @{ Name = 'a'; Status = 'Success' }, [pscustomobject] @{ Name = 'b'; Status = 'Warning' }, [pscustomobject] @{ Name = 'c'; Status = 'Error' }) | Show-ConsoleTable -Width 60"
        $text | Should -Match '\| a\s+\| \[OK\] Success\s+\|'
        $text | Should -Match '\| b\s+\| \[WARN\]\s+\|'
        $text | Should -Match '\| c\s+\| \[FAIL\] Error\s+\|'
    }

    It 'uses a table or record command explicitly and puts object content in a panel' {
        $text = Invoke-FormatChild -Script @'
'== one'; [pscustomobject] @{ Name = 'alpha'; Port = 8080; Size = 3 } | Show-ConsoleTable -Width 60
'== record'; [pscustomobject] @{ Name = 'alpha'; Port = 8080; Size = 3 } | Show-Console -View List -Width 60
'== panel'; New-ConsolePanel -Title 'Server' -Content ([pscustomobject] @{ Name = 'alpha'; Port = 8080 }) | Show-Console -Width 60
'@
        $parts = $text -split '== \w+'
        $parts[1] | Should -Match '\| Name\s+\| Port \| Size \|'
        $parts[1] | Should -Match '\| alpha \|\s+8080 \|'
        $parts[2] | Should -Match '(?m)^alpha\s*$'
        $parts[2] | Should -Match 'Port\s+8080'
        $parts[3] | Should -Match 'Server'
        $parts[3] | Should -Match 'Port\s+8080'
    }

    It 'uses the shared tree depth by default and honors an explicit shallow depth' {
        $fixture = (Join-Path $PSScriptRoot 'Support/WideTreeFixture.cs').Replace("'", "''")
        $text = Invoke-FormatChild -Script (@'
Add-Type -Path '__FIXTURE__'
$wide = [ConsoleMonsterWideTreeFixture]::new()
"DEFAULT=$(($wide | Show-Console  -View Tree -AsWidget | Export-ConsoleFrame -Format Text).TrimEnd().Split("`n").Count)"
"SHALLOW=$(($wide | Show-Console -Depth 1  -View Tree -AsWidget | Export-ConsoleFrame -Format Text).TrimEnd().Split("`n").Count)"
"SMALL=$(([pscustomobject] @{ a = 1; b = @{ c = @{ d = 1 } } } | Show-Console  -View Tree -AsWidget | Export-ConsoleFrame -Format Text).TrimEnd().Split("`n").Count)"
'@.Replace('__FIXTURE__', $fixture))
        [int] ($text -replace '(?s).*DEFAULT=(\d+).*', '$1') | Should -BeGreaterThan 300
        [int] ($text -replace '(?s).*SHALLOW=(\d+).*', '$1') | Should -BeLessThan 300
        [int] ($text -replace '(?s).*SMALL=(\d+).*', '$1') | Should -Be 5
    }

    It 'passes objects through with -PassThru' {
        $text = Invoke-FormatChild -Script "`$out = `$artifacts | Show-ConsoleTable -Width 80 -PassThru; 'COUNT=' + @(`$out).Count"
        $text | Should -Match 'COUNT=3'
    }

    It 'respects DefaultDisplayPropertySet when no properties are given' {
        $script = @'
$o = [pscustomobject] @{ Name = 'svc1'; Status = 'Running'; Secret = 'x'; Path = 'C:\svc1.exe' }
$set = [System.Management.Automation.PSPropertySet]::new('DefaultDisplayPropertySet', [string[]] @('Name', 'Status'))
$o | Add-Member -MemberType MemberSet -Name PSStandardMembers -Value ([System.Management.Automation.PSMemberInfo[]] @($set))
@($o, $o) | Show-ConsoleTable -Width 60
'@
        $text = Invoke-FormatChild -Script $script
        $text | Should -Match 'Name\s+\|\s+Status'
        $text | Should -Not -Match 'Secret'
    }

    It 'formats a record list and hides empty values' {
        $text = Invoke-FormatChild -Script "`$artifacts[0] | Show-Console -View List -Width 80 -Property Name, Kind, @{ Name = 'Length'; Presenter = 'Bytes' }, Notes"
        $text | Should -Match 'ConsoleMonster\.2\.0\.0\.nupkg'
        $text | Should -Match 'Length\s+1\.41 MB'
        $text | Should -Not -Match 'Notes'
    }

    It 'uses the presenter of a column for a typed cell in a list, as in a table' {
        $text = Invoke-FormatChild -Script "[pscustomobject] @{ Name = 'a'; N = [ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Widgets.TableCell')::FromValue(1024) } | Show-Console -View List -Width 80 -Property Name, @{ Name = 'N'; Presenter = 'Bytes' }"
        $text | Should -Match 'N\s+1(\.0)? KB'
    }

    It 'shows nested objects and complete child records through tree captures' {
        $script = @'
$cert = [pscustomobject] @{
    Subject = 'CN=mail.evotec.xyz'
    San = @('a.evotec.xyz', 'b.evotec.xyz', 'c.evotec.xyz', 'd.evotec.xyz')
    Chain = @(
        [pscustomobject] @{ Subject = 'CN=mail.evotec.xyz'; Key = 'ECDSA P-256' }
        [pscustomobject] @{ Subject = 'CN=R11'; Key = 'RSA 2048' }
    )
}
$cert | Show-Console -MaxItems 2 -Title 'mail.evotec.xyz' -Width 80 -View Tree
'=====SPLIT====='
$cert | Show-Console -View Tree -Title 'mail.evotec.xyz' -Width 80
'@
        $text = Invoke-FormatChild -Script $script
        $parts = $text -split '=====SPLIT====='
        $parts[0] | Should -Match 'Subject\s+CN=mail\.evotec\.xyz'
        $parts[0] | Should -Match '\+2 more'
        $parts[1] | Should -Match 'Chain\s+2 items'
        $parts[1] | Should -Match 'Subject\s+CN=mail\.evotec\.xyz'
        $parts[1] | Should -Match 'Key\s+ECDSA P-256'
        $parts[1] | Should -Match '(?s)Subject\s+CN=R11.*Key\s+RSA 2048'
    }

    It 'shows a hashtable by its keys and marks cycles' {
        $script = @'
$h = @{ Name = 'root'; Child = @{ A = 1 } }
$h.Self = $h
$h | Show-Console -Depth 3 -Width 80 -View Tree
'@
        $text = Invoke-FormatChild -Script $script
        $text | Should -Match '(?m)^root$'
        $text | Should -Match 'A\s+1'
        $text | Should -Match 'Self\s+\(cycle: \$\)'
        $text | Should -Not -Match 'SyncRoot'
    }

    It 'keeps the title and caption when a single dictionary is shown as a record' {
        $script = @'
@{ a = 1; b = 2; c = 3 } | New-ConsoleTable -Title 'Config' -Caption 'from defaults'   | Export-ConsoleFrame -Format Text -Width 60
'=====SPLIT====='
@(@{ a = 1 }, [pscustomobject] @{ Name = 'svc'; Port = 8080 }) | New-ConsoleTable -Title 'Config'   | Export-ConsoleFrame -Format Text -Width 60
'@
        $text = Invoke-FormatChild -Script $script
        $parts = $text -split '=====SPLIT====='
        # The record's heading line carries the title and, after it, the caption as its summary.
        $parts[0] | Should -Match '(?m)^\s*Config\b.*from defaults'
        $parts[0] | Should -Match 'a\s+1'
        $parts[0] | Should -Not -Match 'Hashtable'
        # The title heads only the first widget: the record, not the table after it.
        ([regex]::Matches($parts[1], 'Config')).Count | Should -Be 1
        $parts[1] | Should -Match 'svc'
    }

    It 'shows a lone dictionary without a heading unless the caller gives a title' {
        $script = @'
@{ Domain = 'evotec.xyz'; Records = 14 } | Show-Console -Width 60
'=====SPLIT====='
@{ Domain = 'evotec.xyz'; Records = 14 } | Show-Console -View List   -AsWidget | Export-ConsoleFrame -Format Text -Width 60
'=====SPLIT====='
@{ Domain = 'evotec.xyz'; Records = 14 } | Show-Console -View List -Title 'Mail' -AsWidget | Export-ConsoleFrame -Format Text -Width 60
'=====SPLIT====='
@{ Name = 'alpha'; Port = 8080 } | Show-Console -View List   -AsWidget | Export-ConsoleFrame -Format Text -Width 60
'@
        $text = Invoke-FormatChild -Script $script
        $parts = $text -split '=====SPLIT====='
        foreach ($part in $parts[0], $parts[1]) {
            $part | Should -Not -Match 'Hashtable'
            $part | Should -Match 'Domain\s+evotec\.xyz'
            $part | Should -Match 'Records\s+14'
        }
        $parts[2] | Should -Match '(?m)^\s*Mail\b'
        $parts[2] | Should -Match 'Domain\s+evotec\.xyz'
        # A Name key is a field like the others, not a heading.
        $parts[3] | Should -Match 'Name\s+alpha'
        $parts[3] | Should -Match 'Port\s+8080'
    }
}
