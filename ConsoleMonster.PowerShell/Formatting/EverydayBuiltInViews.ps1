# Trusted built-in definitions. Native Format-* still owns its selected columns and expressions.
@{
    TypeName = 'Microsoft.PowerShell.Commands.MemberDefinition'
    Group = 'Member'
    GroupBy = 'MemberType'
    Title = { "TypeName: $($_.TypeName)" }
    GroupHeadersAsRows = $true
    Property = @(
        'Name'
        @{ Label = 'MemberType'; Expression = { [string] $_.MemberType } }
        @{ Label = 'Definition'; Expression = 'Definition'; Presenter = 'MemberSignature'; MaxLines = 0 }
    )
}
@{
    TypeName = @(
        'System.Management.Automation.CmdletInfo'
        'System.Management.Automation.FunctionInfo'
        'System.Management.Automation.FilterInfo'
        'System.Management.Automation.AliasInfo'
        'System.Management.Automation.ApplicationInfo'
        'System.Management.Automation.ExternalScriptInfo'
        'System.Management.Automation.ConfigurationInfo'
    )
    Group = 'Command'
    GroupBy = 'ModuleName'
    GroupMinimumRows = 12
    Property = @(
        @{ Label = 'Name'; Expression = { if ($_.CommandType -eq 'Alias') { $_.Name + ' -> ' + $_.Definition } else { $_.Name } }; Priority = 10 }
        @{ Label = 'CommandType'; Expression = { if ($_.CommandType -eq 'ExternalScript') { 'Script' } else { [string] $_.CommandType } }; Presenter = 'Chip'; Priority = 8 }
        @{ Label = 'Version'; Expression = { if ($_.Version -and $_.Version -ne [version] '0.0' -and $_.Version -ne [version] '0.0.0.0') { [string] $_.Version } } }
        'Source'
    )
}
@{
    TypeName = 'System.Management.Automation.PSModuleInfo'
    Group = 'Module'
    GroupBy = 'Name'
    GroupRepeatedOnly = $true
    Property = @(
        @{ Label = 'Name'; Expression = 'Name'; Priority = 10 }
        @{ Label = 'Version'; Expression = { [string] $_.Version }; Priority = 8 }
        @{ Label = 'ModuleType'; Expression = { [string] $_.ModuleType } }
        @{ Label = 'Commands'; Expression = { $_.ExportedCommands.Count }; Presenter = 'Identifier' }
        @{ Label = 'Path'; Expression = {
            $displayPath = [string] $_.Path
            $path = $displayPath.Replace('\', '/')
            $homeRoot = $HOME.Replace('\', '/').TrimEnd('/')
            $comparison = if ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT) { [StringComparison]::OrdinalIgnoreCase } else { [StringComparison]::Ordinal }
            if ($path.StartsWith('~/')) {
                'User ' + $displayPath
            } elseif ($homeRoot -and $path.StartsWith($homeRoot + '/', $comparison)) {
                'User ~' + $displayPath.Substring($homeRoot.Length)
            } else {
                $systemRoots = @($PSHOME, '/usr/local/share/powershell', '/usr/share/powershell', '/opt', '/Library/PowerShell', '/System/Library/PowerShell',
                    [Environment]::GetFolderPath('ProgramFiles'), [Environment]::GetFolderPath('Windows'))
                $system = $false
                foreach ($root in $systemRoots) {
                    if ($root -and $path.StartsWith($root.Replace('\', '/').TrimEnd('/') + '/', $comparison)) { $system = $true; break }
                }
                if ($system) { 'System ' + $displayPath } else { $displayPath }
            }
        }; Overflow = 'TruncateMiddle'; Priority = 7 }
    )
}
@{
    TypeName = 'Microsoft.PowerShell.Commands.HistoryInfo'
    Group = 'History'
    Property = @(
        @{ Label = 'Id'; Expression = 'Id'; Presenter = 'Identifier' }
        @{ Label = 'Started'; Expression = { $_.StartExecutionTime.ToString('HH:mm:ss') }; Alignment = 'Right' }
        @{ Label = 'Duration'; Expression = { $_.EndExecutionTime - $_.StartExecutionTime }; Presenter = 'DurationBar'; MinWidth = 16 }
        @{ Label = 'Status'; Expression = { ([string] $_.ExecutionStatus) -replace 'NotStarted', 'Not started' -replace 'AtBreakpoint', 'At breakpoint' }; Presenter = 'StatusWord' }
        @{ Label = 'CommandLine'; Expression = { $_.CommandLine -replace '[\r\n]+', ' ' }; Highlight = 'PowerShell'; MaxLines = 1; Overflow = 'Truncate'; Priority = 10 }
    )
}

@{
    TypeName = 'System.Management.Automation.Job'
    Group = 'Job'
    Property = @(
        @{ Label = 'Id'; Expression = 'Id'; Presenter = 'Identifier' }
        @{ Label = 'Name'; Expression = 'Name'; Priority = 9 }
        @{ Label = 'State'; Expression = { [string] $_.State }; Presenter = 'StatusWord'; Priority = 10 }
        @{ Label = 'Started'; Expression = { if ($_.PSBeginTime) { $_.PSBeginTime } }; Presenter = 'DateRelative'; Priority = 6 }
        @{ Label = 'Duration'; Expression = {
            if ($_.PSBeginTime) { $(if ($_.PSEndTime) { $_.PSEndTime } else { [datetime]::Now }) - $_.PSBeginTime }
        }; Presenter = 'DurationBar'; Priority = 7 }
        @{ Label = 'Output'; Expression = { if ($_.HasMoreData) { 'to receive' } }; Priority = 5 }
        @{ Label = 'Command'; Expression = { (([string] $_.Command) -replace '\s+', ' ').Trim() }; Highlight = 'PowerShell'; MaxLines = 1; Overflow = 'Truncate'; Priority = 8 }
    )
    HideEmptyColumns = $true
}
@{
    TypeName = 'System.Management.Automation.PSDriveInfo'
    Group = 'PSDrive'
    Property = @(
        @{ Label = 'Name'; Expression = 'Name'; Priority = 10 }
        @{ Label = 'Provider'; Expression = { [string] $_.Provider.Name }; Presenter = 'Chip'; Priority = 7 }
        @{ Label = 'Used'; Expression = { $_.Used }; Presenter = 'Bytes'; Priority = 8 }
        @{ Label = 'Free'; Expression = { $_.Free }; Presenter = 'Bytes'; Priority = 9 }
        @{ Label = 'Usage'; Expression = {
            $used = $_.Used; $free = $_.Free
            if ($null -ne $used -and $null -ne $free -and ($used + $free) -gt 0) { [double] $used / ($used + $free) }
        }; Presenter = 'Progress'; WarnAbove = 0.8; FailAbove = 0.95; Priority = 9 }
        @{ Label = 'Root'; Expression = { [string] $_.Root }; Overflow = 'TruncateMiddle'; Priority = 6 }
    )
    HideEmptyColumns = $true
}

# JSON, REST and CSV all arrive as PSCustomObject; keep the originals and infer only their displayed alignment.
@{
    TypeName = 'System.Management.Automation.PSCustomObject'
    Group = 'StructuredData'
    StructuredData = $true
}
# XML elements use the same view: attributes and child elements are their fields, under the names used to read them.
@{
    TypeName = @('System.Xml.XmlElement', 'System.Xml.XmlDocument')
    Group = 'Xml'
    StructuredData = $true
}
@{
    TypeName = 'Microsoft.PowerShell.Commands.TestConnectionCommand+PingStatus'
    Group = 'Ping'
    Property = @(
        @{ Label = 'Destination'; Expression = 'Destination'; Priority = 10 }
        @{ Label = 'Reply'; Expression = 'Ping'; Presenter = 'Identifier' }
        @{ Label = 'Address'; Expression = { [string] $_.Address } }
        @{ Label = 'Latency (ms)'; Expression = { if ([string] $_.Status -eq 'Success') { $_.Latency } }; Alignment = 'Right' }
        @{ Label = 'Status'; Expression = {
            $name = ([string] $_.Status) -replace '^Destination', '' -replace '^Ttl', 'TTL' -replace '^Icmp', 'ICMP'
            $words = ($name -creplace '(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])', ' ') -split ' ', 2
            if ($words.Count -gt 1) { $words[0] + ' ' + $words[1].ToLowerInvariant() } else { $words[0] }
        }; Presenter = 'Text'; Priority = 8
            Role = @(
                @{ Equals = 'Success'; Role = 'Pass' }
                foreach ($status in 'Unknown', 'Network unreachable', 'Host unreachable', 'Protocol unreachable',
                    'Port unreachable', 'No resources', 'Bad option', 'Hardware error', 'Packet too big', 'Timed out',
                    'Bad route', 'TTL expired', 'TTL reassembly time exceeded', 'Parameter problem', 'Source quench', 'Bad destination',
                    'Unreachable', 'Time exceeded', 'Bad header', 'Unrecognized next header', 'ICMP error', 'Scope mismatch') {
                    @{ Equals = $status; Role = 'Fail' }
                }
            )
        }
    )
}
@{
    TypeName = 'System.Net.IPAddress'
    Group = 'IPAddress'
    Property = @(
        @{ Label = 'Address'; Expression = { $_.ToString() }; Priority = 10 }
        @{ Label = 'Family'; Expression = {
            switch ([string] $_.AddressFamily) { { $_ -in 'InterNetwork', '2', 'IPv4' } { 'IPv4' } { $_ -in 'InterNetworkV6', '23', 'IPv6' } { 'IPv6' } default { $_ } }
        } }
    )
}
@{
    TypeName = 'System.Net.IPHostEntry'
    Group = 'DnsHost'
    Property = @(
        @{ Label = 'HostName'; Expression = 'HostName'; Priority = 10 }
        @{ Label = 'Addresses'; Expression = { ($_.AddressList | ForEach-Object { $_.ToString() }) -join ', ' } }
        @{ Label = 'Aliases'; Expression = { $_.Aliases -join ', ' } }
    )
}
# Select-String: one display row per matched or -Context line, grouped by file, with the matched text highlighted.
@{
    TypeName = 'Microsoft.PowerShell.Commands.MatchInfo'
    RowTypeName = 'ConsoleMonster.Everyday.MatchLine'
    Group = 'MatchInfo'
    Rows = {
        $match = $_
        $file = ''
        if ($match.Path -and $match.Path -ne 'InputStream') {
            $file = $match.Path
            if ($PWD.Provider.Name -eq 'FileSystem') { try { $file = $match.RelativePath($PWD.ProviderPath) } catch { } }
        }
        # Literal text in markup: brackets doubled, as Markup.Escape does.
        $tidy = { param($text) ([string] $text).Replace("`t", '    ').Replace('[', '[[').Replace(']', ']]') }
        $line = [string] $match.Line
        $marked = [Text.StringBuilder]::new()
        $at = 0
        foreach ($found in @($match.Matches)) {
            if ($null -eq $found -or $found.Length -le 0 -or $found.Index -lt $at -or $found.Index + $found.Length -gt $line.Length) { continue }
            [void] $marked.Append((& $tidy $line.Substring($at, $found.Index - $at)))
            [void] $marked.Append('[highlight]').Append((& $tidy $found.Value)).Append('[/]')
            $at = $found.Index + $found.Length
        }
        [void] $marked.Append((& $tidy $line.Substring($at)))
        $before = @(if ($match.Context) { $match.Context.DisplayPreContext })
        $after = @(if ($match.Context) { $match.Context.DisplayPostContext })
        for ($i = 0; $i -lt $before.Count; $i++) {
            [pscustomobject]@{ PSTypeName = 'ConsoleMonster.Everyday.MatchLine'; File = $file; Line = '[muted]' + ($match.LineNumber - $before.Count + $i) + '[/]'; Text = '[muted]' + (& $tidy $before[$i]) + '[/]' }
        }
        [pscustomobject]@{ PSTypeName = 'ConsoleMonster.Everyday.MatchLine'; File = $file; Line = [string] $match.LineNumber; Text = $marked.ToString() }
        for ($i = 0; $i -lt $after.Count; $i++) {
            [pscustomobject]@{ PSTypeName = 'ConsoleMonster.Everyday.MatchLine'; File = $file; Line = '[muted]' + ($match.LineNumber + $i + 1) + '[/]'; Text = '[muted]' + (& $tidy $after[$i]) + '[/]' }
        }
    }
    Title = { if ($_.File) { 'File: ' + $_.File } }
    Property = @(
        @{ Label = 'Line'; Expression = 'Line'; Presenter = 'Markup'; Alignment = 'Right' }
        @{ Label = 'Text'; Expression = 'Text'; Presenter = 'Markup'; Priority = 10 }
    )
}
# Certificates (Get-ChildItem Cert:\...): expiry status uses the same pass/warn/fail visuals as the certificate gallery.
# Status and days left follow the presentation clock (CONSOLEMONSTER_NOW in recordings), as relative dates do.
@{
    TypeName = 'System.Security.Cryptography.X509Certificates.X509Certificate2'
    Group = 'Certificate'
    Rows = {
        $now = [datetime]::Now
        $pinned = [datetimeoffset]::MinValue
        if ([datetimeoffset]::TryParse([string] $env:CONSOLEMONSTER_NOW, [cultureinfo]::InvariantCulture,
            [Globalization.DateTimeStyles]::AssumeUniversal, [ref] $pinned)) { $now = $pinned.LocalDateTime }
        $certificate = $_
        $row = [pscustomobject]@{
            PSTypeName = 'ConsoleMonster.Everyday.Certificate'
            Store = ''
            Status = if ($certificate.NotAfter -lt $now) { 'Expired' } elseif ($certificate.NotBefore -gt $now) { 'Not yet valid' }
                elseif ($certificate.NotAfter -lt $now.AddDays(30)) { 'Expiring' } else { 'Valid' }
            Subject = $certificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false)
            Issuer = $certificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $true)
            Expires = $certificate.NotAfter
            Days = ($certificate.NotAfter.Date - $now.Date).Days
            Thumbprint = $certificate.Thumbprint
        }
        $parent = [string] $certificate.PSParentPath
        if ($parent) { $row.Store = 'Store: ' + ($parent -replace '^Microsoft\.PowerShell\.Security\\Certificate::', 'Cert:\') }
        if (-not $row.Subject) { $row.Subject = $certificate.Subject }
        if (-not $row.Issuer) { $row.Issuer = $certificate.Issuer }
        $row
    }
    RowTypeName = 'ConsoleMonster.Everyday.Certificate'
    Title = { $_.Store }
    Property = @(
        @{ Label = 'Status'; Expression = 'Status'; Presenter = 'StatusWord'; Priority = 9 }
        @{ Label = 'Subject'; Expression = 'Subject'; Priority = 10 }
        @{ Label = 'Issuer'; Expression = 'Issuer'; Overflow = 'Truncate'; Priority = 6 }
        @{ Label = 'Expires'; Expression = 'Expires'; Presenter = 'Date'; Priority = 8 }
        @{ Label = 'Days'; Expression = 'Days'; Alignment = 'Right'; Priority = 7 }
        @{ Label = 'Thumbprint'; Expression = 'Thumbprint'; Overflow = 'TruncateMiddle'; Priority = 5 }
    )
}
@{
    TypeName = 'Microsoft.PowerShell.Commands.GroupInfo'
    Group = 'GroupInfo'
    Property = @(
        @{ Label = 'Name'; Expression = 'Name'; Priority = 10 }
        @{ Label = 'Count'; Expression = 'Count'; Presenter = 'DataBar'; Priority = 9 }
    )
}
@{
    TypeName = 'Microsoft.PowerShell.Commands.GenericMeasureInfo'
    Group = 'GenericMeasureInfo'
    SingleRecord = $true
    HideEmptyColumns = $true
    Property = @(
        @{ Label = 'Property'; Expression = { if ($_.Property) { $_.Property } else { 'Input' } }; Priority = 10 }
        'Count'
        'Sum'
        'Average'
        'Minimum'
        'Maximum'
        @{ Label = 'StandardDeviation'; Expression = { $deviation = $_.PSObject.Properties['StandardDeviation']; if ($deviation) { $deviation.Value } } }
    )
}
@{
    TypeName = 'Microsoft.PowerShell.Commands.TextMeasureInfo'
    Group = 'TextMeasureInfo'
    SingleRecord = $true
    HideEmptyColumns = $true
    Property = @(
        @{ Label = 'Property'; Expression = { if ($_.Property) { $_.Property } else { 'Input' } }; Priority = 10 }
        'Lines'
        'Words'
        'Characters'
    )
}
# Measure-Command and date arithmetic: a readable duration beside PowerShell's exact value.
@{
    TypeName = 'System.TimeSpan'
    Group = 'TimeSpan'
    Property = @(
        @{ Label = 'Duration'; Expression = { [timespan] $_ }; Presenter = 'Duration'; Priority = 10 }
        @{ Label = 'Exact'; Expression = { ([timespan] $_).ToString() }; Alignment = 'Right' }
    )
}
@{
    TypeName = @(
        'Microsoft.PowerShell.PSResourceGet.UtilClasses.PSResourceInfo'
        'Microsoft.PowerShell.Commands.PSRepositoryItemInfo'
    )
    Group = 'InstalledModule'
    Property = @(
        @{ Label = 'Name'; Expression = 'Name'; Priority = 10 }
        @{ Label = 'Version'; Expression = { [string] $_.Version }; Priority = 9 }
        @{ Label = 'Repository'; Expression = 'Repository'; Presenter = 'Chip'; Priority = 8 }
        'Author'
        @{ Label = 'Published'; Expression = 'PublishedDate'; Presenter = 'DateRelative' }
    )
    HideEmptyColumns = $true
}

@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#ROOT/Microsoft/Windows/Storage/MSFT_Volume'
        'Microsoft.Management.Infrastructure.CimInstance#MSFT_Volume'
    )
    Group = 'Volume'
    Property = @(
        @{ Label = 'Drive'; Expression = { if ($_.DriveLetter -and $_.DriveLetter -ne [char] 0) { [string] $_.DriveLetter } }; Priority = 10 }
        @{ Label = 'Label'; Expression = 'FileSystemLabel'; Priority = 9 }
        @{ Label = 'File system'; Expression = 'FileSystemType' }
        @{ Label = 'Health'; Expression = 'HealthStatus'; Presenter = 'StatusWord'; Priority = 8 }
        @{ Label = 'Size'; Expression = 'Size'; Presenter = 'Bytes' }
        @{ Label = 'Used'; Expression = {
            if ($_.Size -gt 0 -and $null -ne $_.SizeRemaining -and $_.SizeRemaining -le $_.Size) {
                1.0 - ([double] $_.SizeRemaining / $_.Size)
            }
        }; Presenter = 'Progress'; WarnAbove = 0.8; FailAbove = 0.95; Priority = 7 }
    )
}

if ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT) {
    @{
        TypeName = @(
            'Microsoft.Management.Infrastructure.CimInstance#ROOT/Microsoft/Windows/Storage/MSFT_Disk'
            'Microsoft.Management.Infrastructure.CimInstance#MSFT_Disk'
        )
        Group = 'Disk'
        Property = @(
            @{ Label = 'Number'; Expression = 'Number'; Presenter = 'Identifier' }
            @{ Label = 'Name'; Expression = 'FriendlyName'; Priority = 10 }
            @{ Label = 'Bus'; Expression = 'BusType' }
            @{ Label = 'Partition'; Expression = 'PartitionStyle' }
            @{ Label = 'Health'; Expression = 'HealthStatus'; Presenter = 'StatusWord'; Priority = 8 }
            @{ Label = 'Status'; Expression = { $_.OperationalStatus -join ', ' }; Presenter = 'StatusWord'; Priority = 9 }
            @{ Label = 'Size'; Expression = 'Size'; Presenter = 'Bytes'; Priority = 7 }
        )
    }
    @{
        TypeName = @(
            'Microsoft.Management.Infrastructure.CimInstance#ROOT/StandardCimv2/MSFT_NetTCPConnection'
            'Microsoft.Management.Infrastructure.CimInstance#MSFT_NetTCPConnection'
        )
        Group = 'TcpConnection'
        Property = @(
            @{ Label = 'Local'; Expression = {
                $address = $_.LocalAddress
                if ($address -like '*:*') { $address = '[' + $address + ']' }
                "$($address):$($_.LocalPort)"
            }; Priority = 10 }
            @{ Label = 'Remote'; Expression = {
                $address = $_.RemoteAddress
                if ($address -like '*:*') { $address = '[' + $address + ']' }
                "$($address):$($_.RemotePort)"
            }; Priority = 9 }
            @{ Label = 'State'; Expression = { [string] $_.State }; Presenter = 'StatusWord'; Priority = 8 }
            @{ Label = 'Process'; Expression = {
                if ($_.OwningProcess -le 0 -or $_.PSComputerName) { return }
                try {
                    $process = [Diagnostics.Process]::GetProcessById([int] $_.OwningProcess)
                    try { $process.ProcessName } finally { $process.Dispose() }
                } catch [ArgumentException], [InvalidOperationException], [ComponentModel.Win32Exception] {
                    # A TCP entry can outlive its process or belong to a protected process.
                }
            } }
            @{ Label = 'PID'; Expression = 'OwningProcess'; Presenter = 'Identifier' }
        )
    }
    @{
        TypeName = @(
            'Microsoft.Management.Infrastructure.CimInstance#Root/Microsoft/Windows/TaskScheduler/MSFT_ScheduledTask'
            'Microsoft.Management.Infrastructure.CimInstance#MSFT_ScheduledTask'
        )
        Group = 'ScheduledTask'
        Property = @(
            @{ Label = 'Path'; Expression = 'TaskPath'; Overflow = 'TruncateMiddle' }
            @{ Label = 'Task'; Expression = 'TaskName'; Priority = 10 }
            @{ Label = 'State'; Expression = { [string] $_.State }; Presenter = 'StatusWord'; Priority = 9; Role = @(
                @{ Equals = 'Running'; Role = 'Running' }
                @{ Equals = 'Disabled'; Role = 'Muted' }
            ) }
        )
    }
    @{
        TypeName = 'Microsoft.PowerShell.Commands.LocalUser'
        Group = 'LocalUser'
        Property = @(
            @{ Label = 'Name'; Expression = 'Name'; Priority = 10 }
            @{ Label = 'Enabled'; Expression = 'Enabled'; Presenter = 'Boolean'; Priority = 9; Role = @{ Equals = 'False'; Role = 'Muted' } }
            @{ Label = 'Last logon'; Expression = { if ($_.LastLogon) { $_.LastLogon } else { 'never' } }; Presenter = 'DateRelative'; Priority = 8 }
            @{ Label = 'Password expires'; Expression = 'PasswordExpires'; Presenter = 'Date' }
            @{ Label = 'Description'; Expression = { ([string] $_.Description).Trim() }; Overflow = 'Truncate' }
        )
    }

    # Get-Acl: the owner heads a table of access rules; the security object itself stays unchanged.
    @{
        TypeName = @(
            'System.Security.AccessControl.FileSystemSecurity'
            'System.Security.AccessControl.RegistrySecurity'
        )
        RowTypeName = 'ConsoleMonster.Everyday.AccessRule'
        Group = 'AccessRule'
        HideEmptyColumns = $true
        Rows = {
            # The security object's own methods: its Owner and Access properties need Microsoft.PowerShell.Security loaded.
            $security = $_.PSObject.BaseObject
            $path = ([string] $_.PSPath) -replace '^Microsoft\.PowerShell\.Core\\(FileSystem|Registry)::', ''
            $owner = try { [string] $security.GetOwner([System.Security.Principal.NTAccount]) } catch { [string] $security.GetOwner([System.Security.Principal.SecurityIdentifier]) }
            $heading = (@($path, $(if ($owner) { 'Owner: ' + $owner })) | Where-Object { $_ }) -join ' · '
            $registry = $security -is [System.Security.AccessControl.RegistrySecurity]
            $container = $registry -or $security -is [System.Security.AccessControl.DirectorySecurity]
            $sentence = { param($words) if ($words.Count -gt 1) { ($words[0..($words.Count - 2)] -join ', ') + ' and ' + $words[-1] } else { $words -join '' } }
            foreach ($rule in @($security.GetAccessRules($true, $true, [System.Security.Principal.NTAccount]))) {
                $raw = if ($registry) { [int] $rule.RegistryRights } else { [int] $rule.FileSystemRights }
                $rights = [Collections.Generic.List[string]]::new()
                if ($raw -band 0x10000000) { $rights.Add('full control') }
                if ($raw -band [int]::MinValue) { $rights.Add('read') }
                if ($raw -band 0x40000000) { $rights.Add('write') }
                if ($raw -band 0x20000000) { $rights.Add('execute') }
                $specific = $raw -band 0x0FFFFFFF
                if ($specific) {
                    $name = if ($registry) { [string] [System.Security.AccessControl.RegistryRights] $specific } else { [string] [System.Security.AccessControl.FileSystemRights] $specific }
                    # Synchronize accompanies most file rights; it is named only when it is the whole grant.
                    $parts = @($name -split ', ')
                    if ($parts.Count -gt 1) { $parts = @($parts | Where-Object { $_ -ne 'Synchronize' }) }
                    if ($name -match '^-?\d+$') { $rights.Add('special') }
                    else { foreach ($part in $parts) { $rights.Add(($part -creplace '(?<=[a-z])(?=[A-Z])', ' ').ToLowerInvariant()) } }
                }
                $text = & $sentence $rights
                $appliesTo = $null
                if ($container) {
                    $only = [int] $rule.PropagationFlags -band 2
                    $targets = @(
                        if (-not $only) { if ($registry) { 'this key' } else { 'this folder' } }
                        if ([int] $rule.InheritanceFlags -band 1) { if ($registry) { 'subkeys' } else { 'subfolders' } }
                        if (([int] $rule.InheritanceFlags -band 2) -and -not $registry) { 'files' }
                    )
                    $appliesTo = (& $sentence $targets) + $(if ($only) { ' only' })
                    # NoPropagateInherit: inherited by the immediate children only, not by their descendants.
                    if ($targets.Count -gt 1 -and ([int] $rule.PropagationFlags -band 1)) { $appliesTo += ' (one level)' }
                    if ($appliesTo) { $appliesTo = $appliesTo.Substring(0, 1).ToUpperInvariant() + $appliesTo.Substring(1) }
                }
                [pscustomobject]@{
                    PSTypeName = 'ConsoleMonster.Everyday.AccessRule'
                    Heading = $heading
                    Access = [string] $rule.AccessControlType
                    Identity = [string] $rule.IdentityReference
                    Rights = if ($text) { $text.Substring(0, 1).ToUpperInvariant() + $text.Substring(1) } else { 'None' }
                    AppliesTo = $appliesTo
                    Inherited = if ($rule.IsInherited) { 'Inherited' } else { 'Explicit' }
                }
            }
        }
        Title = { $_.Heading }
        Property = @(
            @{ Label = 'Access'; Expression = 'Access'; Presenter = 'StatusWord'; Priority = 9 }
            @{ Label = 'Identity'; Expression = 'Identity'; MaxWidth = 44; Priority = 10 }
            @{ Label = 'Rights'; Expression = 'Rights'; Priority = 8 }
            @{ Label = 'Applies to'; Expression = 'AppliesTo'; Priority = 6 }
            @{ Label = 'Inherited'; Expression = 'Inherited'; Presenter = 'Text'; Role = @{ Equals = 'Inherited'; Role = 'Muted' }; Priority = 7 }
        )
    }
    @{
        TypeName = @(
            'Microsoft.Management.Infrastructure.CimInstance#ROOT/StandardCimv2/MSFT_NetIPAddress'
            'Microsoft.Management.Infrastructure.CimInstance#MSFT_NetIPAddress'
        )
        Group = 'NetIPAddress'
        Property = @(
            @{ Label = 'Interface'; Expression = 'InterfaceAlias'; Priority = 10 }
            @{ Label = 'Address'; Expression = 'IPAddress'; Priority = 9 }
            @{ Label = 'Prefix'; Expression = 'PrefixLength' }
            @{ Label = 'Family'; Expression = {
                switch ([string] $_.AddressFamily) { { $_ -in 'InterNetwork', '2', 'IPv4' } { 'IPv4' } { $_ -in 'InterNetworkV6', '23', 'IPv6' } { 'IPv6' } default { $_ } }
            } }
            @{ Label = 'State'; Expression = { ([string] $_.AddressState) -creplace '(?<=[a-z])(?=[A-Z])', ' ' }; Presenter = 'StatusWord' }
        )
    }
    @{
        TypeName = @(
            'Microsoft.Management.Infrastructure.CimInstance#ROOT/StandardCimv2/MSFT_NetAdapter'
            'Microsoft.Management.Infrastructure.CimInstance#MSFT_NetAdapter'
        )
        Group = 'NetAdapter'
        # The link speed outlasts the MAC address at narrow widths; an adapter that is not present is muted.
        Property = @(
            @{ Label = 'Name'; Expression = 'Name'; Priority = 10 }
            @{ Label = 'Status'; Expression = { [string] $_.Status }; Presenter = 'StatusWord'; Priority = 9; Role = @{ Equals = 'Not Present'; Role = 'Muted' } }
            @{ Label = 'LinkSpeed'; Expression = { if ([string] $_.Status -eq 'Up') { $_.LinkSpeed } }; Alignment = 'Right'; Priority = 8 }
            @{ Label = 'MacAddress'; Expression = 'MacAddress'; Priority = 6 }
            @{ Label = 'Description'; Expression = 'InterfaceDescription'; Overflow = 'Truncate'; Priority = 5 }
        )
    }
    @{
        TypeName = @(
            'Microsoft.DnsClient.Commands.DnsRecord'
            'Microsoft.DnsClient.Commands.DnsRecord_A'
            'Microsoft.DnsClient.Commands.DnsRecord_AAAA'
            'Microsoft.DnsClient.Commands.DnsRecord_CNAME'
            'Microsoft.DnsClient.Commands.DnsRecord_MX'
            'Microsoft.DnsClient.Commands.DnsRecord_NS'
            'Microsoft.DnsClient.Commands.DnsRecord_PTR'
            'Microsoft.DnsClient.Commands.DnsRecord_SRV'
            'Microsoft.DnsClient.Commands.DnsRecord_SOA'
            'Microsoft.DnsClient.Commands.DnsRecord_TXT'
        )
        Group = 'DnsRecord'
        Property = @(
            @{ Label = 'Name'; Expression = 'Name'; Priority = 10 }
            @{ Label = 'Type'; Expression = { [string] $_.Type } }
            'TTL'
            @{ Label = 'Answer'; Expression = {
                $record = $_
                switch ([string] $record.Type) {
                    'A' { $record.IPAddress }
                    'AAAA' { $record.IPAddress }
                    'CNAME' { $record.NameHost }
                    'NS' { $record.NameHost }
                    'PTR' { $record.NameHost }
                    'MX' { [string] $record.Preference + ' ' + $record.NameExchange }
                    'TXT' { $record.Strings -join ' ' }
                    'SRV' { [string] $record.NameTarget + ':' + $record.Port }
                    'SOA' { $record.PrimaryServer }
                }
            }; Priority = 9; MaxLines = 2 }
        )
    }
    # Test-NetConnection: only the checks that ran. A port test skips the ping when the port answers, so neither a
    # skipped ping nor a TCP result without -Port is reported as a failure.
    @{
        TypeName = 'TestNetConnectionResult'
        Group = 'NetConnection'
        SingleRecord = $true
        HideEmptyColumns = $true
        Property = @(
            @{ Label = 'Computer'; Expression = 'ComputerName'; Priority = 10 }
            @{ Label = 'Address'; Expression = { $address = $_.PSObject.Properties['RemoteAddress']; if ($address -and $address.Value) { [string] $address.Value } }; Priority = 9 }
            @{ Label = 'Port'; Expression = { $port = $_.PSObject.Properties['RemotePort']; if ($port -and $port.Value -gt 0) { $port.Value } }; Alignment = 'Right'; Priority = 8 }
            @{ Label = 'Name lookup'; Expression = {
                $lookup = $_.PSObject.Properties['NameResolutionSucceeded']
                if ($lookup -and $lookup.Value -eq $false) { 'Failed' }
            }; Presenter = 'StatusWord'; Priority = 9 }
            @{ Label = 'Ping'; Expression = {
                $result = $_.PSObject.Properties['PingSucceeded']
                $reply = $_.PSObject.Properties['PingReplyDetails']
                # A ping is skipped only when a port was given and it answered; any other ping that did not succeed failed.
                $port = $_.PSObject.Properties['RemotePort']
                $tcp = $_.PSObject.Properties['TcpTestSucceeded']
                $skipped = $port -and $port.Value -gt 0 -and $tcp -and $tcp.Value -eq $true -and -not ($reply -and $null -ne $reply.Value)
                if ($result -and $result.Value) { 'Success' } elseif ($result -and -not $skipped) { 'Failed' }
            }; Presenter = 'StatusWord'; Priority = 8 }
            @{ Label = 'Latency (ms)'; Expression = {
                $result = $_.PSObject.Properties['PingSucceeded']
                $reply = $_.PSObject.Properties['PingReplyDetails']
                if ($result -and $result.Value -and $reply -and $null -ne $reply.Value) { $reply.Value.RoundtripTime }
            }; Alignment = 'Right'; Priority = 6 }
            @{ Label = 'TCP'; Expression = {
                $port = $_.PSObject.Properties['RemotePort']
                $result = $_.PSObject.Properties['TcpTestSucceeded']
                if ($port -and $port.Value -gt 0 -and $result -and $null -ne $result.Value) { if ($result.Value) { 'Success' } else { 'Failed' } }
            }; Presenter = 'StatusWord'; Priority = 9 }
            @{ Label = 'Interface'; Expression = 'InterfaceAlias'; Priority = 5 }
            @{ Label = 'Source'; Expression = {
                $source = $_.PSObject.Properties['SourceAddress']
                if ($source -and $source.Value) { $ip = $source.Value.PSObject.Properties['IPAddress']; if ($ip) { [string] $ip.Value } else { [string] $source.Value } }
            }; Priority = 4 }
        )
    }
}

# The views below match only the objects their commands return, so they register everywhere; synthetic objects test them on any platform.

# Hashtable entries and Get-ChildItem Env:. Path lists (PATH, PSModulePath, ...DIRS) show one folder per line, missing folders
# muted, and secrets (by name or shape) are masked.
@{
    TypeName = 'System.Collections.DictionaryEntry'
    Group = 'DictionaryEntry'
    Property = @(
        @{ Label = 'Name'; Expression = { [string] $_.Key }; Priority = 10 }
        @{ Label = 'Value'; Expression = {
            $value = $_.Value
            $name = [string] $_.Key
            # Passwords, tokens and keys by name or shape are masked on the screen; the entry keeps its value.
            $shown = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Values.SecretValues'))::Display($name, $value)
            if ($value -is [string] -and $shown -isnot [string]) { return $shown }
            if ($value -isnot [string] -or [string] $_.PSDrive -ne 'Env' -or $name -notmatch '(?i)path$|dirs$' -or $value.IndexOf([IO.Path]::PathSeparator) -lt 0) { return $value }
            $lines = foreach ($folder in $value.Split([IO.Path]::PathSeparator)) {
                if (-not $folder) { continue }
                $text = $folder.Replace('[', '[[').Replace(']', ']]')
                $exists = try { [IO.Directory]::Exists([Environment]::ExpandEnvironmentVariables($folder)) } catch { $false }
                if ($exists) { $text } else { '[muted]' + $text + '[/]' }
            }
            ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Widgets.TableCell'))::new(($lines -join "`n"))
        }; MaxLines = 0 }
    )
}

# Get-EventLog (Windows PowerShell): the same columns as Get-WinEvent.
@{
    TypeName = 'System.Diagnostics.EventLogEntry'
    Group = 'EventLogEntry'
    Property = @(
        @{ Label = 'TimeGenerated'; Expression = 'TimeGenerated'; Presenter = 'Date'; Priority = 8 }
        @{ Label = 'Id'; Expression = { $_.InstanceId -band 0xFFFF }; Presenter = 'Identifier'; Priority = 7 }
        @{ Label = 'Level'; Expression = {
            switch ([string] $_.EntryType) { 'SuccessAudit' { 'Audit success' } 'FailureAudit' { 'Audit failure' } { $_ -in '0', '' } { 'Information' } default { $_ } }
        }; Presenter = 'StatusWord'; Priority = 9 }
        @{ Label = 'Source'; Expression = 'Source'; Priority = 6; MaxLines = 1; Overflow = 'Truncate' }
        @{ Label = 'Message'; Expression = { if ($_.Message) { ($_.Message -split '\r?\n')[0] } }; Priority = 10 }
    )
}

# Get-CimInstance / Get-WmiObject Win32_LogicalDisk: drive, label, type, capacity and a usage bar.
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_LogicalDisk'
        'Microsoft.Management.Infrastructure.CimInstance#Win32_LogicalDisk'
        'System.Management.ManagementObject#root\cimv2\Win32_LogicalDisk'
    )
    Group = 'LogicalDisk'
    Property = @(
        @{ Label = 'Drive'; Expression = 'DeviceID'; Priority = 10 }
        @{ Label = 'Label'; Expression = 'VolumeName'; Priority = 8 }
        @{ Label = 'Type'; Expression = {
            switch ([int] $_.DriveType) { 2 { 'Removable' } 3 { 'Local' } 4 { 'Network' } 5 { 'Optical' } 6 { 'RAM disk' } default { 'Unknown' } }
        }; Presenter = 'Chip' }
        @{ Label = 'File system'; Expression = 'FileSystem' }
        @{ Label = 'Size'; Expression = 'Size'; Presenter = 'Bytes'; Priority = 6 }
        @{ Label = 'Free'; Expression = 'FreeSpace'; Presenter = 'Bytes'; Priority = 7 }
        @{ Label = 'Used'; Expression = {
            if ($_.Size -gt 0 -and $null -ne $_.FreeSpace -and $_.FreeSpace -le $_.Size) { 1.0 - ([double] $_.FreeSpace / $_.Size) }
        }; Presenter = 'Progress'; WarnAbove = 0.8; FailAbove = 0.95; Priority = 9 }
    )
    HideEmptyColumns = $true
}

# Get-CimInstance Win32_OperatingSystem: one record with the release, uptime and memory in use.
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_OperatingSystem'
        'Microsoft.Management.Infrastructure.CimInstance#Win32_OperatingSystem'
        'System.Management.ManagementObject#root\cimv2\Win32_OperatingSystem'
    )
    Group = 'OperatingSystem'
    SingleRecord = $true
    HideEmptyColumns = $true
    Property = @(
        @{ Label = 'Name'; Expression = { ([string] $_.Caption).Trim() }; Priority = 10 }
        @{ Label = 'Version'; Expression = 'Version'; Priority = 9 }
        @{ Label = 'Architecture'; Expression = 'OSArchitecture' }
        @{ Label = 'Computer'; Expression = 'CSName'; Priority = 8 }
        @{ Label = 'Installed'; Expression = {
            $date = $_.InstallDate
            # Get-WmiObject returns DMTF text; Get-CimInstance returns dates.
            if ($date -is [string]) { try { [Management.ManagementDateTimeConverter]::ToDateTime($date) } catch { } } else { $date }
        }; Presenter = 'Date' }
        @{ Label = 'Last boot'; Expression = {
            $date = $_.LastBootUpTime
            if ($date -is [string]) { try { [Management.ManagementDateTimeConverter]::ToDateTime($date) } catch { } } else { $date }
        }; Presenter = 'DateRelative'; Priority = 7 }
        @{ Label = 'Memory'; Expression = { if ($_.TotalVisibleMemorySize) { [uint64] $_.TotalVisibleMemorySize * 1KB } }; Presenter = 'Bytes'; Priority = 6 }
        @{ Label = 'Memory used'; Expression = {
            if ($_.TotalVisibleMemorySize -gt 0 -and $null -ne $_.FreePhysicalMemory) { 1.0 - ([double] $_.FreePhysicalMemory / $_.TotalVisibleMemorySize) }
        }; Presenter = 'Progress'; WarnAbove = 0.85; FailAbove = 0.95; Priority = 6 }
    )
}

# Get-HotFix: update id, kind, when and by whom it was installed.
@{
    TypeName = @(
        'System.Management.ManagementObject#root\cimv2\Win32_QuickFixEngineering'
        'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_QuickFixEngineering'
        'Microsoft.Management.Infrastructure.CimInstance#Win32_QuickFixEngineering'
    )
    Group = 'HotFix'
    Property = @(
        @{ Label = 'HotFixID'; Expression = 'HotFixID'; Presenter = 'Identifier'; Priority = 10 }
        @{ Label = 'Description'; Expression = 'Description'; Presenter = 'Chip'; Priority = 8 }
        @{ Label = 'Installed'; Expression = 'InstalledOn'; Presenter = 'DateRelative'; Priority = 9 }
        @{ Label = 'InstalledBy'; Expression = 'InstalledBy'; Overflow = 'TruncateMiddle' }
        @{ Label = 'Computer'; Expression = 'CSName'; Priority = 5 }
    )
    HideEmptyColumns = $true
}

# Get-WindowsOptionalFeature: the feature and its state, enabled in the pass colour, disabled muted, pending as a warning.
@{
    TypeName = @(
        'Microsoft.Dism.Commands.BasicFeatureObject'
        'Microsoft.Dism.Commands.AdvancedFeatureObject'
    )
    Group = 'OptionalFeature'
    Property = @(
        @{ Label = 'Feature'; Expression = 'FeatureName'; Priority = 10 }
        @{ Label = 'State'; Expression = {
            $state = [string] $_.State
            $words = ($state -creplace '(?<=[a-z])(?=[A-Z])', ' ') -split ' ', 2
            $text = if ($words.Count -gt 1) { $words[0] + ' ' + $words[1].ToLowerInvariant() } else { $state }
            if ($state -eq 'Enabled') { '[pass]' + $text + '[/]' } elseif ($state -like '*Pending') { '[warn]' + $text + '[/]' } else { '[muted]' + $text + '[/]' }
        }; Presenter = 'Markup'; Priority = 9 }
    )
}

# Get-NetFirewallRule: name, whether it is on, direction, action (allow in the pass colour, block in the fail colour) and profile.
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#root/standardcimv2/MSFT_NetFirewallRule'
        'Microsoft.Management.Infrastructure.CimInstance#MSFT_NetFirewallRule'
    )
    Group = 'FirewallRule'
    Property = @(
        @{ Label = 'Rule'; Expression = 'DisplayName'; Priority = 10 }
        @{ Label = 'Enabled'; Expression = { [string] $_.Enabled -eq 'True' }; Presenter = 'Boolean'; Priority = 8; Role = @{ Equals = 'False'; Role = 'Muted' } }
        @{ Label = 'Direction'; Expression = { [string] $_.Direction }; Presenter = 'Chip'; Priority = 7 }
        @{ Label = 'Action'; Expression = {
            $action = [string] $_.Action
            if ($action -eq 'Allow') { '[pass]Allow[/]' } elseif ($action -eq 'Block') { '[fail]Block[/]' } else { $action.Replace('[', '[[').Replace(']', ']]') }
        }; Presenter = 'Markup'; Priority = 9 }
        @{ Label = 'Profile'; Expression = { [string] $_.Profile } }
        @{ Label = 'Group'; Expression = 'DisplayGroup'; Overflow = 'Truncate'; Priority = 5 }
    )
    HideEmptyColumns = $true
}

# Get-ChildItem HKLM:\... and Get-Item: each key with its subkey and value counts and its values as name, type and data
# (default value first, secrets masked), under the parent key. RegistryValues reads them through the key's own methods.
@{
    TypeName = 'Microsoft.Win32.RegistryKey'
    Group = 'RegistryKey'
    Title = {
        # The parent as the drive names it (HKLM:\SOFTWARE), so it can be typed back.
        $parent = ([string] $_.PSParentPath) -replace '^Microsoft\.PowerShell\.Core\\Registry::', ''
        $drive = $_.PSDrive
        $root = if ($drive -is [System.Management.Automation.PSDriveInfo] -and $drive.Root) { $drive.Root.TrimEnd('\') }
        if ($root -and ($parent -eq $root -or $parent.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase))) {
            $parent = $drive.Name + ':\' + $parent.Substring($root.Length).TrimStart('\')
        }
        $parent
    }
    Property = @(
        @{ Label = 'Name'; Expression = { if ($_.PSChildName) { $_.PSChildName } else { ([string] $_.Name).Split('\')[-1] } }; Priority = 10 }
        @{ Label = 'Subkeys'; Expression = 'SubKeyCount'; Alignment = 'Right'; Priority = 7 }
        @{ Label = 'Values'; Expression = { ([ConsoleMonster.PowerShell.ConsoleViewRegistration].Assembly.GetType('ConsoleMonster.PowerShell.RegistryValues'))::ValueCount($_) }; Alignment = 'Right'; Priority = 6 }
        @{ Label = 'Data'; Expression = { ([ConsoleMonster.PowerShell.ConsoleViewRegistration].Assembly.GetType('ConsoleMonster.PowerShell.RegistryValues'))::KeyLines($_) }; MaxLines = 0; Overflow = 'Truncate'; Priority = 8 }
    )
}

# Invoke-WebRequest: the status in its class's colour, content type, size, server and the start of the content.
@{
    TypeName = @(
        'Microsoft.PowerShell.Commands.BasicHtmlWebResponseObject'
        'Microsoft.PowerShell.Commands.HtmlWebResponseObject'
        'Microsoft.PowerShell.Commands.WebResponseObject'
    )
    Group = 'WebResponse'
    SingleRecord = $true
    HideEmptyColumns = $true
    Property = @(
        @{ Label = 'Status'; Expression = {
            $code = [int] $_.StatusCode
            $text = ([string] $code + ' ' + [string] $_.StatusDescription).Trim().Replace('[', '[[').Replace(']', ']]')
            $role = if ($code -ge 500) { 'fail' } elseif ($code -ge 400) { 'warn' } elseif ($code -ge 300) { 'info' } else { 'pass' }
            '[' + $role + ']' + $text + '[/]'
        }; Presenter = 'Markup'; Priority = 10 }
        @{ Label = 'Content type'; Expression = { $_.Headers['Content-Type'] -join ', ' }; Priority = 8 }
        @{ Label = 'Size'; Expression = 'RawContentLength'; Presenter = 'Bytes'; Priority = 9 }
        @{ Label = 'Server'; Expression = { $_.Headers['Server'] -join ', ' } }
        @{ Label = 'Content'; Expression = {
            $content = $_.Content
            if ($content -is [string]) {
                # Read only as far as the preview needs; a large body is not split or scanned.
                $reader = [IO.StringReader]::new($content)
                $lines = [Collections.Generic.List[string]]::new()
                while ($lines.Count -lt 3 -and $null -ne ($line = $reader.ReadLine())) { if ($line.Trim()) { $lines.Add($line.Trim()) } }
                $lines -join "`n"
            }
        }; MaxLines = 3; Overflow = 'Truncate'; Priority = 7 }
    )
}

# Get-FileHash: the hash in full and the path relative to the current folder.
@{
    TypeName = @(
        'Microsoft.PowerShell.Commands.FileHashInfo'
        'Microsoft.Powershell.Utility.FileHash'
    )
    Group = 'FileHash'
    Property = @(
        @{ Label = 'Algorithm'; Expression = 'Algorithm'; Presenter = 'Chip'; Priority = 6 }
        @{ Label = 'Hash'; Expression = 'Hash'; Presenter = 'Identifier'; Priority = 10; MaxLines = 0 }
        @{ Label = 'Path'; Expression = {
            $path = [string] $_.Path
            if ($path -and $PWD.Provider.Name -eq 'FileSystem') {
                $root = $PWD.ProviderPath.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
                $comparison = if ([IO.Path]::DirectorySeparatorChar -eq '\') { [StringComparison]::OrdinalIgnoreCase } else { [StringComparison]::Ordinal }
                if ($path.StartsWith($root, $comparison)) { $path = $path.Substring($root.Length) }
            }
            $path
        }; Overflow = 'TruncateMiddle'; Priority = 8 }
    )
}

# Get-CimInstance / Get-WmiObject Win32_Service: the Get-Service columns plus the process id, the account and the exit code
# of a service that stopped with an error. 1077 (not started since boot) is not an error.
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_Service'
        'Microsoft.Management.Infrastructure.CimInstance#Win32_Service'
        'System.Management.ManagementObject#root\cimv2\Win32_Service'
    )
    Group = 'Win32Service'
    HideEmptyColumns = $true
    Property = @(
        @{ Label = 'Status'; Expression = { [string] $_.State }; Presenter = 'StatusWord'; Priority = 9 }
        @{ Label = 'Name'; Expression = 'Name'; Priority = 10 }
        @{ Label = 'DisplayName'; Expression = 'DisplayName'; MaxLines = 1; Overflow = 'Truncate'; Priority = 6 }
        @{ Label = 'StartType'; Expression = {
            $start = switch ([string] $_.StartMode) { 'Auto' { 'Automatic' } default { $_ } }
            $delayed = $_.PSObject.Properties['DelayedAutoStart']
            if ($start -eq 'Automatic' -and $delayed -and $delayed.Value) { $start = 'Automatic (delayed)' }
            if ($start -like 'Automatic*' -and [string] $_.State -ne 'Running') { '[warn]' + $start + '[/]' } else { $start }
        }; Presenter = 'Markup'; Priority = 7 }
        @{ Label = 'PID'; Expression = { if ($_.ProcessId -gt 0) { $_.ProcessId } }; Presenter = 'Identifier'; Priority = 5 }
        @{ Label = 'Exit code'; Expression = {
            # Both codes are UInt32. 1077 (never started) is a Windows code; 1066 points to the service's own code.
            $code = [long] $_.ExitCode
            if ([string] $_.State -eq 'Stopped' -and $code -ne 0 -and $code -ne 1077) {
                if ($code -eq 1066) { [long] $_.ServiceSpecificExitCode } else { $code }
            }
        }; Alignment = 'Right'; Role = @{ Above = 0; Role = 'Fail' }; Priority = 8 }
        @{ Label = 'Account'; Expression = 'StartName'; Overflow = 'Truncate'; Priority = 4 }
    )
}

# Get-CimInstance / Get-WmiObject Win32_Process: the Get-Process columns plus when each started and its command line.
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_Process'
        'Microsoft.Management.Infrastructure.CimInstance#Win32_Process'
        'System.Management.ManagementObject#root\cimv2\Win32_Process'
    )
    Group = 'Win32Process'
    HideEmptyColumns = $true
    Property = @(
        @{ Label = 'Id'; Expression = 'ProcessId'; Alignment = 'Right'; Priority = 9 }
        @{ Label = 'Name'; Expression = 'Name'; Priority = 10 }
        @{ Label = 'Memory'; Expression = { if ($null -ne $_.WorkingSetSize) { [uint64] $_.WorkingSetSize } }; Presenter = 'BytesBar'; Priority = 8 }
        @{ Label = 'Handles'; Expression = 'HandleCount'; Alignment = 'Right'; Priority = 5 }
        @{ Label = 'Started'; Expression = {
            $date = $_.CreationDate
            # Get-WmiObject returns DMTF text; Get-CimInstance returns dates.
            if ($date -is [string]) { if ($date) { try { [Management.ManagementDateTimeConverter]::ToDateTime($date) } catch { } } } else { $date }
        }; Presenter = 'DateRelative'; Priority = 6 }
        @{ Label = 'CommandLine'; Expression = { (([string] $_.CommandLine) -replace '\s+', ' ').Trim() }; MaxLines = 1; Overflow = 'Truncate'; Priority = 4 }
    )
}

# Get-ScheduledTaskInfo: when each task last ran and how that went, read from the scheduler's result code, and when it
# runs next. Codes that are not errors (still running, never run) are named instead of shown as numbers.
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#Root/Microsoft/Windows/TaskScheduler/MSFT_TaskDynamicInfo'
        'Microsoft.Management.Infrastructure.CimInstance#MSFT_TaskDynamicInfo'
    )
    Group = 'ScheduledTaskInfo'
    HideEmptyColumns = $true
    Property = @(
        @{ Label = 'Task'; Expression = {
            $path = [string] $_.TaskPath
            $name = ([string] $_.TaskName).Replace('[', '[[').Replace(']', ']]')
            if ($path -and $path -ne '\') { '[muted]' + $path.Replace('[', '[[').Replace(']', ']]') + '[/]' + $name } else { $name }
        }; Presenter = 'Markup'; Overflow = 'TruncateMiddle'; Priority = 10 }
        @{ Label = 'Last run'; Expression = {
            $time = $_.LastRunTime
            # The scheduler reports 1999-11-30 for a task that has never run.
            if ($time -is [datetime] -and $time.Year -ge 2000) { $time } else { 'never' }
        }; Presenter = 'DateRelative'; Priority = 8 }
        @{ Label = 'Result'; Expression = {
            $time = $_.LastRunTime
            if (-not ($time -is [datetime] -and $time.Year -ge 2000)) { return }
            switch ([uint32] $_.LastTaskResult) {
                0 { 'Success' } 267008 { 'Ready' } 267009 { 'Running' } 267010 { 'Disabled' } 267011 { 'Not yet run' }
                267012 { 'No more runs' } 267014 { 'Terminated' } 267045 { 'Queued' } 2147750687 { 'Already running' }
                2147946720 { 'Refused' } 3221225786 { 'Interrupted' } default { 'Failed' }
            }
        }; Presenter = 'StatusWord'; Priority = 9; Role = @(
            foreach ($word in 'Terminated', 'Already running', 'Refused', 'Interrupted') { @{ Equals = $word; Role = 'Warn' } }
            foreach ($word in 'Not yet run', 'No more runs', 'Queued') { @{ Equals = $word; Role = 'Muted' } }
        ) }
        @{ Label = 'Code'; Expression = {
            $code = [uint32] $_.LastTaskResult
            $known = 0, 267008, 267009, 267010, 267011, 267012, 267014, 267045, 2147750687, 2147946720, 3221225786
            $time = $_.LastRunTime
            if ($time -is [datetime] -and $time.Year -ge 2000 -and $known -notcontains $code) { if ($code -lt 65536) { [string] $code } else { '0x' + $code.ToString('X8') } }
        }; Alignment = 'Right'; Priority = 6 }
        @{ Label = 'Next run'; Expression = { if ($_.NextRunTime -is [datetime]) { $_.NextRunTime } }; Presenter = 'DateRelative'; Priority = 7 }
        @{ Label = 'Missed'; Expression = { if ($_.NumberOfMissedRuns -gt 0) { $_.NumberOfMissedRuns } }; Alignment = 'Right'; Role = @{ Above = 0; Role = 'Warn' }; Priority = 5 }
    )
}

# Get-LocalGroupMember: who is in the group, what kind of account it is and where it comes from. A member Windows cannot
# resolve (a deleted or cloud account shown as its SID) is marked.
@{
    TypeName = 'Microsoft.PowerShell.Commands.LocalPrincipal'
    Group = 'LocalPrincipal'
    Property = @(
        @{ Label = 'Name'; Expression = {
            $name = ([string] $_.Name).Replace('[', '[[').Replace(']', ']]')
            if ($name -match '^S-1-\d+(-\d+)+$') { '[warn]Unresolved[/] [muted]' + $name + '[/]' } else { $name }
        }; Presenter = 'Markup'; Overflow = 'Truncate'; MaxWidth = 44; Priority = 10 }
        @{ Label = 'Class'; Expression = { [string] $_.ObjectClass }; Presenter = 'Chip'; Priority = 8 }
        @{ Label = 'Source'; Expression = {
            switch ([string] $_.PrincipalSource) { 'ActiveDirectory' { 'Active Directory' } 'AzureAD' { 'Azure AD' } 'MicrosoftAccount' { 'Microsoft account' } default { $_ } }
        }; Priority = 9 }
    )
}

# Get-NetIPConfiguration: one row per interface with its IPv4 addresses, gateway and DNS servers, one per line. IPv6
# gateways and DNS servers are listed for an interface without IPv4 ones. A disconnected interface is muted and shows no
# gateway or DNS servers (Windows reports placeholder servers for it); a 169.254 address (none was assigned) is muted.
@{
    TypeName = 'NetIPConfiguration'
    Group = 'NetIPConfiguration'
    SingleRecord = $true
    HideEmptyColumns = $true
    Property = @(
        @{ Label = 'Interface'; Expression = {
            $name = ([string] $_.InterfaceAlias).Replace('[', '[[').Replace(']', ']]')
            $status = if ($_.NetAdapter) { [string] $_.NetAdapter.Status }
            if ($status -and $status -ne 'Up') { '[muted]' + $name + ' (' + $status.ToLowerInvariant() + ')[/]' } else { $name }
        }; Presenter = 'Markup'; Priority = 10 }
        @{ Label = 'IPv4'; Expression = {
            $lines = @(foreach ($address in @($_.IPv4Address)) {
                if ($address) {
                    $text = [string] $address.IPAddress + '/' + $address.PrefixLength
                    if ($text.StartsWith('169.254.')) { '[muted]' + $text + '[/]' } else { $text }
                }
            })
            if ($lines) { $lines -join "`n" }
        }; Presenter = 'Markup'; MaxLines = 0; MinWidth = 18; Priority = 9 }
        @{ Label = 'Gateway'; Expression = {
            if ($_.NetAdapter -and [string] $_.NetAdapter.Status -ne 'Up') { return }
            $hops = @(foreach ($route in @($_.IPv4DefaultGateway)) { if ($route) { [string] $route.NextHop } })
            if (-not $hops) { $hops = @(foreach ($route in @($_.IPv6DefaultGateway)) { if ($route) { [string] $route.NextHop } }) }
            if ($hops) { @($hops | Select-Object -Unique) -join "`n" }
        }; MaxLines = 0; Priority = 7 }
        @{ Label = 'DNS servers'; Expression = {
            if ($_.NetAdapter -and [string] $_.NetAdapter.Status -ne 'Up') { return }
            $entries = @(foreach ($entry in @($_.DNSServer)) { if ($entry) { $entry } })
            $servers = @(foreach ($entry in $entries) { if ([int] $entry.AddressFamily -eq 2) { $entry.ServerAddresses } })
            if (-not $servers) { $servers = @(foreach ($entry in $entries) { if ([int] $entry.AddressFamily -eq 23) { $entry.ServerAddresses } }) }
            $servers = @($servers | Where-Object { $_ } | Select-Object -Unique)
            if ($servers) { $servers -join "`n" }
        }; MaxLines = 0; Priority = 6 }
        @{ Label = 'IPv6'; Expression = {
            $lines = @(foreach ($address in @($_.IPv6Address)) { if ($address) { [string] $address.IPAddress } })
            if ($lines) { $lines -join "`n" }
        }; MaxLines = 0; Priority = 4 }
        @{ Label = 'Network'; Expression = { if ($_.NetProfile) { $_.NetProfile.Name } }; Priority = 5 }
    )
}

# Get-NetRoute: destination, next hop (on-link when there is none), interface and the metric Windows compares
# (route plus interface). Default routes are marked; routes kept across restarts say so.
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#ROOT/StandardCimv2/MSFT_NetRoute'
        'Microsoft.Management.Infrastructure.CimInstance#MSFT_NetRoute'
    )
    Group = 'NetRoute'
    HideEmptyColumns = $true
    Property = @(
        @{ Label = 'Destination'; Expression = {
            $prefix = [string] $_.DestinationPrefix
            if ($prefix -eq '0.0.0.0/0' -or $prefix -eq '::/0') { $prefix + ' [info]default[/]' } else { $prefix }
        }; Presenter = 'Markup'; Priority = 10 }
        @{ Label = 'Next hop'; Expression = {
            $hop = [string] $_.NextHop
            if (-not $hop -or $hop -eq '0.0.0.0' -or $hop -eq '::') { '[muted]on-link[/]' } else { $hop }
        }; Presenter = 'Markup'; Priority = 9 }
        @{ Label = 'Interface'; Expression = 'InterfaceAlias'; Overflow = 'Truncate'; Priority = 8 }
        @{ Label = 'Metric'; Expression = { [long] $_.RouteMetric + [long] $_.InterfaceMetric }; Alignment = 'Right'; Priority = 7 }
        @{ Label = 'Store'; Expression = { if ([string] $_.Store -eq 'PersistentStore') { 'Persistent' } }; Priority = 4 }
    )
}

# Get-DnsClientServerAddress: the DNS servers of each interface and address family on one line.
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#ROOT/StandardCimv2/MSFT_DNSClientServerAddress'
        'Microsoft.Management.Infrastructure.CimInstance#MSFT_DNSClientServerAddress'
    )
    Group = 'DnsClientServerAddress'
    Property = @(
        @{ Label = 'Interface'; Expression = 'InterfaceAlias'; Priority = 10 }
        @{ Label = 'Family'; Expression = {
            switch ([string] $_.AddressFamily) { { $_ -in 'InterNetwork', '2', 'IPv4' } { 'IPv4' } { $_ -in 'InterNetworkV6', '23', 'IPv6' } { 'IPv6' } default { $_ } }
        }; Priority = 8 }
        @{ Label = 'DNS servers'; Expression = { $servers = @($_.ServerAddresses) -join ', '; if ($servers) { $servers } }; Priority = 9 }
    )
}
