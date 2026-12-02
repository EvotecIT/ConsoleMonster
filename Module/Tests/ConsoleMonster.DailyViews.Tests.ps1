BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '../ConsoleMonster.psd1') -Force
    . (Join-Path $PSScriptRoot 'Support/ConvertTo-TestEverydayText.ps1')

    # These views match the type names their commands return, so synthetic objects exercise them on every platform.
    function New-ViewRow($typeName, $properties) {
        $row = [pscustomobject] $properties
        $row.PSObject.TypeNames.Insert(0, $typeName)
        $row
    }
}

Describe 'Everyday output for daily commands' {
    It 'keeps each service on one line in a narrow console and names the automatic services that are not running' {
        $rows = foreach ($service in @(
                @('Running', 'Automatic', 'alpha'), @('Stopped', 'Automatic', 'bravo'), @('Stopped', 'Manual', 'charlie'),
                @('Running', 'Manual', 'delta'), @('Stopped', 'Disabled', 'echo'))) {
            New-ViewRow 'System.ServiceProcess.ServiceController' @{
                Status = $service[0]; StartType = $service[1]; Name = $service[2]
                DisplayName = "Example $($service[2]) service with a display name far too long for a narrow console"
                ServicesDependedOn = @(); DependentServices = @(); CanPauseAndContinue = $false
            }
        }
        $text = $rows | ConvertTo-TestEverydayText -Width 80
        $body = @($text -split '\r?\n' | Where-Object { $_ -match '^│' })
        # A header and one line per service: no display name wraps onto a second line.
        $body.Count | Should -Be 6
        $text | Should -Match '2 running · 3 stopped · 1 automatic not running · bravo'
    }

    It 'names the process using the most processor time beside the one using the most memory' {
        $rows = 1..5 | ForEach-Object {
            New-ViewRow 'System.Diagnostics.Process' @{
                Id = $_; SessionId = 1; ProcessName = "proc$_"; WorkingSet64 = [long] ($_ * 10MB); Handles = 10
                PagedMemorySize64 = [long] 1MB; NonpagedSystemMemorySize64 = [long] 1KB; VirtualMemorySize64 = [long] 1GB
                CPU = $(if ($_ -eq 2) { [double] 500 } elseif ($_ -eq 3) { $null } else { [double] $_ })
            }
        }
        $text = $rows | ConvertTo-TestEverydayText -Width 100
        $text | Should -Match 'most memory proc5 · most CPU proc2'
    }

    It 'shows Win32_Service with the exit code of a service that stopped with an error' {
        $rows = @(
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_Service' @{ Name = 'alpha'; DisplayName = 'Alpha'; State = 'Running'; StartMode = 'Auto'; ProcessId = [uint32] 4242; ExitCode = [uint32] 0; ServiceSpecificExitCode = [uint32] 0; StartName = 'LocalSystem' }
            # 1077: never started since the last boot, which is not an error.
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_Service' @{ Name = 'bravo'; DisplayName = 'Bravo'; State = 'Stopped'; StartMode = 'Manual'; ProcessId = [uint32] 0; ExitCode = [uint32] 1077; ServiceSpecificExitCode = [uint32] 0; StartName = 'LocalSystem' }
            # 1066: the service's own code is the one that explains the failure.
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#Win32_Service' @{ Name = 'charlie'; DisplayName = 'Charlie'; State = 'Stopped'; StartMode = 'Auto'; ProcessId = [uint32] 0; ExitCode = [uint32] 1066; ServiceSpecificExitCode = [uint32] 3; StartName = 'LocalSystem' }
            New-ViewRow 'System.Management.ManagementObject#root\cimv2\Win32_Service' @{ Name = 'delta'; DisplayName = 'Delta'; State = 'Stopped'; StartMode = 'Disabled'; ProcessId = [uint32] 0; ExitCode = [uint32] 1077; ServiceSpecificExitCode = [uint32] 0; StartName = 'LocalSystem' }
            # Service-specific codes are UInt32 and can be above Int32.MaxValue.
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_Service' @{ Name = 'foxtrot'; DisplayName = 'Foxtrot'; State = 'Stopped'; StartMode = 'Manual'; ProcessId = [uint32] 0; ExitCode = [uint32] 1066; ServiceSpecificExitCode = [uint32] 4294967295; StartName = 'LocalSystem' }
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_Service' @{ Name = 'echo'; DisplayName = 'Echo'; State = 'Running'; StartMode = 'Auto'; DelayedAutoStart = $true; ProcessId = [uint32] 77; ExitCode = [uint32] 0; ServiceSpecificExitCode = [uint32] 0; StartName = 'LocalSystem' }
        )
        $text = $rows | ConvertTo-TestEverydayText -Width 120
        $text | Should -Match 'charlie\s+│\s+Charlie\s+│\s+Automatic\s+│\s+—\s+│\s+3\s+│'
        $text | Should -Match 'bravo\s+│\s+Bravo\s+│\s+Manual\s+│\s+—\s+│\s+—\s+│'
        $text | Should -Match 'Automatic \(delayed\)'
        $text | Should -Match '4242'
        $text | Should -Not -Match 'ExitCode|1077'
        $text | Should -Match 'foxtrot\s+│\s+Foxtrot\s+│\s+Manual\s+│\s+—\s+│\s+4\D?294\D?967\D?295\s+│'
        $text | Should -Match '2 running · 4 stopped · 1 automatic not running · 2 stopped with an error'
    }

    It 'shows Win32_Process memory as sizes and the start time as an age' {
        $rows = 1..5 | ForEach-Object {
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_Process' @{
                ProcessId = [uint32] (100 + $_); Name = "example$_.exe"; WorkingSetSize = [uint64] ($_ * 100MB); HandleCount = [uint32] 50
                CreationDate = (Get-Date).AddHours(-$_); CommandLine = "example$_.exe --flag"
            }
        }
        $text = $rows | ConvertTo-TestEverydayText -Width 120
        $text | Should -Match 'example5\.exe\s+│.*500 Mi?B\s+│\s+50\s+│\s+5 h ago'
        $text | Should -Not -Match '524288000'
        $text | Should -Match '5 processes · 1\.46 Gi?B memory · most memory example5\.exe'
    }

    It 'reads scheduled task results as words, shows failure codes and never-run tasks, and names the next task' {
        $never = [datetime] '1999-11-30'
        $rows = @(
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#Root/Microsoft/Windows/TaskScheduler/MSFT_TaskDynamicInfo' @{ TaskPath = '\Example\'; TaskName = 'Backup'; LastRunTime = (Get-Date).AddHours(-2); LastTaskResult = [uint32] 0; NextRunTime = (Get-Date).AddHours(5); NumberOfMissedRuns = [uint32] 0 }
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#MSFT_TaskDynamicInfo' @{ TaskPath = '\'; TaskName = 'Cleanup'; LastRunTime = (Get-Date).AddDays(-1); LastTaskResult = [uint32] 2147942402; NextRunTime = (Get-Date).AddMinutes(30); NumberOfMissedRuns = [uint32] 2 }
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#MSFT_TaskDynamicInfo' @{ TaskPath = '\'; TaskName = 'Sync'; LastRunTime = (Get-Date).AddMinutes(-5); LastTaskResult = [uint32] 267009; NextRunTime = $null; NumberOfMissedRuns = [uint32] 0 }
            # A task that never ran keeps the 267011 code; it is not a failure.
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#MSFT_TaskDynamicInfo' @{ TaskPath = '\'; TaskName = 'Report'; LastRunTime = $never; LastTaskResult = [uint32] 267011; NextRunTime = $null; NumberOfMissedRuns = [uint32] 0 }
        )
        $text = $rows | ConvertTo-TestEverydayText -Width 120
        $text | Should -Match '\\Example\\Backup\s+│\s+2 h ago\s+│\s+\S+ Success'
        $text | Should -Match 'Cleanup\s+│\s+1 d ago\s+│\s+\S+ Failed\s+│\s+0x80070002\s+│\s+in (29|30) m\s+│\s+2'
        $text | Should -Match 'Sync\s+│\s+5 m ago\s+│\s+\S+ Running'
        $text | Should -Match 'Report\s+│\s+never\s+│\s+—\s+│'
        $text | Should -Not -Match '1999|267009|267011'
        $text | Should -Match '4 tasks · 1 failed last run · 1 missed runs · 1 never run · next Cleanup · in (29|30) m'

        # A generated name is shortened in the summary, keeping both ends.
        $rows[1].TaskName = 'OneDrive Reporting Task-S-1-5-21-1111111111-2222222222-3333333333-1001'
        $long = $rows | ConvertTo-TestEverydayText -Width 120
        $long | Should -Match 'next OneDrive Reporting …2222-3333333333-1001 · in'
    }

    It 'marks group members Windows cannot resolve and counts members by source' {
        $rows = @(
            New-ViewRow 'Microsoft.PowerShell.Commands.LocalPrincipal' @{ Name = 'EXAMPLE\Administrator'; ObjectClass = 'User'; PrincipalSource = 'Local'; SID = 'S-1-5-21-1-2-3-500' }
            New-ViewRow 'Microsoft.PowerShell.Commands.LocalPrincipal' @{ Name = 'CONTOSO\Domain Admins'; ObjectClass = 'Group'; PrincipalSource = 'ActiveDirectory'; SID = 'S-1-5-21-4-5-6-512' }
            New-ViewRow 'Microsoft.PowerShell.Commands.LocalPrincipal' @{ Name = 'S-1-12-1-111-222-333-444'; ObjectClass = 'Other'; PrincipalSource = 'AzureAD'; SID = 'S-1-12-1-111-222-333-444' }
        )
        $text = $rows | ConvertTo-TestEverydayText -Width 100
        $text | Should -Match 'Unresolved S-1-12-1-111-222-333-444\s+│\s+\[?Other\]?\s+│\s+Azure AD'
        $text | Should -Match 'CONTOSO\\Domain Admins\s+│\s+\[?Group\]?\s+│\s+Active Directory'
        $text | Should -Not -Match 'Unresolved EXAMPLE'
        $text | Should -Match '3 members · 1 local · 1 Active Directory · 1 Azure AD · 1 unresolved'
    }

    It 'shows an IP configuration with prefixes, the IPv4 gateway and DNS servers, and no placeholders for a disconnected interface' {
        $connected = New-ViewRow 'NetIPConfiguration' @{
            InterfaceAlias = 'Ethernet'; NetAdapter = [pscustomobject] @{ Status = 'Up' }; NetProfile = [pscustomobject] @{ Name = 'example.test' }
            IPv4Address = @([pscustomobject] @{ IPAddress = '192.0.2.10'; PrefixLength = 24 })
            IPv6Address = @([pscustomobject] @{ IPAddress = '2001:db8::10' })
            IPv4DefaultGateway = @([pscustomobject] @{ NextHop = '192.0.2.1' }); IPv6DefaultGateway = @([pscustomobject] @{ NextHop = 'fe80::1' })
            DNSServer = @([pscustomobject] @{ AddressFamily = 23; ServerAddresses = @('2001:db8::53') }, [pscustomobject] @{ AddressFamily = 2; ServerAddresses = @('192.0.2.53', '198.51.100.53') })
        }
        $single = $connected | ConvertTo-TestEverydayText -Width 100
        $single | Should -Match 'IPv4\s+192\.0\.2\.10/24'
        $single | Should -Match 'Gateway\s+192\.0\.2\.1\s'
        $single | Should -Not -Match 'fe80::1'
        $single | Should -Match 'DNS servers\s+192\.0\.2\.53\s+198\.51\.100\.53'
        $single | Should -Not -Match '2001:db8::53'
        $single | Should -Match 'Network\s+example\.test'

        $disconnected = New-ViewRow 'NetIPConfiguration' @{
            InterfaceAlias = 'Wi-Fi'; NetAdapter = [pscustomobject] @{ Status = 'Disconnected' }; NetProfile = $null
            IPv4Address = @([pscustomobject] @{ IPAddress = '169.254.10.20'; PrefixLength = 16 }); IPv6Address = @()
            IPv4DefaultGateway = @(); IPv6DefaultGateway = @()
            DNSServer = @([pscustomobject] @{ AddressFamily = 23; ServerAddresses = @('fec0:0:0:ffff::1') })
        }
        $both = $connected, $disconnected | ConvertTo-TestEverydayText -Width 120
        $both | Should -Match 'Wi-Fi \(disconnected\)\s+│\s+169\.254\.10\.20/16'
        $both | Should -Not -Match 'fec0'
    }

    It 'shows routes with on-link next hops, the metric Windows compares and the default route' {
        $rows = @(
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#ROOT/StandardCimv2/MSFT_NetRoute' @{ DestinationPrefix = '0.0.0.0/0'; NextHop = '192.0.2.1'; InterfaceAlias = 'Ethernet'; RouteMetric = [uint16] 0; InterfaceMetric = [uint32] 25; Store = 'ActiveStore' }
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#MSFT_NetRoute' @{ DestinationPrefix = '192.0.2.0/24'; NextHop = '0.0.0.0'; InterfaceAlias = 'Ethernet'; RouteMetric = [uint16] 256; InterfaceMetric = [uint32] 25; Store = 'ActiveStore' }
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#MSFT_NetRoute' @{ DestinationPrefix = '::/0'; NextHop = 'fe80::1'; InterfaceAlias = 'Ethernet'; RouteMetric = [uint16] 0; InterfaceMetric = [uint32] 25; Store = 'PersistentStore' }
        )
        $text = $rows | ConvertTo-TestEverydayText -Width 100
        $text | Should -Match '0\.0\.0\.0/0 default\s+│\s+192\.0\.2\.1\s+│\s+Ethernet\s+│\s+25\s+│'
        $text | Should -Match '192\.0\.2\.0/24\s+│\s+on-link\s+│\s+Ethernet\s+│\s+281\s+│'
        $text | Should -Match 'Persistent'
        $text | Should -Match '3 routes · default via 192\.0\.2\.1 \(Ethernet\), fe80::1 \(Ethernet\)'
    }

    It 'lists the DNS servers of each interface on one line' {
        $rows = @(
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#ROOT/StandardCimv2/MSFT_DNSClientServerAddress' @{ InterfaceAlias = 'Ethernet'; AddressFamily = [uint16] 2; ServerAddresses = @('192.0.2.53', '198.51.100.53') }
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#MSFT_DNSClientServerAddress' @{ InterfaceAlias = 'Ethernet'; AddressFamily = [uint16] 23; ServerAddresses = @() }
        )
        $text = $rows | ConvertTo-TestEverydayText -Width 100
        $text | Should -Match 'Ethernet\s+│\s+IPv4\s+│\s+192\.0\.2\.53, 198\.51\.100\.53'
        $text | Should -Match 'Ethernet\s+│\s+IPv6\s+│\s+—\s+│'
        $text | Should -Not -Match '\{\}'
    }
}

Describe 'Everyday output for Windows network commands' -Skip:([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
    It 'reports only the Test-NetConnection checks that ran' {
        # A port that answers: Windows skips the ping, which is not a failed ping.
        $open = New-ViewRow 'TestNetConnectionResult' @{
            ComputerName = 'api.example.test'; RemoteAddress = '192.0.2.10'; RemotePort = 443; InterfaceAlias = 'Ethernet'
            SourceAddress = [pscustomobject] @{ IPAddress = '192.0.2.20' }; PingSucceeded = $false; PingReplyDetails = $null; TcpTestSucceeded = $true; NameResolutionSucceeded = $true
        }
        $text = $open | ConvertTo-TestEverydayText -Width 100
        $text | Should -Match 'Port\s+443'
        $text | Should -Match 'TCP\s+\S+ Success'
        $text | Should -Match 'Source\s+192\.0\.2\.20'
        $text | Should -Not -Match 'Ping|Failed'

        # A closed port: the ping that followed answered.
        $closed = New-ViewRow 'TestNetConnectionResult' @{
            ComputerName = 'api.example.test'; RemoteAddress = '192.0.2.10'; RemotePort = 8443; InterfaceAlias = 'Ethernet'
            SourceAddress = [pscustomobject] @{ IPAddress = '192.0.2.20' }; PingSucceeded = $true; PingReplyDetails = [pscustomobject] @{ RoundtripTime = [long] 12 }; TcpTestSucceeded = $false; NameResolutionSucceeded = $true
        }
        $text = $closed | ConvertTo-TestEverydayText -Width 100
        $text | Should -Match 'Ping\s+\S+ Success'
        $text | Should -Match 'Latency \(ms\)\s+12'
        $text | Should -Match 'TCP\s+\S+ Failed'

        # No -Port: TcpTestSucceeded is false but no TCP test ran.
        $ping = New-ViewRow 'TestNetConnectionResult' @{
            ComputerName = 'api.example.test'; RemoteAddress = '192.0.2.10'; RemotePort = 0; InterfaceAlias = 'Ethernet'
            SourceAddress = [pscustomobject] @{ IPAddress = '192.0.2.20' }; PingSucceeded = $true; PingReplyDetails = [pscustomobject] @{ RoundtripTime = [long] 3 }; TcpTestSucceeded = $false; NameResolutionSucceeded = $true
        }
        $text = $ping | ConvertTo-TestEverydayText -Width 100
        $text | Should -Not -Match 'TCP|Port|Failed'

        # A ping that got no reply at all failed; it was not skipped.
        $lost = New-ViewRow 'TestNetConnectionResult' @{
            ComputerName = 'api.example.test'; RemoteAddress = '192.0.2.10'; RemotePort = 0; InterfaceAlias = 'Ethernet'
            SourceAddress = [pscustomobject] @{ IPAddress = '192.0.2.20' }; PingSucceeded = $false; PingReplyDetails = $null; TcpTestSucceeded = $false; NameResolutionSucceeded = $true
        }
        $lost | ConvertTo-TestEverydayText -Width 100 | Should -Match 'Ping\s+\S+ Failed'
    }

    It 'keeps the link speed of connected adapters over MAC addresses in a narrow console' {
        $rows = @(
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#ROOT/StandardCimv2/MSFT_NetAdapter' @{ Name = 'Ethernet example adapter name'; Status = 'Up'; MacAddress = '00-11-22-33-44-55'; LinkSpeed = '1 Gbps'; InterfaceDescription = 'Example Family Controller with a long description' }
            New-ViewRow 'Microsoft.Management.Infrastructure.CimInstance#MSFT_NetAdapter' @{ Name = 'Wi-Fi'; Status = 'Disconnected'; MacAddress = '00-11-22-33-44-66'; LinkSpeed = '0 bps'; InterfaceDescription = 'Example Wireless' }
        )
        $text = $rows | ConvertTo-TestEverydayText -Width 70
        $text | Should -Match 'Ethernet example adapter name\s+│\s+\S+ Up\s+│\s+1 Gbps'
        $text | Should -Not -Match '0 bps'
        $text | Should -Match 'MacAddress'
        $text | Should -Not -Match '00-11-22'
    }
}
