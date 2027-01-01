BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '..\ConsoleMonster.psd1') -Force

    # The widget as plain text at a fixed width, the way it draws.
    function Get-WidgetText {
        param([Parameter(ValueFromPipeline)] $Widget, [int] $Width = 70)
        process { ($Widget | Export-ConsoleFrame -Format Text -Width $Width) -join "`n" }
    }
}

Describe 'One grammar for every widget' {
    Context 'New-ConsoleFacts' {
        It 'maps pipeline records and script-block facts to the shared public widget' {
            $facts = @([pscustomobject] @{ Value = 3; Label = 'passed'; Role = 'Pass' }) |
                New-ConsoleFacts -Content { @{ Value = 1; Label = 'warning'; Role = 'Warn' }; '5 checks' }
            $facts.Facts.Count | Should -Be 3
            $facts.Facts[0].Role | Should -Be 'Pass'
            $facts.Facts[1].Role | Should -Be 'Warn'
            ($facts | Get-WidgetText) | Should -Match '3 passed.*1 warning.*5 checks'
        }

        It 'gives one fact for each column of an ordinary object or hashtable' {
            ([pscustomobject]@{ Name = 'web01'; Cpu = 3 } | New-ConsoleFacts | Get-WidgetText) | Should -Match 'Name web01.*3 Cpu'
            (New-ConsoleFacts ([ordered]@{ Servers = 3; Failed = 1 }) | Get-WidgetText) | Should -Match '3 Servers.*1 Failed'
        }

        It 'leaves out a fact without a value, label or caption' {
            (New-ConsoleFacts -Content { @{ Value = $null; Role = 'Warn' }; [pscustomobject]@{ Value = $null; Label = $null }; @{ Value = 2; Label = 'left' } }).Facts.Count | Should -Be 1
        }
    }

    Context 'Positional data' {
        It 'takes a word as an empty series of a <_> chart, unless series are given too' -TestCases 'Line', 'Scatter' {
            (New-ConsoleChart -Type $_ -InputObject 'cpu').Series[0].Key | Should -Be 'cpu'
            { New-ConsoleChart 'cpu' -Type $_ -Series 'load' } | Should -Throw "*-WidgetId 'cpu'*"
        }

        It 'draws the data given to <Name> as its first argument' -TestCases @(
            @{ Name = 'New-ConsoleChart'; Build = { New-ConsoleChart 3, 5 }; Expected = '(?s)1 .* 3.*2 .* 5' }
            @{ Name = 'New-ConsoleKeyValue'; Build = { New-ConsoleKeyValue @{ Port = 443 } }; Expected = 'Port\s+443' }
            @{ Name = 'New-ConsoleProgress'; Build = { New-ConsoleProgress 'Packages' }; Expected = 'Packages' }
            @{ Name = 'New-ConsoleSummaryBar'; Build = { New-ConsoleSummaryBar 3 10 }; Expected = '3/10' }
            @{ Name = 'New-ConsoleStatusList'; Build = { New-ConsoleStatusList @{ Build = 'Pass' } }; Expected = 'Build' }
            @{ Name = 'New-ConsoleLanes'; Build = { New-ConsoleLanes web01, web02 }; Expected = '(?s)web01.*web02' }
            @{ Name = 'New-ConsoleLanes with a script block'; Build = { New-ConsoleLanes { 'web01' } }; Expected = 'web01' }
            @{ Name = 'New-ConsoleCellMap'; Build = { New-ConsoleCellMap Pass, Fail }; Expected = '1 passed.*1 failed' }
            @{ Name = 'New-ConsoleDashboard'; Build = { New-ConsoleDashboard 'Nightly' { New-ConsoleText 'body' } }; Expected = '(?s)Nightly.*body' }
        ) {
            param($Name, $Build, $Expected)
            (& $Build | Get-WidgetText) | Should -Match $Expected
        }

        It 'uses the live name of a progress bar as its label unless it has one' {
            $bar = New-ConsoleProgress 'build [1]' -Total 3
            $bar.WidgetId | Should -Be 'build [1]'
            ($bar | Get-WidgetText) | Should -Match ([regex]::Escape('build [1]'))
            (New-ConsoleProgress build -Label 'Packages' | Get-WidgetText) | Should -Match 'Packages'
            (New-ConsoleProgress build -Label '' | Get-WidgetText) | Should -Not -Match 'build'
        }

        It 'names -WidgetId when <Name> gets a live name there' -TestCases @(
            @{ Name = 'New-ConsoleChart'; Build = { New-ConsoleChart web } }
            @{ Name = 'New-ConsoleKeyValue'; Build = { @{ a = 1 } | New-ConsoleKeyValue web } }
            @{ Name = 'New-ConsoleStatusList'; Build = { New-ConsoleStatusList web { 'Compile' } } }
            @{ Name = 'New-ConsoleCellMap'; Build = { New-ConsoleCellMap web -Count 5 } }
        ) {
            param($Name, $Build)
            $Build | Should -Throw "*-WidgetId 'web'*"
        }
    }

    Context 'New-ConsoleTree' {
        It 'builds nested nodes with statuses and details from records' {
            $text = New-ConsoleTree 'evotec.xyz' -Content {
                [pscustomobject]@{ Label = 'MX'; Status = 'Pass'; Detail = '2 records'; Children = @(& {
                    [pscustomobject]@{ Label = 'mail.protection.outlook.com'; Detail = 'priority 0' }
                }) }
                [pscustomobject]@{ Label = 'DMARC'; Status = 'Fail'; Detail = 'p=none' }
            } | Get-WidgetText
            $text | Should -Match 'evotec\.xyz'
            $text | Should -Match 'MX\s+2 records'
            $text | Should -Match 'mail\.protection\.outlook\.com\s+priority 0'
            $text | Should -Match 'DMARC\s+p=none'
        }

        It 'nests a recursive file listing under its folders, down to -Depth' {
            $deep = Join-Path $TestDrive 'site/css/print'
            $null = New-Item -ItemType Directory -Path $deep
            Set-Content -Path (Join-Path $deep 'page.css') -Value ''
            $listing = Get-ChildItem (Join-Path $TestDrive 'site') -Recurse
            $tree = $listing | New-ConsoleTree
            $tree.Root.Children.Count | Should -Be 1
            $tree.Root.Children[0].Children[0].Children[0].Label | Should -Be 'page.css'
            ($listing | New-ConsoleTree -Depth 1 | Get-WidgetText) | Should -Not -Match 'page'
        }

        It 'keeps a single nested custom-object child in a node record' {
            $node = [pscustomobject]@{ Label = 'Root'; Children = [pscustomobject]@{ Label = 'Only child'; Detail = 'Ready' } }
            $text = New-ConsoleTree -Content { $node } | Get-WidgetText
            $text | Should -Match 'Root'
            $text | Should -Match 'Only child\s+Ready'
        }

        It 'shows strings in the script block literally' {
            $text = New-ConsoleTree 'Members' -Content { '[bold]not markup[/]' } | Get-WidgetText
            $text | Should -Match ([regex]::Escape('[bold]not markup[/]'))
        }

        It 'accepts dictionaries through InputObject' {
            (New-ConsoleTree -InputObject ([ordered] @{ A = @('x', 'y') }) | Get-WidgetText) | Should -Match 'y'
            $text = New-ConsoleTree -Title 'Root' -InputObject ([ordered] @{ A = 'note' }) | Get-WidgetText
            $text | Should -Match 'Root'
            $text | Should -Match 'A\s+note'
            (New-ConsoleTree -Title 'Root' -InputObject ([ordered] @{ B = 1 }) | Get-WidgetText) | Should -Match 'B\s+1'
        }

        It 'takes the data as the first argument, and a word there as the title' {
            $data = [ordered] @{ a = [ordered] @{ b = 1 } }
            New-ConsoleTree $data | Get-WidgetText | Should -Be (New-ConsoleTree -InputObject $data | Get-WidgetText)
            $people = [pscustomobject] @{ Name = 'root'; Members = @([pscustomobject] @{ Name = 'anna' }) }, [pscustomobject] @{ Name = 'other' }
            New-ConsoleTree $people -ChildrenProperty Members | Get-WidgetText | Should -Be ($people | New-ConsoleTree -ChildrenProperty Members | Get-WidgetText)
            $people | New-ConsoleTree 'People' -ChildrenProperty Members | Get-WidgetText | Should -Match '(?s)People.*root.*anna.*other'
            { $people | New-ConsoleTree $data } | Should -Throw '*data twice*'
        }

        It 'follows hierarchical objects, including a single child object, with statuses and details' {
            $groups = [pscustomobject] @{
                Name = 'Domain Admins'; Health = 'Warn'; Note = '6 members'
                Members = [pscustomobject] @{ Name = 'Tier 0 operators'; Health = 'Pass'; Members = @([pscustomobject] @{ Name = 'anna.k' }) }
            }
            $text = $groups | New-ConsoleTree 'Groups' -ChildrenProperty Members -StatusProperty Health -DetailProperty Note | Get-WidgetText
            $text | Should -Match 'Domain Admins\s+6 members'
            $text | Should -Match 'Tier 0 operators'
            $text | Should -Match 'anna\.k'
        }

        It 'marks cycles, the depth limit and the item limit' {
            $a = [pscustomobject] @{ Name = 'A'; Kids = @() }
            $b = [pscustomobject] @{ Name = 'B'; Kids = @($a) }
            $a.Kids = @($b)
            ($a | New-ConsoleTree -Children { $_.Kids } | Get-WidgetText) | Should -Match 'A\s+\(cycle\)'
            $deep = [pscustomobject] @{ Name = 'L1'; Kids = @([pscustomobject] @{ Name = 'L2'; Kids = @([pscustomobject] @{ Name = 'L3' }) }) }
            ($deep | New-ConsoleTree -ChildrenProperty Kids -Depth 1 | Get-WidgetText) | Should -Match 'depth limit'
            $wide = [pscustomobject] @{ Name = 'Share'; Files = 1..30 | ForEach-Object { [pscustomobject] @{ Name = "file$_" } } }
            ($wide | New-ConsoleTree -ChildrenProperty Files -MaxItems 5 | Get-WidgetText) | Should -Match '\+25'
        }

        It 'bounds dictionary cycles and item budgets without rejecting a shared child' {
            $shared = [ordered]@{ Leaf = 'ready' }
            $data = [ordered]@{ First = $shared; Second = $shared }
            $text = New-ConsoleTree -InputObject $data | Get-WidgetText
            [regex]::Matches($text, 'Leaf').Count | Should -Be 2
            $text | Should -Not -Match 'cycle'
            $cycle = [ordered]@{ Label = 'root' }
            $cycle.Self = $cycle
            (New-ConsoleTree -InputObject $cycle | Get-WidgetText) | Should -Match 'cycle'
            $wide = [ordered]@{ Items = 1..30 }
            (New-ConsoleTree -InputObject $wide -MaxItems 3 | Get-WidgetText) | Should -Match '\+27'
            (New-ConsoleTree -InputObject $data -MaxNodes 2 | Get-WidgetText) | Should -Match 'node limit'
        }

        It 'rejects cyclic definition content in a child process and keeps repeated acyclic content' {
            . (Join-Path $PSScriptRoot 'Support/Invoke-TestChild.ps1')
            $module = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../ConsoleMonster.psd1'))
            $body = @'
Import-Module '__MODULE__'
$array = [object[]]::new(1)
$array[0] = $array
$count = 0
foreach ($command in 'New-ConsoleTree', 'New-ConsoleRows') {
    try { & $command -Content { ,$array } -ErrorAction Stop | Out-Null }
    catch { if ($_.Exception.Message -notmatch 'recursive or excessively nested') { throw }; $count++ }
}
try { New-ConsoleTree -Content { [pscustomobject]@{ Label = 'root'; Children = $array } } -ErrorAction Stop | Out-Null }
catch { if ($_.Exception.Message -notmatch 'recursive or excessively nested') { throw }; $count++ }
try { Show-Console -View Tree -Content { ,$array } -ErrorAction Stop | Out-Null }
catch { if ($_.Exception.Message -notmatch 'recursive or excessively nested') { throw }; $count++ }
$shared = @('leaf')
$tree = New-ConsoleTree -Content { ,@($shared, $shared) }
$text = $tree | Export-ConsoleFrame -Format Text
if ([regex]::Matches($text, 'leaf').Count -ne 2) { throw 'Shared content was rejected or lost.' }
"GUARDED=$count"
'@
            $text = Invoke-TestChild -Runtime ([Diagnostics.Process]::GetCurrentProcess().Path) -Script $body.Replace('__MODULE__', $module.Replace("'", "''"))
            $LASTEXITCODE | Should -Be 0 -Because ($text -join "`n")
            ($text -join "`n") | Should -Match 'GUARDED=4'
        }

        It 'takes nodes from the pipeline as they are' {
            $text = [pscustomobject]@{ Label = 'MX'; Status = 'Pass'; Detail = '2 records'; Children = @(& { 'child' }) } | New-ConsoleTree 'Piped' | Get-WidgetText
            $text | Should -Match 'MX\s+2 records'
            $text | Should -Match 'child'
        }
    }

    Context 'Item commands in their containers' {
        It 'distinguishes ordinary Key properties from explicit Key and Value descriptors' {
            foreach ($record in @([ordered] @{ Key = 'rsa'; Owner = 'build' }, [pscustomobject] @{ Key = 'rsa'; Owner = 'build' })) {
                $list = $record | New-ConsoleKeyValue
                $list.Items.Count | Should -Be 2
                ($list | Get-WidgetText) | Should -Match 'Owner\s+build'
                $list = New-ConsoleKeyValue -Content { $record }
                $list.Items.Count | Should -Be 2
                $list = New-ConsoleKeyValue -Content { $record }
                $list.Items.Count | Should -Be 2
            }
            $pair = [pscustomobject] @{ Key = 'Signing'; Value = $null } | New-ConsoleKeyValue
            $pair.Items.Count | Should -Be 1
            $pair.Items[0].Key | Should -Be Signing
            { [pscustomobject] @{ Key = 'Size'; Value = 1; Tone = 'Accent' } | New-ConsoleKeyValue } | Should -Throw '*Unknown item field*Tone*'
        }

        It 'seeds live tables with the same evaluated calculated columns and formatting' {
            $script:liveExpressionReads = 0
            $rows = @([pscustomobject] @{ Id = 'first'; Size = 3 }, [pscustomobject] @{ Id = 'second'; Size = 5 })
            $table = $rows | New-ConsoleTable -Live -WidgetId jobs -KeyProperty Id -Property @(
                @{ Name = 'Doubled'; Expression = { $script:liveExpressionReads++; $_.Size * 2 }; FormatString = 'F1' }
                @{ Name = 'Size'; Presenter = 'Number' }
            )
            $script:liveExpressionReads | Should -Be 2
            $text = $table | Get-WidgetText
            $table.Keys | Should -Be @('first', 'second')
            $text | Should -Match ([regex]::Escape(('{0:F1}' -f 6)))
            $text | Should -Match ([regex]::Escape(('{0:F1}' -f 10)))
            $script:liveExpressionReads | Should -Be 2
        }

        It 'keeps default live-row identities separate from rounded display values without evaluating twice' {
            $script:liveIdentityReads = 0
            $table = @([pscustomobject] @{ Id = 1.1 }, [pscustomobject] @{ Id = 1.2 }) | New-ConsoleTable -Live -Property @(
                @{ Name = 'Id'; Expression = { $script:liveIdentityReads++; $_.Id }; FormatString = 'F0' }
            )
            $null = $table | Get-WidgetText
            $table.Keys | Should -Be @('1.1', '1.2')
            $table.Table.Rows.Count | Should -Be 2
            $script:liveIdentityReads | Should -Be 2
        }

        It 'keeps live rows apart when their date keys differ only in milliseconds' {
            $table = 1, 2 | ForEach-Object { [pscustomobject] @{ At = ([datetime] '2026-01-01').AddMilliseconds($_); Count = $_ } } |
                New-ConsoleTable -Live -WidgetId rows -KeyProperty At -Property Count
            $table.Keys.Count | Should -Be 2
            Invoke-ConsoleDashboard (New-ConsoleDashboard -Title 'Rows' -Content { $table }) {
                $at = [datetime] '2026-01-01'
                2, 3 | ForEach-Object { Update-Console -WidgetId rows -Row ([pscustomobject] @{ At = $at.AddMilliseconds($_); Count = $_ }) }
                Update-Console -WidgetId rows -RemoveRow -Key $at.AddMilliseconds(1)
            } | Out-Null
            $table.Keys | Should -Be @('2026-01-01T00:00:00.0020000', '2026-01-01T00:00:00.0030000')
        }

        It 'removes a row by its date from a table that is not drawn yet' {
            $at = ([datetime] '2026-01-01').AddMilliseconds(1)
            $table = [pscustomobject] @{ At = $at; Count = 1 } | New-ConsoleTable -Live -WidgetId rows -KeyProperty At -Property Count
            $types = $table.GetType().Assembly
            $region = $types.GetType('ConsoleMonster.Widgets.RegionWidget')::new('region')
            $session = $types.GetType('ConsoleMonster.Live.LiveSession')::new($region)
            try {
                Update-Console -Session $session -WidgetId region -Content $table
                Update-Console -Session $session -WidgetId rows -RemoveRow -Key $at
                $session.Start()
                $session.Stop()
            } finally { $session.Dispose() }
            $table.Keys.Count | Should -Be 0
        }

        It 'updates a <Widget> item by the date that it was created with' -ForEach @(
            @{ Widget = 'lane'; Create = { $input | New-ConsoleLanes -WidgetId items } }
            @{ Widget = 'status'; Create = { $input | New-ConsoleStatusList -WidgetId items } }
        ) {
            $at = ([datetime] '2026-01-01').AddMilliseconds(1)
            $list = [pscustomobject] @{ Key = $at; Label = 'job' } | & $Create
            Invoke-ConsoleDashboard (New-ConsoleDashboard -Title 'Items' -Content { $list }) {
                Update-Console -WidgetId items -Key ([datetime] '2026-01-01').AddMilliseconds(1) -Status Pass
            } | Out-Null
            @($list.Items).Count | Should -Be 1
            @($list.Items)[0].Status | Should -Be 'Pass'
        }

        It 'adds ordinary live rows with the original calculated bindings and formatting' {
            $script:liveUpdateReads = 0
            $table = [pscustomobject] @{ Server = 'web01'; Cpu = 3 } | New-ConsoleTable -Live -WidgetId rows -KeyProperty Server -Property @(
                'Server'
                @{ Name = 'CPU %'; Expression = 'Cpu'; FormatString = 'F1' }
                @{ Name = 'Doubled'; Expression = { $script:liveUpdateReads++; $_.Cpu * 2 }; FormatString = 'F1' }
            )
            Invoke-ConsoleDashboard (New-ConsoleDashboard -Title 'Rows' -Content { $table }) { Update-Console -WidgetId rows -Row ([pscustomobject] @{ Server = 'web02'; Cpu = 5 }) } | Out-Null
            $script:liveUpdateReads | Should -Be 2
            $text = $table | Get-WidgetText
            $text | Should -Match 'web02\s*[\u2502|]\s*5[.,]0\s*[\u2502|]\s*10[.,]0'
            $table.Keys | Should -Be @('web01', 'web02')
        }

        It 'updates an empty live table using calculated Property descriptors' {
            $script:emptyLiveReads = 0
            $selectionArgument = @{}
            $selectionArgument['Property'] = @(
                'Server'
                @{ Name = 'CPU %'; Expression = 'Cpu'; FormatString = 'F1' }
                @{ Name = 'Doubled'; Expression = { $script:emptyLiveReads++; $_.Cpu * 2 }; FormatString = 'F1' }
            )
            $table = New-ConsoleTable -Live -WidgetId rows -KeyProperty Server @selectionArgument
            Invoke-ConsoleDashboard (New-ConsoleDashboard -Title 'Rows' -Content { $table }) { Update-Console -WidgetId rows -Row ([pscustomobject] @{ Server = 'web01'; Cpu = 12 }) } | Out-Null
            $text = $table | Get-WidgetText
            $script:emptyLiveReads | Should -Be 1
            $text | Should -Match 'web01\s*[\u2502|]\s*12[.,]0\s*[\u2502|]\s*24[.,]0'
        }

        It 'keeps record values literal unless a presenter is explicit' {
            $literal = [pscustomobject]@{ Key = 'Install folder'; Value = './toolbox-agent' } | New-ConsoleKeyValue
            $literal.Items[0].Cell | Should -BeNullOrEmpty
            $literal.Items[0].Value | Should -Be './toolbox-agent'
            $typed = [pscustomobject]@{ Key = 'Size'; Value = 1024; Presenter = 'Bytes' } | New-ConsoleKeyValue
            $typed.Items[0].Cell | Should -Not -BeNullOrEmpty
        }

        It 'adds key/value items with a status and a presenter' {
            $text = New-ConsoleKeyValue -InputObject ([ordered] @{ Module = 'ConsoleMonster' }) -Content {
                [pscustomobject]@{ Key = 'Signing'; Value = 'skipped'; Status = 'Skip' }
                [pscustomobject]@{ Key = 'Size'; Value = 1482113; Presenter = 'Bytes' }
            } | Get-WidgetText
            $text | Should -Match 'Module\s+ConsoleMonster'
            $text | Should -Match 'Signing'
            $text | Should -Match 'MB'
        }

        It 'adds status items from a script block, hashtables and objects in the pipeline' {
            $text = New-ConsoleStatusList -Content { [pscustomobject]@{ Label = 'Restore'; Status = 'Pass'; Detail = '1.6 s' } } | Get-WidgetText
            $text | Should -Match 'Restore\s+1\.6 s'
            $piped = @{ Label = 'Build'; Status = 'Warning' }, [pscustomobject] @{ Label = 'Test'; Status = 'Error'; Detail = '2 failed' } | New-ConsoleStatusList | Get-WidgetText
            $piped | Should -Match 'Build'
            $piped | Should -Match 'Test\s+2 failed'
        }

        It 'rejects an unknown status word' {
            { @{ Label = 'Build'; Status = 'Passs' } | New-ConsoleStatusList } | Should -Throw '*not a status*'
        }

        It 'keeps piped keyed phase and child dictionaries as records' {
            $text = @(
                @{ Key = 'migrate'; Status = 'Running' }
                @{ ParentKey = 'migrate'; Key = 'alice'; Status = 'Fail'; Detail = 'access denied' }
            ) | New-ConsoleStatusList -Layout Strip | Get-WidgetText
            $text | Should -Match 'migrate'
            $text | Should -Match 'alice\s+access denied'
        }

        It 'builds a strip layout from status records and strings' {
            $text = New-ConsoleStatusList -Layout Strip -WidgetId phases -Content { [pscustomobject]@{ Label = 'Build'; Status = 'Pass'; Detail = '14s' }; [pscustomobject]@{ Label = 'Test'; Status = 'Running' } } | Get-WidgetText
            $text | Should -Match 'Build 14s'
            (New-ConsoleStatusList -Layout Strip -WidgetId phases -Content { 'Restore', 'Pack' } | Get-WidgetText) | Should -Match 'Restore.*Pack'
        }

        It 'rejects child items in a numbered strip instead of hiding them' {
            {
                New-ConsoleStatusList -Layout Strip -StepCounter -Content {
                    @{ Key = 'migrate'; Status = 'Running' }
                    @{ ParentKey = 'migrate'; Key = 'alice'; Status = 'Fail'; Detail = 'access denied' }
                }
            } | Should -Throw '*ParentKey*without StepCounter*'
        }

        It 'colours bars and stacked segments with -Role' {
            $stacked = New-ConsoleChart -Content { [pscustomobject]@{ Label = 'Passed'; Value = 412; Role = 'Pass' }; [pscustomobject]@{ Label = 'Failed'; Value = 23; Role = 'Fail' } } -Type Stacked
            $stacked.Segments[0].Role | Should -Be 'Pass'
            (New-ConsoleChart -Role Fail -InputObject ([ordered] @{ DNS = 4 }) -Type Bar).Role | Should -Be 'Fail'
            { @{ Label = 'DNS'; Value = 'four' } | New-ConsoleChart -Type Bar } | Should -Throw '*numeric Value*'
        }

        It 'adds chart series with values and an automatic or chosen role' {
            $chart = New-ConsoleChart -Content {
                [pscustomobject]@{ Key = 'completed'; Role = 'Accent'; Values = 1, 2, 3 }
                [pscustomobject]@{ Key = 'failed'; Values = 4, 5 }
            } -Type Line
            $chart.Series.Count | Should -Be 2
            $chart.Series[0].Role | Should -Be 'Accent'
            $chart.Series[1].Values.Count | Should -Be 2
            $chart.Series[1].Role | Should -Be 'Fail'
        }

        It 'writes log entries with levels and fractional source-relative seconds' {
            $log = New-ConsoleLogRegion -Height 4 -Content {
                [pscustomobject]@{ Message = 'first'; AtSeconds = 2 }
                [pscustomobject]@{ Message = 'second'; Level = 'Warning'; AtSeconds = 90.0 }
                [pscustomobject]@{ Message = 'third'; Level = 'Error'; AtSeconds = 44 }
            }
            @($log.Entries).Count | Should -Be 3
            @($log.Entries)[1].Level | Should -Be 'warn'
            @($log.Entries)[1].Time | Should -Be ([timespan]::FromSeconds(90))
        }

        It 'adds lanes with their own totals and progress' {
            $lanes = New-ConsoleLanes -Content { [pscustomobject]@{ Key = 'DC01'; Total = 40; Status = 'Pass'; Value = 40 }; [pscustomobject]@{ Key = 'DC02'; Total = 20; Status = 'Running'; Value = 5 } }
            $lanes.Items.Count | Should -Be 2
            $lanes.Items[1].Total | Should -Be 20
            (New-ConsoleLanes -WidgetId servers -Content { @{ Key = 'A'; Total = 3 }; @{ Key = 'B'; Total = 3 } }).Items.Count | Should -Be 2
        }

        It 'preserves lane time boundaries through pipeline and Content records' {
            $lane = [pscustomobject]@{ Key = 'build'; Total = 5; Status = 'Pass'; Passed = 5; StartedSeconds = 2; FinishedSeconds = 9; Value = 5 }
            $lanes = $lane | New-ConsoleLanes -Columns Description, Elapsed, Status
            $lanes.Items[0].Started.TotalSeconds | Should -Be 2
            $lanes.Items[0].Finished.TotalSeconds | Should -Be 9
            $lanes.Items[0].Passed | Should -Be 5
            $text = $lanes | Get-WidgetText
            $text | Should -Match '7(?:\.0)?s'
            $more = New-ConsoleLanes -Content { $lane }
            $more.Items[0].Started.TotalSeconds | Should -Be 2
            $more.Items[0].Finished.TotalSeconds | Should -Be 9
        }

        It 'pads and sets progress status, sparkline role and latest value' {
            (New-ConsoleRegion -Padding 2, 1 -Content { 'padded' } | Get-WidgetText -Width 20) | Should -Match '^\s*\n  padded'
            (New-ConsoleProgress -Label 'Docs' -Value 100 -Total 100 -Status Pass).Status | Should -Be 'Pass'
            $spark = 1, 2, 3 | New-ConsoleChart -Role Fail -NoLatest -Type Sparkline
            $spark.Values.Count | Should -Be 3
            $spark.ShowLatest | Should -BeFalse
        }

        It 'draws a cell map and a summary bar' {
            $map = New-ConsoleCellMap -InputObject Pass, Pass, Fail -Count 5
            $map.Count | Should -Be 5
            (New-ConsoleSummaryBar -Total 4 -Counter ([ordered] @{ passed = 2; failed = 1 }) -Value 3 | Get-WidgetText) | Should -Match '3/4'
        }

        It 'draws a cell map as a labelled grid with a wrapping legend' {
            $map = New-ConsoleCellMap -InputObject Pass, Fail, Warn, Pass, Skip -Count 6 -Columns 3 -RowLabels 'SRV01', 'SRV02' -LegendLines 2
            $map.Columns | Should -Be 3
            $map.RowLabels -join ',' | Should -Be 'SRV01,SRV02'
            $map.LegendLines | Should -Be 2
            $lines = @(($map | Get-WidgetText -Width 30) -split "`n" | Where-Object { $_.Trim() })
            $lines[0] | Should -Match '^SRV01 '
            $lines[1] | Should -Match '^SRV02 '
            # Four states and the pending one do not fit one line of 30 cells: the legend takes a second line.
            $lines.Count | Should -Be 4
        }

        It 'gives columns fixed widths by position and a width to stack below' {
            $columns = New-ConsoleColumns -FixedWidth 0, 12 -CollapseBelow 40 -Content {
                New-ConsolePanel -Title 'Wide' -Weight 2 -Content { 'left' }
                New-ConsolePanel -Title 'Fixed' -Weight 5 -Content { 'right' }
            }
            $columns.CollapseBelow | Should -Be 40
            $columns.Sizes[1].Kind | Should -Be 'Fixed'
            $columns.Sizes[1].Value | Should -Be 12
            # The fixed width replaces the child's own share.
            $columns.Children[1].GetType().Name | Should -Be 'Panel'
            $side = @(($columns | Get-WidgetText -Width 60) -split "`n")
            $side[0].TrimEnd().Length | Should -Be 60
            $side[0].TrimEnd() | Should -Match 'Fixed\W{2,4}$'
            $side[0].TrimEnd().Substring(48) | Should -Match 'Fixed'
            $stacked = @(($columns | Get-WidgetText -Width 39) -split "`n" | Where-Object { $_.Trim() })
            $stacked.Count | Should -BeGreaterThan @($side | Where-Object { $_.Trim() }).Count
        }

        It 'takes live table columns with options and an activity list with its settings' {
            $table = New-ConsoleTable -WidgetId slowest -Live -Property 'Check', @{ Name = 'Took'; Alignment = 'Right' }, @{ Name = 'Actual'; Flexible = $true; Markup = $true }
            $table.Table.Columns[0].Alignment | Should -Not -Be 'Right'
            $table.Table.Columns[1].Alignment | Should -Be 'Right'
            $table.Table.Columns[2].Flexible | Should -BeTrue
            { New-ConsoleTable -WidgetId bad -ErrorAction Stop -Live -Property @{ Name = 'Took'; Aling = 'Right' } } | Should -Throw '*Aling*'
            $list = New-ConsoleActivityList -MaxVisible 3 -ShowIds -NoElapsed
            $list.WidgetId | Should -Be '$progress'
            $list.MaxVisible | Should -Be 3
            $list.ShowIds | Should -BeTrue
            $list.ShowElapsed | Should -BeFalse
            $list.Count | Should -Be 0
        }
    }

    Context 'Content records' {
        It 'copies rich log entries once and preserves a selected physical line' {
            $source = New-ConsoleLogRegion
            $source.Write([ConsoleMonster.Text.RichText]::FromMarkup("[pass]first`nsecond[/]"))
            $entries = @($source.Entries)
            $all = New-ConsoleLogRegion -Content { $entries }
            (@($all.Entries).Text -join '|') | Should -Be 'first|second'
            $selected = New-ConsoleLogRegion -Content { $entries[1] }
            @($selected.Entries).Count | Should -Be 1
            @($selected.Entries)[0].Text | Should -Be 'second'
            ($selected | Get-WidgetText) | Should -Match 'second'
            ($selected | Get-WidgetText) | Should -Not -Match 'first'
            $message = [pscustomobject]@{ Message = "third`nfourth" }
            $expanded = New-ConsoleLogRegion -Content { $message }
            (@($expanded.Entries).Text -join '|') | Should -Be 'third|fourth'
        }

        It 'builds trees charts and live rows from Content and pipeline input' {
            $tree = New-ConsoleTree 'Shares' -Content { [pscustomobject]@{ Label = 'Reports'; Detail = 'D:\Reports' } }
            ($tree | Get-WidgetText) | Should -Match 'Reports\s+D:\\Reports'
            $spark = [double[]] (3, 5, 8) | New-ConsoleChart -Type Sparkline
            $spark.Values.Count | Should -Be 3
            $table = @{ Job = 'nightly'; State = 'ok' }, ([pscustomobject] @{ Job = 'weekly'; State = 'running' }) | New-ConsoleTable -Live -Property Job, State
            $table.Keys.Count | Should -Be 2
        }

        It 'groups a live table and puts rows that arrive later into their group' {
            $rows = 1..4 | ForEach-Object { [pscustomobject] @{ Id = "row$_"; Site = @('West', 'East')[$_ % 2] } }
            $table = $rows | New-ConsoleTable -Live -WidgetId sites -Property Id, Site -GroupBy Site
            $table.Keys | Should -Be @('row1', 'row3', 'row2', 'row4')
            Invoke-ConsoleDashboard (New-ConsoleDashboard -Title 'Sites' -Content { $table }) {
                Update-Console -WidgetId sites -Row ([pscustomobject] @{ Id = 'row5'; Site = 'East' })
                Update-Console -WidgetId sites -Row ([pscustomobject] @{ Id = 'row1'; Site = 'West' })
            } | Out-Null
            $table | Get-WidgetText | Should -Match '(?s)East.*row3.*row5.*West.*row1.*row2.*row4'
        }

        It 'moves a live row without a group value under (none)' {
            $table = [pscustomobject] @{ Id = 'a'; Site = 'West' } | New-ConsoleTable -Live -WidgetId sites -Property Id, Site -GroupBy Site
            Invoke-ConsoleDashboard (New-ConsoleDashboard -Title 'Sites' -Content { $table }) {
                Update-Console -WidgetId sites -Row ([pscustomobject] @{ Id = 'a'; Site = $null })
            } | Out-Null
            $text = $table | Get-WidgetText
            $text | Should -Match '\(none\)'
            $text | Should -Not -Match 'West'
        }

        It 'groups a live table that starts without rows' {
            $table = New-ConsoleTable -Live -WidgetId sites -Property Id, Site -GroupBy Site
            $table.Table.Columns.Count | Should -Be 1
            Invoke-ConsoleDashboard (New-ConsoleDashboard -Title 'Sites' -Content { $table }) {
                Update-Console -WidgetId sites -Row ([pscustomobject] @{ Id = 'row1'; Site = 'West' })
                Update-Console -WidgetId sites -Row ([pscustomobject] @{ Id = 'row2'; Site = 'East' })
            } | Out-Null
            $table | Get-WidgetText | Should -Match '(?s)East.*row2.*West.*row1'
        }

        It 'groups updated rows in the culture that the table was built with' {
            $rows = [System.Management.Automation.PSObject[]] @([pscustomobject] @{ Id = 'a'; Size = 1.5 })
            $module = (Get-Command Show-ConsoleTable).ImplementingType.Assembly
            $options = $module.GetType('ConsoleMonster.PowerShell.ConsoleTableViewOptions')::new()
            $options.Property = @('Id'); $options.GroupBy = 'Size'; $options.Culture = 'en-US'
            $before = [cultureinfo]::CurrentCulture
            try {
                [cultureinfo]::CurrentCulture = 'de-DE'
                $live = New-ConsoleTable -Live -WidgetId sizes -Table ($module.GetType('ConsoleMonster.PowerShell.ConsoleHostViews')::TableModel($rows, $options)) -GroupBy Size
                Invoke-ConsoleDashboard (New-ConsoleDashboard -Title 'Sizes' -Content { $live }) { Update-Console sizes -Row ([pscustomobject] @{ Id = 'b'; Size = 2.5 }) } | Out-Null
                $live | Get-WidgetText | Should -Match '2\.5'
            } finally { [cultureinfo]::CurrentCulture = $before }
        }

        It 'writes the headings of the first rows of a prepared table in its culture' {
            $before = [cultureinfo]::CurrentCulture
            try {
                [cultureinfo]::CurrentCulture = 'pl-PL'
                $live = New-ConsoleTable -Live -WidgetId sizes -Table (New-ConsoleTable -Property Id) -InputObject ([pscustomobject] @{ Id = 'a'; Size = 1.5 }) -GroupBy Size
                $live | Get-WidgetText | Should -Match '1,5'
            } finally { [cultureinfo]::CurrentCulture = $before }
        }

        It 'forgets how a heading was written when its rows are gone (<How>)' -ForEach @(@{ How = 'cleared' }, @{ How = 'pushed out' }) {
            $before = [cultureinfo]::CurrentCulture
            try {
                [cultureinfo]::CurrentCulture = 'pl-PL'
                $live = [pscustomobject] @{ Id = 'a'; Size = 1.5 } | New-ConsoleTable -Live -WidgetId sizes -Property Id -GroupBy Size -MaxRows 1
                $live | Get-WidgetText | Should -Match '1,5'
                if ($How -eq 'cleared') { $live.Clear() }
                $live.Set('b', @('b'))
                $live.SetGroup('b', '1.5')
                $live | Get-WidgetText | Should -Match '1\.5'
            } finally { [cultureinfo]::CurrentCulture = $before }
        }

        It 'leaves a cell empty when an updated row has no value for it' {
            $table = New-ConsoleTable -Live -WidgetId jobs -Property Name, Value
            $output = Invoke-ConsoleDashboard (New-ConsoleDashboard -Title 'Jobs' -Content { $table }) {
                Update-Console jobs -Row @{ Name = 'B'; Value = 'old' }
                Update-Console jobs -Row @{ Name = 'B' }
            } | Out-String
            $output | Should -Not -Match 'Missing'
            $table.Count | Should -Be 1
            $table.Table.Rows[0][1].Value | Should -BeNullOrEmpty
            $text = $table | Get-WidgetText
            @($text -split '\r?\n' -match '\bB\b').Count | Should -Be 1
            $text | Should -Not -Match 'Missing|old'
        }

        It 'turns off totals and wrapping of a -Table model with $false' {
            $model = [pscustomobject] @{ Id = 1 } | New-ConsoleTable -ShowTotals -Wrap
            $model.ShowTotals, $model.WrapLines | Should -Be @($true, 0)
            $table = (New-ConsoleTable -Live -Table $model -ShowTotals:$false -Wrap:$false).Table
            $table.ShowTotals, $table.AutoTotals, $table.WrapLines | Should -Be @($false, $false, 3)
        }

        It 'turns off subtotals of a grouped -Table model together with totals' {
            $model = [pscustomobject] @{ Id = 1; Site = 'West' } | New-ConsoleTable -GroupBy Site -ShowTotals
            $model.ShowSubtotals | Should -BeTrue
            (New-ConsoleTable -Live -Table $model -ShowTotals:$false).Table.ShowSubtotals | Should -BeFalse
            (New-ConsoleTable -Live -Table $model -ShowTotals:$false -ShowSubtotals).Table.ShowSubtotals | Should -BeTrue
        }

        It 'keeps the group column of an empty live table when it is the only one' {
            (New-ConsoleTable -Live -Property Site, Site -GroupBy Site).Table.Columns.Header | Should -Be 'Site'
        }

        It 'keeps a column of an empty live table that differs from the group only in case' {
            $live = New-ConsoleTable -Live -Property Id, Site, site -GroupBy Site
            $live.Table.Columns.Header | Should -BeExactly @('Id', 'site')
            (New-ConsoleTable -Live -Property Id, site -GroupBy Site).Table.Columns.Header | Should -BeExactly 'Id'
        }

        It 'shows more rows when MaxRows of a live table grows' -ForEach @(@{ FromModel = $false }, @{ FromModel = $true }) {
            $live = if ($FromModel) { New-ConsoleTable -Live -Table (New-ConsoleTable -Property Id) -MaxRows 1 -WidgetId rows } else { New-ConsoleTable -Live -Property Id -MaxRows 1 -WidgetId rows }
            $live.Set('a', @('first'))
            $live | Get-WidgetText | Should -Match 'first'
            $live.MaxRows = 2
            $live.Set('b', @('second'))
            $live | Get-WidgetText | Should -Match '(?s)first.*second'
        }

        It 'applies presentation parameters to a live table and over its -Table model' {
            $rows = 1..3 | ForEach-Object { [pscustomobject] @{ Id = $_ } }
            $live = $rows | New-ConsoleTable -Live -NoStableWidths -CardsBelow 40 -RecordViewRows 3
            $live.Table.StableWidths, $live.Table.CardsBelow, $live.Table.RecordViewRows | Should -Be @($false, 40, 3)
            $model = $rows | New-ConsoleTable -Title 'Old' -Caption 'Kept'
            $table = (New-ConsoleTable -Live -Table $model -Title 'New' -NoHeader).Table
            $table.Title, $table.Caption, $table.ShowHeader, $table.CardsBelow | Should -Be @('New', 'Kept', $false, 0)
        }

        It 'explains what a widget takes when an item does not fit' {
            { New-ConsoleTree 'x' -Content { 42 } } | Should -Throw '*records with Label and Children*'
        }
    }
    Context 'Validation and plain objects' {
        It 'ends a large hierarchy at -MaxNodes with a note' {
            $root = [pscustomobject] @{ Name = 'Root'; Kids = 1..10 | ForEach-Object { [pscustomobject] @{ Name = "child$_" } } }
            ($root | New-ConsoleTree -ChildrenProperty Kids -MaxNodes 4 | Get-WidgetText) | Should -Match 'node limit'
        }

        It 'rejects unknown roles and statuses, and non-numeric values' {
            { @{ Label = 'DNS'; Value = 4; Role = 'Pinkish' } | New-ConsoleChart -Type Bar } | Should -Throw '*not a role*'
            { New-ConsoleStatusList -InputObject ([ordered] @{ Build = 'Passs' }) } | Should -Throw '*not a status*'
            { New-ConsoleChart -InputObject ([ordered] @{ DNS = 'four' }) -Type Bar } | Should -Throw '*finite numeric Value*'
        }

        It 'takes items from arrays emitted as one object and from plain objects' {
            (New-ConsoleStatusList -Content { , @(([pscustomobject]@{ Label = 'a' }), ([pscustomobject]@{ Label = 'b' })) }).Items.Count | Should -Be 2
            ([pscustomobject] @{ Label = 'DNS'; Value = 4; Role = 'Fail' } | New-ConsoleChart -Type Bar).Items[0].Role | Should -Be 'Fail'
            $pairs = New-ConsoleKeyValue -Content { [pscustomobject] @{ Domain = 'evotec.xyz'; Records = 14 } }
            ($pairs | Get-WidgetText) | Should -Match 'Records\s+14'
        }
    }
}
