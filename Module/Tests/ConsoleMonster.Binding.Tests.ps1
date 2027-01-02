Describe 'ConsoleMonster PowerShell property binding' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Support\Invoke-TestChild.ps1')
        $script:ModulePath = (Resolve-Path (Join-Path $PSScriptRoot '..\ConsoleMonster.psd1')).Path
        $script:Runtime = [System.Diagnostics.Process]::GetCurrentProcess().Path

        function Invoke-BindingChild {
            param([Parameter(Mandatory)][string] $Script)
            $lines = @(
                '$ErrorActionPreference = "Stop"'
                "Import-Module '$($script:ModulePath)' -Force -ErrorAction Stop"
                $Script
            )
            $output = Invoke-TestChild -Runtime $script:Runtime -Script ($lines -join "`n")
            if ($LASTEXITCODE -ne 0) {
                throw (($output | ForEach-Object { "$_" }) -join "`n")
            }
            $json = @($output | ForEach-Object { "$_" } | Where-Object { $_ -match '^BINDING:' } | Select-Object -Last 1)
            if ($json.Count -ne 1) {
                throw (($output | ForEach-Object { "$_" }) -join "`n")
            }
            $json[0].Substring(8) | ConvertFrom-Json
        }
    }

    It 'matches wildcard properties in first appearance order without duplicates' {
        $result = Invoke-BindingChild @'
$items = [System.Collections.Generic.List[System.Management.Automation.PSObject]]::new()
$items.Add([System.Management.Automation.PSObject]::AsPSObject([pscustomobject]@{ Name = 'a'; Count = 1 }))
$items.Add([System.Management.Automation.PSObject]::AsPSObject([pscustomobject]@{ Name = 'b'; Color = 'blue'; Count = 2 }))
$columns = ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PropertyBinder'))::Bind($items, [object[]]@('N*', '*ount', 'Name'))
'BINDING:' + (@($columns | ForEach-Object Name) | ConvertTo-Json -Compress)
'@
        $result | Should -Be @('Name', 'Count')
    }

    It 'names the fields a wide object leaves out of a table, a card and an export' {
        $result = Invoke-BindingChild @'
$fields = [ordered]@{}
1..15 | ForEach-Object { $fields["c$_"] = $_ }
$items = 1..4 | ForEach-Object { [pscustomobject] $fields }
$path = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N') + '.txt')
try {
    $items | New-ConsoleTable | Export-ConsoleFrame -Path $path -Width 160
    $export = [IO.File]::ReadAllText($path)
    $items | New-ConsoleTable -CardsBelow 80 | Export-ConsoleFrame -Path $path -Width 40
    $cards = [IO.File]::ReadAllText($path)
} finally { Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue }
$result = [ordered]@{
    Export = $export
    Cards = $cards
    Chosen = ($items | New-ConsoleTable -Property 'c1', 'c15' | Out-String -Width 80)
    Quiet = ($items | New-ConsoleTable -NoHiddenColumns | Out-String -Width 80)
}
'BINDING:' + ($result | ConvertTo-Json -Compress)
'@
        $result.Export | Should -Match '\+3 columns \(c13, c14, c15\)'
        $result.Cards | Should -Match '(?m)^\s*c2\s+2\s*$' -Because 'a card lists one field per line'
        $result.Cards | Should -Match '\+3 columns \(c13, c14, c15\)'
        $result.Chosen | Should -Match 'c15'
        $result.Chosen | Should -Not -Match '\+\d+ column'
        $result.Quiet | Should -Not -Match 'c13'
    }

    It 'keeps sizes and their total when a folder is in the listing' {
        $result = Invoke-BindingChild @'
$folder = Join-Path ([System.IO.Path]::GetTempPath()) ('cm-mixed-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory (Join-Path $folder 'a')
[System.IO.File]::WriteAllBytes((Join-Path $folder 'b.bin'), [byte[]]::new(3072))
[System.IO.File]::WriteAllBytes((Join-Path $folder 'c.bin'), [byte[]]::new(2048))
$text = Get-ChildItem $folder | New-ConsoleTable Name, Length -ShowTotals | Export-ConsoleFrame -Format Text
Remove-Item -LiteralPath $folder -Recurse
'BINDING:' + (@{ Text = $text } | ConvertTo-Json -Compress)
'@
        $result.Text | Should -Match 'b\.bin\W+3 KB'
        $result.Text | Should -Match 'Total\W+5 KB'
    }

    It 'groups by the value of a property and writes a date format with a width' {
        $local = [datetime]::new(2026, 10, 19, 14, 5, 33, [DateTimeKind]::Local)
        $rows = $local, $local.ToUniversalTime(), [datetime]::MinValue, [datetime]::MaxValue | ForEach-Object { [pscustomobject] @{ When = $_; Name = 'row' } }
        $text = $rows | New-ConsoleTable -Property Name -GroupBy When | Export-ConsoleFrame -Format Text -Width 80
        ([regex]::Matches($text, '2026-10-19 14:05')).Count | Should -Be 1
        $text | Should -Match '0001-01-01'
        $text | Should -Match '9999-12-31'
        $lists = (1, 2, 3, 4, 5, 6), (1, 2, 3, 4, 5, 7) | ForEach-Object { [pscustomobject] @{ List = $_; Name = 'row' } }
        $text = $lists | New-ConsoleTable -Property Name -GroupBy List | Export-ConsoleFrame -Format Text -Width 80
        $text | Should -Match '4, 5, 6'
        $text | Should -Match '4, 5, 7'
        $once = [Collections.Generic.Queue[int]]::new([int[]](1, 2, 3))
        $sequence = [Linq.Enumerable]::Select([int[]](1, 2, 3), [Func[int, int]] { param($n) $once.Dequeue() })
        $row = [pscustomobject] @{ List = $null; Name = 'row' }
        $row.List = $sequence
        New-ConsoleTable -InputObject $row -Property Name -GroupBy List | Export-ConsoleFrame -Format Text -Width 80 | Should -Match '1, 2, 3'
        $utc = [pscustomobject] @{ When = [datetime]::new(2026, 10, 19, 14, 5, 33, [DateTimeKind]::Utc) }
        $utc | New-ConsoleTable -Property @{ Name = 'When'; FormatString = '{0,30:O}' } | Export-ConsoleFrame -Format Text -Width 80 | Should -Not -Match 'UTC'
    }

    It 'completes the properties of the objects in the pipeline for <Command>' -ForEach @(
        @{ Command = 'Show-ConsoleTable -Property'; Word = 'Hand' }
        @{ Command = 'New-ConsoleTable -GroupBy'; Word = 'Hand' }
    ) {
        $result = Invoke-BindingChild (@'
$line = "Get-Process | __COMMAND__ Hand"
$found = [System.Management.Automation.CommandCompletion]::CompleteInput($line, $line.Length, $null).CompletionMatches
'BINDING:' + (@{ Names = @($found.CompletionText) } | ConvertTo-Json -Compress)
'@.Replace('__COMMAND__', $Command))
        $result.Names | Should -Contain 'Handles'
    }

    It 'evaluates calculated ScriptBlock and string expressions' {
        $result = Invoke-BindingChild @'
$item = [pscustomobject]@{ Name = 'Ada'; Score = 42 }
$items = [System.Collections.Generic.List[System.Management.Automation.PSObject]]::new()
$items.Add([System.Management.Automation.PSObject]::AsPSObject($item))
$props = [object[]]@(
    @{ Name = 'Upper'; Expression = { $_.Name.ToUpperInvariant() } },
    @{ Name = 'Points'; Expression = 'Score' }
)
$columns = ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PropertyBinder'))::Bind($items, $props)
'BINDING:' + (@($columns | ForEach-Object { $_.GetValue($item) }) | ConvertTo-Json -Compress)
'@
        $result | Should -Be @('ADA', 42)
    }

    It 'maps column options including presenter unit and tone rules' {
        $result = Invoke-BindingChild @'
$items = [System.Collections.Generic.List[System.Management.Automation.PSObject]]::new()
$items.Add([System.Management.Automation.PSObject]::AsPSObject([pscustomobject]@{ Score = 95 }))
$columns = ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PropertyBinder'))::Bind($items, [object[]]@(@{
    Name = 'Score'; Header = 'Health'; Overflow = 'TruncateMiddle'; MaxLines = 2; Priority = 7; Key = $true
    MinWidth = 4; MaxWidth = 20; Width = 12; Alignment = 'Right'; Presenter = 'Number'; Unit = '%'
    Aggregate = 'Average'; Flexible = $true; Weight = 3; FailAbove = 90; Role = @{ Above = 80; Role = 'Warn' }
}))
$c = $columns[0].Column
'BINDING:' + (@{ Header = $c.Header; Overflow = $c.Overflow.ToString(); MaxLines = $c.MaxLines; Priority = $c.Priority; Key = $c.IsKey; Min = $c.MinWidth; Max = $c.MaxWidth; Width = $c.Width; Alignment = $c.Alignment.ToString(); Presenter = $c.Presenter.GetType().Name; Aggregate = $c.Aggregate.ToString(); Flexible = $c.Flexible; Weight = $c.Weight; ToneCount = $c.RoleRules.Count } | ConvertTo-Json -Compress)
'@
        $result.Header | Should -Be 'Health'
        $result.Overflow | Should -Be 'TruncateMiddle'
        $result.MaxLines | Should -Be 2
        $result.Priority | Should -Be 7
        $result.Key | Should -BeTrue
        $result.Min | Should -Be 4
        $result.Max | Should -Be 20
        $result.Width | Should -Be 12
        $result.Alignment | Should -Be 'Right'
        $result.Presenter | Should -Be 'NumberPresenter'
        $result.Aggregate | Should -Be 'Average'
        $result.Flexible | Should -BeTrue
        $result.Weight | Should -Be 3
        $result.ToneCount | Should -Be 2
    }

    It 'uses the supplied C# presenter instance in a table column' {
        $result = Invoke-BindingChild @'
$presenterType = [ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Presenters.NumberPresenter')
$presenter = $presenterType::new('%')
$table = [pscustomobject] @{ Score = 95 } | New-ConsoleTable -Property @(@{ Name = 'Score'; Presenter = $presenter })
'BINDING:' + (@{ Same = [object]::ReferenceEquals($presenter, $table.Columns[0].Presenter); Text = ($table | Export-ConsoleFrame -Format Text) } | ConvertTo-Json -Compress)
'@
        $result.Same | Should -BeTrue
        $result.Text | Should -Match '95 %'
    }

    It 'takes the short column keys of Format-Table' {
        $result = Invoke-BindingChild @'
$table = [pscustomobject]@{ Used = 0.5 } | New-ConsoleTable -Property @{ N = 'Share'; E = 'Used'; F = '0.00'; A = 'Center'; W = 9 }, @{ Name = 'Used'; Format = '0.0'; Align = 'Left' }
'BINDING:' + (@{ Align = ($table.Columns.Alignment -join ','); Width = $table.Columns[0].Width; Text = (($table | Export-ConsoleFrame -Format Text) -join ' ') } | ConvertTo-Json -Compress)
'@
        $result.Align | Should -Be 'Center,Left'
        $result.Width | Should -Be 9
        $result.Text | Should -Match '0.50.*0.5 '
    }

    It 'colours a formatted number by its threshold' {
        $result = Invoke-BindingChild @'
$table = [pscustomobject]@{ Used = 0.95 }, [pscustomobject]@{ Used = 0.85 }, [pscustomobject]@{ Used = 0.5 } |
    New-ConsoleTable -Property @{ Name = 'Used'; Format = '0.00'; WarnAbove = 0.8; FailAbove = 0.9 }
'BINDING:' + (@{ Html = (($table | Export-ConsoleFrame -Format Html -Theme Dark) -join '') } | ConvertTo-Json -Compress)
'@
        $classes = foreach ($number in '0[.,]95', '0[.,]85') { [regex]::Match($result.Html, 'class="(\w+)">[^<\w]*' + $number).Groups[1].Value }
        @($classes | Where-Object { $_ } | Select-Object -Unique).Count | Should -Be 2
        $result.Html | Should -Not -Match 'class="\w+">0[.,]50'
    }

    It 'marks a formatted number by its threshold without colour too' {
        $result = Invoke-BindingChild @'
$rows = [pscustomobject]@{ Used = 0.95 }, [pscustomobject]@{ Used = 0.5 }
$column = @{ Name = 'Used'; Format = '0%'; WarnAbove = 0.8 }
'BINDING:' + (@{
    Table = (($rows | New-ConsoleTable -Property $column | Export-ConsoleFrame -Format Text) -join ' ')
    List  = (($rows | Show-Console -View List -Property $column -AsWidget | Export-ConsoleFrame -Format Text) -join ' ')
    Live  = (($rows | New-ConsoleTable -Live -KeyProperty Used -Property $column | Export-ConsoleFrame -Format Text) -join ' ')
} | ConvertTo-Json -Compress)
'@
        foreach ($text in $result.Table, $result.List, $result.Live) {
            $text | Should -Match '(\S+) 95%'
            $text | Should -Not -Match '[^\s|\u2502] 50%'
            $text | Should -Not -Match 'TableCell'
        }
    }

    It 'reads the argument of a table command as its columns when the objects are piped' {
        $result = Invoke-BindingChild @'
$rows = [pscustomobject]@{ Name = 'a'; Id = 1; Note = 'x' }, $null, [pscustomobject]@{ Name = 'b'; Id = 2; Note = 'y' }
$table = $rows | New-ConsoleTable Name, @{ Name = 'Id'; Header = 'Number' }
$shown = $rows | Show-ConsoleTable Name, Id -PassThru
$direct = New-ConsoleTable $rows[0, 2]
$both = try { $rows | Show-ConsoleTable $rows[0] } catch { $_.Exception.Message }
'BINDING:' + (@{ Headers = ($table.Columns.Header -join ','); Rows = $table.Rows.Count; Shown = (($shown | Where-Object { $_.Name }).Name -join ','); Direct = $direct.Columns.Count; Both = "$both" } | ConvertTo-Json -Compress)
'@
        $result.Headers | Should -Be 'Name,Number'
        $result.Rows | Should -Be 2
        $result.Shown | Should -Be 'a,b'
        $result.Direct | Should -Be 3
        $result.Both | Should -Match 'both as an argument and from the pipeline.*-Property'
    }

    It 'rejects unknown calculated option keys with valid key names' {
        $result = Invoke-BindingChild @'
$items = [System.Collections.Generic.List[System.Management.Automation.PSObject]]::new()
$items.Add([System.Management.Automation.PSObject]::AsPSObject([pscustomobject]@{ A = 1 }))
try {
    ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PropertyBinder'))::Bind($items, [object[]]@(@{ Name = 'A'; Bogus = 1 })) | Out-Null
    throw 'expected binder failure'
}
catch {
    'BINDING:' + ($_.Exception.Message | ConvertTo-Json -Compress)
}
'@
        $result | Should -Match "Unknown calculated property key 'Bogus'"
        $result | Should -Match 'Overflow'
    }

    It 'defaults the first column to key and records calculated expression failures' {
        $result = Invoke-BindingChild @'
$item = [pscustomobject]@{ Score = 9; Team = 'red' }
$items = [System.Collections.Generic.List[System.Management.Automation.PSObject]]::new()
$items.Add([System.Management.Automation.PSObject]::AsPSObject($item))
$columns = ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PropertyBinder'))::Bind($items, [object[]]@(@{ Name = 'Score' }, @{ Name = 'Team'; Key = $true }))
$broken = ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PropertyBinder'))::Bind($items, [object[]]@(@{ Name = 'Broken'; Expression = { throw 'evaluation failed' } }))
$value = $broken[0].GetValue($items[0])
'BINDING:' + (@{ Keys = @($columns | ForEach-Object { $_.Column.IsKey }); Value = $value; Error = $broken[0].LastError } | ConvertTo-Json -Compress)
'@
        $result.Keys | Should -Be @($false, $true)
        # A failing expression is a warning marker in its cell (FieldError), never a silently empty value.
        $result.Value.Message | Should -Match 'evaluation failed'
        $result.Error | Should -Match 'evaluation failed'
    }

    It 'uses DefaultDisplayPropertySet and returns scalar items as Value' {
        $result = Invoke-BindingChild @'
$p = [pscustomobject]@{ First = 1; Second = 2; Extra = 3 }
$p.PSObject.TypeNames.Insert(0, 'ConsoleMonster.Binding.DisplaySample')
Update-TypeData -TypeName ConsoleMonster.Binding.DisplaySample -DefaultDisplayPropertySet @('Second', 'First') -Force
$wrapped = [System.Management.Automation.PSObject]::AsPSObject($p)
$objects = [System.Collections.Generic.List[System.Management.Automation.PSObject]]::new()
$objects.Add($wrapped)
$columns = ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PropertyBinder'))::Bind($objects, $null)
$scalars = [System.Collections.Generic.List[System.Management.Automation.PSObject]]::new()
$scalars.Add([System.Management.Automation.PSObject]::AsPSObject(1))
$scalars.Add([System.Management.Automation.PSObject]::AsPSObject(2))
$scalars.Add([System.Management.Automation.PSObject]::AsPSObject(3))
$scalarColumns = ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PropertyBinder'))::Bind($scalars, $null)
'BINDING:' + (@{ Names = @($columns | ForEach-Object Name); ScalarName = $scalarColumns[0].Name; ScalarValue = $scalarColumns[0].GetValue([System.Management.Automation.PSObject]::AsPSObject(2)) } | ConvertTo-Json -Compress)
'@
        $result.Names | Should -Be @('Second', 'First')
        $result.ScalarName | Should -Be 'Value'
        $result.ScalarValue | Should -Be 2
    }

    It 'keeps scalar values and later object properties in a mixed default selection' {
        $result = Invoke-BindingChild @'
$items = [System.Collections.Generic.List[System.Management.Automation.PSObject]]::new()
$items.Add([System.Management.Automation.PSObject]::AsPSObject(7))
$item = [pscustomobject]@{ Name = 'Ada'; Extra = 'included by the property union' }
$item.PSObject.TypeNames.Insert(0, 'ConsoleMonster.Binding.MixedScalarFirstSample')
Update-TypeData -TypeName ConsoleMonster.Binding.MixedScalarFirstSample -DefaultDisplayPropertySet @('Name') -Force
$items.Add([System.Management.Automation.PSObject]::AsPSObject($item))
$columns = ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PropertyBinder'))::Bind($items, $null)
$objectName = $columns | Where-Object Name -eq 'Name' | ForEach-Object { $_.GetValue($items[1]) }
'BINDING:' + (@{ Names = @($columns | ForEach-Object Name); Scalar = $columns[0].GetValue($items[0]); ObjectName = $objectName } | ConvertTo-Json -Compress)
'@
        # The first record's default display set applies whatever comes before it (the same columns as when the record is first).
        $result.Names | Should -Be @('Value', 'Name')
        $result.Scalar | Should -Be 7
        $result.ObjectName | Should -Be 'Ada'
    }

    It 'keeps scalar values when the first record has a DefaultDisplayPropertySet' {
        $result = Invoke-BindingChild @'
$record = [pscustomobject]@{ Name = 'Ada'; Extra = 'ignored by the display set' }
$record.PSObject.TypeNames.Insert(0, 'ConsoleMonster.Binding.MixedDisplaySample')
Update-TypeData -TypeName ConsoleMonster.Binding.MixedDisplaySample -DefaultDisplayPropertySet @('Name') -Force
$items = [System.Collections.Generic.List[System.Management.Automation.PSObject]]::new()
$items.Add([System.Management.Automation.PSObject]::AsPSObject($record))
$items.Add([System.Management.Automation.PSObject]::AsPSObject(8))
$columns = ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PropertyBinder'))::Bind($items, $null)
$objectName = $columns | Where-Object Name -eq 'Name' | ForEach-Object { $_.GetValue($items[0]) }
'BINDING:' + (@{ Names = @($columns | ForEach-Object Name); Scalar = $columns[0].GetValue($items[1]); ObjectName = $objectName } | ConvertTo-Json -Compress)
'@
        $result.Names | Should -Be @('Value', 'Name')
        $result.Scalar | Should -Be 8
        $result.ObjectName | Should -Be 'Ada'
    }

    It 'groups by property and ScriptBlock preserving first appearance' {
        $result = Invoke-BindingChild @'
$items = [System.Collections.Generic.List[System.Management.Automation.PSObject]]::new()
$items.Add([System.Management.Automation.PSObject]::AsPSObject([pscustomobject]@{ Name = 'a'; Team = 'red'; Score = 2 }))
$items.Add([System.Management.Automation.PSObject]::AsPSObject([pscustomobject]@{ Name = 'b'; Team = 'blue'; Score = 3 }))
$items.Add([System.Management.Automation.PSObject]::AsPSObject([pscustomobject]@{ Name = 'c'; Team = 'red'; Score = 4 }))
$byName = ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.GroupBinder'))::Group($items, 'Team')
$byScript = ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.GroupBinder'))::Group($items, {
    if ($_.Score -gt 2) {
        'high'
    }
    else {
        'low'
    }
})
'BINDING:' + (@{ Teams = @($byName | ForEach-Object Key); Counts = @($byName | ForEach-Object { $_.Value.Count }); Levels = @($byScript | ForEach-Object Key) } | ConvertTo-Json -Compress)
'@
        $result.Teams | Should -Be @('red', 'blue')
        $result.Counts | Should -Be @(2, 1)
        $result.Levels | Should -Be @('low', 'high')
    }

    It 'inspects a nested PSCustomObject through PSObjectMemberSource' {
        $result = Invoke-BindingChild @'
$item = [pscustomobject]@{ Name = 'root'; Child = [pscustomobject]@{ Value = 17 } }
$options = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Data.InspectorOptions'))::new()
$options.UseReflection = $false
$options.Sources.Add([Activator]::CreateInstance((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PSObjectMemberSource'), $true))
$tree = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Data.ObjectInspector'))::Inspect($item, $options)
$child = $tree.Members | Where-Object Name -eq 'Child'
'BINDING:' + (@{ TypeName = $tree.TypeName; ChildType = $child.TypeName; Field = $child.Members[0].Name; Value = $child.Members[0].Value } | ConvertTo-Json -Compress)
'@
        $result.TypeName | Should -Be 'PSCustomObject'
        $result.ChildType | Should -Be 'PSCustomObject'
        $result.Field | Should -Be 'Value'
        $result.Value | Should -Be 17
    }

    It 'unwraps wrapped hashtables before reading their keys' {
        $result = Invoke-BindingChild @'
$value = @{ Name = 'root'; Child = @{ A = 1 } }
$wrapped = [System.Management.Automation.PSObject]::AsPSObject($value)
$options = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Data.InspectorOptions'))::new()
$options.UseReflection = $false
$options.Sources.Add([Activator]::CreateInstance((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PSObjectMemberSource'), $true))
$options.Unwrap = [System.Delegate]::CreateDelegate(
    [System.Func[object, object]],
    ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PSObjectMemberSource')).GetMethod('UnwrapPSObject', [Reflection.BindingFlags]'Static,Public,NonPublic')
)
$tree = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Data.ObjectInspector'))::Inspect($wrapped, $options)
$child = $tree.Members | Where-Object Name -eq 'Child'
'BINDING:' + (@{
    TypeName = $tree.TypeName
    Names = @($tree.Members | ForEach-Object Name | Sort-Object)
    ChildNames = @($child.Members | ForEach-Object Name)
    ChildValue = $child.Members[0].Value
    HasAdaptedMembers = [bool]($tree.Members | Where-Object Name -in @('Keys', 'Values', 'SyncRoot'))
} | ConvertTo-Json -Compress)
'@
        $result.TypeName | Should -Be 'Hashtable'
        $result.Names | Should -Be @('Child', 'Name')
        $result.ChildNames | Should -Be @('A')
        $result.ChildValue | Should -Be 1
        $result.HasAdaptedMembers | Should -BeFalse
    }

    It 'detects a self-referencing wrapped hashtable after unwrapping' {
        $result = Invoke-BindingChild @'
$value = @{}
$value.Self = $value
$wrapped = [System.Management.Automation.PSObject]::AsPSObject($value)
$options = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Data.InspectorOptions'))::new()
$options.UseReflection = $false
$options.Sources.Add([Activator]::CreateInstance((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PSObjectMemberSource'), $true))
$options.Unwrap = [System.Delegate]::CreateDelegate(
    [System.Func[object, object]],
    ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PSObjectMemberSource')).GetMethod('UnwrapPSObject', [Reflection.BindingFlags]'Static,Public,NonPublic')
)
$tree = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Data.ObjectInspector'))::Inspect($wrapped, $options)
$cycle = $tree.Members[0]
'BINDING:' + (@{ Kind = $cycle.Kind.ToString(); Path = $cycle.Path; TargetPath = $cycle.TargetPath } | ConvertTo-Json -Compress)
'@
        $result.Kind | Should -Be 'Cycle'
        $result.Path | Should -Be '$.Self'
        $result.TargetPath | Should -Be '$'
    }

    It 'unwraps ArrayList values and infers PSCustomObject columns' {
        $result = Invoke-BindingChild @'
$values = [System.Collections.ArrayList]::new()
[void]$values.Add([pscustomobject]@{ Name = 'first'; Score = 1 })
[void]$values.Add([pscustomobject]@{ Name = 'second'; Score = 2 })
$wrapped = [System.Management.Automation.PSObject]::AsPSObject($values)
$options = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Data.InspectorOptions'))::new()
$options.UseReflection = $false
$options.Sources.Add([Activator]::CreateInstance((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PSObjectMemberSource'), $true))
$options.Unwrap = [System.Delegate]::CreateDelegate(
    [System.Func[object, object]],
    ((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.Binding.PSObjectMemberSource')).GetMethod('UnwrapPSObject', [Reflection.BindingFlags]'Static,Public,NonPublic')
)
$tree = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Data.ObjectInspector'))::Inspect($wrapped, $options)
'BINDING:' + (@{
    Kind = $tree.Kind.ToString()
    Columns = @($tree.Columns)
    ItemKinds = @($tree.Items | ForEach-Object { $_.Kind.ToString() })
    FirstName = $tree.Items[0].Members[0].Value
} | ConvertTo-Json -Compress)
'@
        $result.Kind | Should -Be 'Collection'
        $result.Columns | Should -Be @('Name', 'Score')
        $result.ItemKinds | Should -Be @('Object', 'Object')
        $result.FirstName | Should -Be 'first'
    }
}
