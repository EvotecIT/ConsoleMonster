Describe 'Generic module views' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Support/Invoke-TestChild.ps1')
        $script:GenericRuntime = [Diagnostics.Process]::GetCurrentProcess().Path
        $script:GenericModule = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../ConsoleMonster.psd1'))
        $script:GenericProduct = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'Fixtures/GenericViews/SampleProduct.psm1'))
        # Each case runs in its own process: the sample product installs the default display broker for its runspace.
        function Invoke-SampleProduct([string] $Body) {
            $setup = "`$ErrorActionPreference = 'Stop'`nImport-Module '" + $script:GenericModule.Replace("'", "''") + "'`nImport-Module '" + $script:GenericProduct.Replace("'", "''") + "'`nSet-ConsoleSetting Culture en-US`n"
            $result = Invoke-TestChild -Runtime $script:GenericRuntime -Script ("try {`n" + $setup + $Body + "`n} catch { [Console]::Out.WriteLine((`$_ | Out-String)); exit 1 }")
            if ($LASTEXITCODE -ne 0) { throw ($result -join "`n") }
            $result -join "`n"
        }
    }

    It 'shows one wide record as a card without empty fields, with nested names, collection previews and hex bytes' {
        $text = Invoke-SampleProduct 'Get-SampleCertificateTemplate | Export-ConsoleFrame -Format Text -Width 100'
        $text | Should -Match 'Machine-LabV2\s+\S\s+\+\d+ empty'
        $text | Should -Match 'Owner\s+Enterprise Admins'
        $text | Should -Match 'EnrollmentRights\s+Domain Computers, Domain Controllers, Workstation Admins'
        $text | Should -Match 'ExtendedKeyUsage\s+Client Authentication, Server Authentication, Smart Card Logon \S+ \+2'
        $text | Should -Match 'Thumbprint\s+E7BABC1B293FD7A310113CA5EE054004C7CE4A81'
        # Empty collections, empty text, empty GUIDs and type names stay out.
        $text | Should -Not -Match 'ApplicationPolicies|WriteRights|ReplacementGuid|Comment|SampleProduct\.|System\.Collections'
    }

    It 'shows many records as a table and sentinel values as never' {
        $text = Invoke-SampleProduct 'Get-SampleComputer | Export-ConsoleFrame -Format Text -Width 120'
        $text | Should -Match 'contoso.com · 5 computers'
        $text | Should -Match 'Name\s+SamAccountName\s+Enabled'
        $text | Should -Match 'KIOSK-07\$.*never\s+never'
        $text | Should -Not -Match '2147483647|2,147,483,647|0001-01-01|SamAccountName\s*:'
    }

    It 'lifts text shared by every row into the header line and shows declared byte sizes' {
        $text = Invoke-SampleProduct @'
Get-SampleProcess -Count 12 | Export-ConsoleFrame -Format Text -Width 120
'===ONE==='
Get-SampleProcess -Count 1 | Export-ConsoleFrame -Format Text -Width 120
'===TEMPLATE==='
Get-SampleCertificateTemplate | Export-ConsoleFrame -Format Text -Width 120
'@
        $table, $one, $template = $text -split '===ONE===|===TEMPLATE==='
        ($table.Trim() -split "`n")[0] | Should -Match '^WS-0142 · 12 processes$'
        $table | Should -Not -Match 'ComputerName'
        # MemoryUsage is declared as bytes; a number the module did not declare stays a number.
        $table | Should -Match '\d MB'
        $table | Should -Not -Match '7.348.224|7,348,224'
        $one | Should -Match 'ComputerName\s+WS-0142'
        $template | Should -Match '(?m)MinimumKeySize\s+2.048\s*$'
        # A unit declared on the member converts its value; a sentinel keeps its meaning whatever the unit.
        $template | Should -Match 'CacheSizeKb\s+2 MB'
        $template | Should -Match 'ArchiveLimitBytes\s+not reported'
    }

    It 'limits a long table to 50 rows, worst first, unless the view length is Full' {
        $text = Invoke-SampleProduct @'
Get-SampleFinding -Count 70 | Export-ConsoleFrame -Format Text -Width 100
'===FULL==='
$env:CONSOLEMONSTER_VIEW_LENGTH = 'Full'
Get-SampleFinding -Count 70 | Export-ConsoleFrame -Format Text -Width 100
'@
        $limited, $full = $text -split '===FULL==='
        $rows = @($limited -split "`n" | Where-Object { $_ -match 'Rule-\d{3}' })
        $rows.Count | Should -Be 50
        $rows[0] | Should -Match 'Critical'
        @($rows | Where-Object { $_ -match 'Critical' }).Count | Should -Be 8
        $limited | Should -Match '\+20 more \S pipe to Format-Table for every row'
        @($full -split "`n" | Where-Object { $_ -match 'Rule-\d{3}' }).Count | Should -Be 70
        $full | Should -Not -Match 'more'
    }

    It 'applies an explicit view''s own row limit and severity member ahead of the generic view, unless the view length is Full' {
        $text = Invoke-SampleProduct @'
Get-SampleAlert -Count 12 | Export-ConsoleFrame -Format Text -Width 80
'===FULL==='
$env:CONSOLEMONSTER_VIEW_LENGTH = 'Full'
Get-SampleAlert -Count 12 | Export-ConsoleFrame -Format Text -Width 80
'@
        $text, $full = $text -split '===FULL==='
        @($full -split "`n" | Where-Object { $_ -match 'alert-\d{2}' }).Count | Should -Be 12
        $rows = @($text -split "`n" | Where-Object { $_ -match 'alert-\d{2}' })
        ($rows | ForEach-Object { ($_ -split '\s+')[0] }) -join ',' | Should -Be 'Critical,Critical,Error,Error,Warning'
        $text | Should -Match '\+7 more'
    }

    It 'gives way to PowerShell format data loaded later and refuses system namespaces' {
        $text = Invoke-SampleProduct @'
$display = (& (Get-Module SampleProduct) { $script:Lease }).GetType().Assembly.GetType('ConsoleMonster.PowerShell.Display.DefaultDisplay')
'generic=' + ($null -ne $display::Resolve([psobject](Get-SampleIdentity)))
$format = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N') + '.format.ps1xml')
$view = '<Configuration><ViewDefinitions><View><Name>Identity</Name><ViewSelectedBy><TypeName>SampleProduct.Directory.IdentityInfo</TypeName></ViewSelectedBy><TableControl><TableRowEntries><TableRowEntry><TableColumnItems><TableColumnItem><PropertyName>Name</PropertyName></TableColumnItem></TableColumnItems></TableRowEntry></TableRowEntries></TableControl></View></ViewDefinitions></Configuration>'
Set-Content -LiteralPath $format -Value $view
try {
    Update-FormatData -PrependPath $format
    # The next command's output looks format data up again.
    @() | Out-Default
    'formatted=' + ($null -ne $display::Resolve([psobject](Get-SampleIdentity)))
    # Format data for an inserted type name keeps the object native too.
    $tagged = [psobject](Get-SampleComputer)[0]
    $tagged.PSObject.TypeNames.Insert(0, 'SampleProduct.Directory.IdentityInfo')
    'tagged=' + ($null -ne $display::Resolve($tagged))
} finally { Remove-Item -LiteralPath $format }
try { & (Get-Module SampleProduct) { $script:Lease.RegisterGenericView('Bad.View', [version]'1.0', [string[]]@('System.IO')) } | Out-Null; 'system=accepted' }
catch { 'system=refused' }
'@
        $text | Should -Match 'generic=True'
        $text | Should -Match 'formatted=False'
        $text | Should -Match 'tagged=False'
        $text | Should -Match 'system=refused'
    }
}
