# Trusted summary scripts: the facts line under a built-in view on the console. Each gets the objects shown together and
# returns facts (a string, or a hashtable with Value, Label, Caption, Presenter, Role and NewLine). Small results return nothing.
# Language features only, no commands: a user's function of the same name never runs, and large listings stay fast.

# Get-ChildItem: folders, files, the size of the files and the largest one.
@{
    TypeName = @('System.IO.FileInfo', 'System.IO.DirectoryInfo')
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        $folders = 0; $files = 0; [long] $bytes = 0; $largest = $null
        foreach ($item in $items) {
            $value = $item.PSObject.BaseObject
            if ($value -is [System.IO.DirectoryInfo]) { $folders++; continue }
            $files++
            if (($value.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) { continue }
            $bytes += $value.Length
            if ($null -eq $largest -or $value.Length -gt $largest.Length) { $largest = $value }
        }
        if ($folders) { @{ Value = $folders; Label = $(if ($folders -eq 1) { 'folder' } else { 'folders' }) } }
        if ($files) {
            @{ Value = $files; Label = $(if ($files -eq 1) { 'file' } else { 'files' }) }
            @{ Value = $bytes; Presenter = 'Bytes' }
            if ($files -gt 1 -and $largest) { @{ Caption = 'largest'; Value = $largest.Name } }
        }
    }
}

# Get-Process: how many, their memory together and the ones using the most memory and processor time.
@{
    TypeName = 'System.Diagnostics.Process'
    Summary = {
        param($items)
        if ($items.Count -lt 5) { return }
        [long] $memory = 0; $top = $null; $busiest = $null; [double] $cpu = 0
        # Through the wrapper, so deserialized processes (remoting, jobs) sum up the same way.
        foreach ($item in $items) {
            $memory += $item.WorkingSet64
            if ($null -eq $top -or $item.WorkingSet64 -gt $top.WorkingSet64) { $top = $item }
            # CPU is empty for processes this session may not read.
            if ($null -ne $item.CPU -and $item.CPU -gt $cpu) { $cpu = $item.CPU; $busiest = $item }
        }
        @{ Value = $items.Count; Label = 'processes' }
        @{ Value = $memory; Presenter = 'Bytes'; Label = 'memory' }
        if ($top) { @{ Caption = 'most memory'; Value = $top.ProcessName } }
        if ($busiest) { @{ Caption = 'most CPU'; Value = $busiest.ProcessName } }
    }
}

# Get-Service: running and stopped, and automatic services that are not running (the usual thing to look for).
@{
    TypeName = 'System.ServiceProcess.ServiceController'
    Summary = {
        param($items)
        if ($items.Count -lt 5) { return }
        $running = 0; $stopped = 0; $other = 0; $automatic = [Collections.Generic.List[string]]::new()
        foreach ($item in $items) {
            $status = [string] $item.Status
            if ($status -eq 'Running') { $running++ } elseif ($status -eq 'Stopped') { $stopped++ } else { $other++ }
            if ($status -ne 'Running' -and [string] $item.StartType -eq 'Automatic') { $automatic.Add([string] $item.Name) }
        }
        if ($running) { @{ Value = $running; Label = 'running'; Role = 'Pass' } }
        if ($stopped) { @{ Value = $stopped; Label = 'stopped' } }
        if ($other) { @{ Value = $other; Label = 'starting or stopping' } }
        if ($automatic.Count) { @{ Value = $automatic.Count; Label = 'automatic not running'; Role = 'Warn' } }
        # A few are named, so the one to look at needs no second search.
        if ($automatic.Count -and $automatic.Count -le 3) { @{ Value = $automatic -join ', ' } }
    }
}

# Get-WinEvent and Get-EventLog: events by level, the time they cover and when they happened.
@{
    TypeName = @('System.Diagnostics.Eventing.Reader.EventLogRecord', 'System.Diagnostics.EventLogEntry')
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        $levels = [ordered]@{}
        $first = $null; $last = $null
        # Get-EventLog entries have an entry type and TimeGenerated instead of a level name and TimeCreated.
        $isEntry = { param($item) $null -ne $item.PSObject.Properties['EntryType'] }
        $timeOf = { param($item) if (& $isEntry $item) { $item.TimeGenerated } else { $item.TimeCreated } }
        foreach ($item in $items) {
            $level = if (& $isEntry $item) {
                switch ([string] $item.EntryType) { 'SuccessAudit' { 'Audit success' } 'FailureAudit' { 'Audit failure' } { $_ -in '0', '' } { 'Information' } default { $_ } }
            } else { [string] $item.LevelDisplayName }
            if (-not $level) { $level = 'Information' }
            if ($levels.Contains($level)) { $levels[$level]++ } else { $levels[$level] = 1 }
            $time = & $timeOf $item
            if ($time) {
                if ($null -eq $first -or $time -lt $first) { $first = $time }
                if ($null -eq $last -or $time -gt $last) { $last = $time }
            }
        }
        foreach ($name in 'Critical', 'Error', 'Warning', 'Information', 'Verbose') {
            if ($levels.Contains($name)) {
                $count = $levels[$name]
                $role = switch ($name) { 'Critical' { 'Fail' } 'Error' { 'Fail' } 'Warning' { 'Warn' } default { $null } }
                $label = switch ($name) {
                    'Critical' { 'critical' }
                    'Error' { if ($count -eq 1) { 'error' } else { 'errors' } }
                    'Warning' { if ($count -eq 1) { 'warning' } else { 'warnings' } }
                    'Information' { 'information' }
                    default { 'verbose' }
                }
                @{ Value = $count; Label = $label; Role = $role }
                $levels.Remove($name)
            }
        }
        foreach ($name in @($levels.Keys)) { @{ Value = $levels[$name]; Label = $name.ToLowerInvariant() } }
        if ($first -and $last -and $last -gt $first) {
            $span = $last - $first
            @{ Caption = 'over'; Value = $span; Presenter = 'Duration' }
            # Events per slot across the time they cover, oldest on the left.
            $slots = [Math]::Min(24, [Math]::Max(2, $items.Count))
            $counts = [double[]]::new($slots)
            foreach ($item in $items) {
                $time = & $timeOf $item
                if ($time) {
                    $slot = [int][Math]::Floor(($time - $first).Ticks / ($span.Ticks / $slots))
                    $counts[[Math]::Min($slots - 1, $slot)]++
                }
            }
            @{ Value = $counts; Presenter = 'Sparkline' }
        }
    }
}

# Test-Connection: per destination, the replies, any loss and the latency with its shape.
@{
    TypeName = 'Microsoft.PowerShell.Commands.TestConnectionCommand+PingStatus'
    Summary = {
        param($items)
        if ($items.Count -lt 2) { return }
        $destinations = [ordered]@{}
        foreach ($item in $items) {
            $name = [string] $item.Destination
            if (-not $destinations.Contains($name)) { $destinations[$name] = [System.Collections.Generic.List[object]]::new() }
            $destinations[$name].Add($item)
        }
        foreach ($name in $destinations.Keys) {
            $pings = $destinations[$name]
            $latencies = [System.Collections.Generic.List[double]]::new()
            foreach ($ping in $pings) { if ([string] $ping.Status -eq 'Success') { $latencies.Add([double] $ping.Latency) } }
            # Each destination on its own line when there are several.
            @{ Caption = $(if ($destinations.Count -gt 1) { $name }); NewLine = $destinations.Count -gt 1
                Value = "$($latencies.Count)/$($pings.Count)"; Label = 'replies'; Role = $(if ($latencies.Count -eq 0) { 'Fail' } elseif ($latencies.Count -lt $pings.Count) { 'Warn' } else { 'Pass' }) }
            if ($latencies.Count) {
                $min = $latencies[0]; $max = $latencies[0]; $sum = 0
                foreach ($latency in $latencies) { $sum += $latency; if ($latency -lt $min) { $min = $latency }; if ($latency -gt $max) { $max = $latency } }
                @{ Caption = 'min'; Value = $min; Label = 'ms' }
                @{ Caption = 'avg'; Value = [Math]::Round($sum / $latencies.Count, 1); Label = 'ms' }
                @{ Caption = 'max'; Value = $max; Label = 'ms' }
                if ($latencies.Count -gt 2) { @{ Value = $latencies.ToArray(); Presenter = 'Sparkline' } }
            }
        }
    }
}

# Get-History: how many commands, how many failed, the time they took and the slowest.
@{
    TypeName = 'Microsoft.PowerShell.Commands.HistoryInfo'
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        $failed = 0; $total = [TimeSpan]::Zero; $slowest = $null; $slowestTime = [TimeSpan]::Zero
        foreach ($item in $items) {
            if ([string] $item.ExecutionStatus -eq 'Failed') { $failed++ }
            $time = $item.EndExecutionTime - $item.StartExecutionTime
            $total += $time
            if ($time -gt $slowestTime) { $slowestTime = $time; $slowest = $item }
        }
        @{ Value = $items.Count; Label = 'commands' }
        if ($failed) { @{ Value = $failed; Label = 'failed'; Role = 'Fail' } }
        @{ Caption = 'took'; Value = $total; Presenter = 'Duration' }
        if ($slowest) { @{ Caption = 'slowest'; Value = $slowestTime; Presenter = 'Duration'; Label = "(#$($slowest.Id))" } }
    }
}

# Certificates: how many, and how many have expired or expire within 30 days (the same rule and clock as the Status column).
@{
    TypeName = 'System.Security.Cryptography.X509Certificates.X509Certificate2'
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        $now = [datetime]::Now; $expired = 0; $expiring = 0
        $pinned = [datetimeoffset]::MinValue
        if ([datetimeoffset]::TryParse([string] $env:CONSOLEMONSTER_NOW, [cultureinfo]::InvariantCulture,
            [Globalization.DateTimeStyles]::AssumeUniversal, [ref] $pinned)) { $now = $pinned.LocalDateTime }
        foreach ($item in $items) {
            if ($item.NotAfter -lt $now) { $expired++ } elseif ($item.NotAfter -lt $now.AddDays(30)) { $expiring++ }
        }
        @{ Value = $items.Count; Label = 'certificates' }
        if ($expired) { @{ Value = $expired; Label = 'expired'; Role = 'Fail' } }
        if ($expiring) { @{ Value = $expiring; Label = 'expiring within 30 days'; Role = 'Warn' } }
    }
}

# Select-String: how many matches in how many files.
@{
    TypeName = 'Microsoft.PowerShell.Commands.MatchInfo'
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        $files = [System.Collections.Generic.HashSet[string]]::new()
        foreach ($item in $items) { [void] $files.Add([string] $item.Path) }
        @{ Value = $items.Count; Label = 'matches' }
        if ($files.Count -gt 1) { @{ Caption = 'in'; Value = $files.Count; Label = 'files' } }
    }
}

# Get-Job: jobs by state.
@{
    TypeName = 'System.Management.Automation.Job'
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        $states = [ordered]@{}
        foreach ($item in $items) {
            $state = [string] $item.State
            if ($states.Contains($state)) { $states[$state]++ } else { $states[$state] = 1 }
        }
        foreach ($state in $states.Keys) {
            $role = switch ($state) { 'Completed' { 'Pass' } 'Failed' { 'Fail' } { $_ -in 'Stopped', 'Blocked', 'Suspended', 'Disconnected' } { 'Warn' } default { $null } }
            @{ Value = $states[$state]; Label = $state.ToLowerInvariant(); Role = $role }
        }
    }
}

@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#ROOT/Microsoft/Windows/Storage/MSFT_Volume'
        'Microsoft.Management.Infrastructure.CimInstance#MSFT_Volume'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        [decimal] $size = 0
        [decimal] $free = 0
        $unhealthy = 0
        foreach ($item in $items) {
            $size += $item.Size
            $free += $item.SizeRemaining
            if ([string] $item.HealthStatus -ne 'Healthy') { $unhealthy++ }
        }
        @{ Value = $items.Count; Label = 'volumes' }
        @{ Value = $size; Presenter = 'Bytes'; Label = 'total' }
        @{ Value = $free; Presenter = 'Bytes'; Label = 'free' }
        if ($unhealthy) { @{ Value = $unhealthy; Label = 'not healthy'; Role = 'Warn' } }
    }
}
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#ROOT/Microsoft/Windows/Storage/MSFT_Disk'
        'Microsoft.Management.Infrastructure.CimInstance#MSFT_Disk'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 2) { return }
        [decimal] $size = 0
        $check = 0
        foreach ($item in $items) {
            $size += $item.Size
            if (($item.OperationalStatus -join ', ') -ne 'Online' -or [string] $item.HealthStatus -ne 'Healthy') { $check++ }
        }
        @{ Value = $items.Count; Label = 'disks' }
        @{ Value = $size; Presenter = 'Bytes'; Label = 'total' }
        if ($check) { @{ Value = $check; Label = $(if ($check -eq 1) { 'needs attention' } else { 'need attention' }); Role = 'Warn' } }
    }
}
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#ROOT/StandardCimv2/MSFT_NetTCPConnection'
        'Microsoft.Management.Infrastructure.CimInstance#MSFT_NetTCPConnection'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 5) { return }
        $states = [ordered] @{}
        $listeners = [Collections.Generic.HashSet[uint16]]::new()
        foreach ($item in $items) {
            $state = [string] $item.State
            if (!$state) { $state = 'Unknown' }
            $states[$state]++
            if ($state -eq 'Listen') { $null = $listeners.Add($item.LocalPort) }
        }
        @{ Value = $items.Count; Label = 'connections' }
        foreach ($state in $states.Keys) {
            $label = switch ($state) {
                'Listen' { 'listening' }
                'TimeWait' { 'time-wait' }
                'CloseWait' { 'close-wait' }
                default { $state.ToLowerInvariant() }
            }
            @{ Value = $states[$state]; Label = $label }
        }
        if ($listeners.Count) { @{ Value = $listeners.Count; Label = $(if ($listeners.Count -eq 1) { 'listening port' } else { 'listening ports' }) } }
    }
}
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#Root/Microsoft/Windows/TaskScheduler/MSFT_ScheduledTask'
        'Microsoft.Management.Infrastructure.CimInstance#MSFT_ScheduledTask'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 5) { return }
        $states = [ordered] @{}
        foreach ($item in $items) {
            $state = [string] $item.State
            if (!$state) { $state = 'Unknown' }
            $states[$state]++
        }
        @{ Value = $items.Count; Label = 'tasks' }
        foreach ($state in $states.Keys) { @{ Value = $states[$state]; Label = $state.ToLowerInvariant() } }
    }
}
@{
    TypeName = 'Microsoft.PowerShell.Commands.LocalUser'
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        $enabled = 0
        $never = 0
        foreach ($item in $items) {
            if ($item.Enabled) { $enabled++ }
            if (!$item.LastLogon) { $never++ }
        }
        @{ Value = $enabled; Label = 'enabled' }
        @{ Value = ($items.Count - $enabled); Label = 'disabled' }
        @{ Value = $never; Label = 'never logged on' }
    }
}
@{
    TypeName = @(
        'Microsoft.PowerShell.PSResourceGet.UtilClasses.PSResourceInfo'
        'Microsoft.PowerShell.Commands.PSRepositoryItemInfo'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 5) { return }
        $repositories = [ordered] @{}
        foreach ($item in $items) {
            $repository = [string] $item.Repository
            if (!$repository) { $repository = 'unknown repository' }
            $repositories[$repository]++
        }
        @{ Value = $items.Count; Label = 'modules' }
        foreach ($repository in $repositories.Keys) { @{ Value = $repositories[$repository]; Label = $repository } }
    }
}
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_LogicalDisk'
        'Microsoft.Management.Infrastructure.CimInstance#Win32_LogicalDisk'
        'System.Management.ManagementObject#root\cimv2\Win32_LogicalDisk'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        [decimal] $size = 0
        [decimal] $free = 0
        $full = 0
        foreach ($item in $items) {
            $size += $item.Size
            $free += $item.FreeSpace
            if ($item.Size -gt 0 -and $null -ne $item.FreeSpace -and $item.FreeSpace -lt $item.Size * 0.1) { $full++ }
        }
        @{ Value = $items.Count; Label = 'drives' }
        @{ Value = $size; Presenter = 'Bytes'; Label = 'total' }
        @{ Value = $free; Presenter = 'Bytes'; Label = 'free' }
        if ($full) { @{ Value = $full; Label = 'over 90% full'; Role = 'Warn' } }
    }
}
@{
    TypeName = @(
        'System.Management.ManagementObject#root\cimv2\Win32_QuickFixEngineering'
        'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_QuickFixEngineering'
        'Microsoft.Management.Infrastructure.CimInstance#Win32_QuickFixEngineering'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        $security = 0
        $latest = $null
        foreach ($item in $items) {
            if ([string] $item.Description -eq 'Security Update') { $security++ }
            if ($item.InstalledOn -is [datetime] -and ($null -eq $latest -or $item.InstalledOn -gt $latest)) { $latest = $item.InstalledOn }
        }
        @{ Value = $items.Count; Label = 'updates' }
        if ($security) { @{ Value = $security; Label = 'security' } }
        if ($latest) { @{ Caption = 'latest'; Value = $latest; Presenter = 'DateRelative' } }
    }
}
@{
    TypeName = @(
        'Microsoft.Dism.Commands.BasicFeatureObject'
        'Microsoft.Dism.Commands.AdvancedFeatureObject'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        $enabled = 0
        $pending = 0
        foreach ($item in $items) {
            $state = [string] $item.State
            if ($state -eq 'Enabled') { $enabled++ } elseif ($state -like '*Pending') { $pending++ }
        }
        @{ Value = $enabled; Label = 'enabled' }
        @{ Value = ($items.Count - $enabled - $pending); Label = 'disabled' }
        if ($pending) { @{ Value = $pending; Label = 'pending restart'; Role = 'Warn' } }
    }
}
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#root/standardcimv2/MSFT_NetFirewallRule'
        'Microsoft.Management.Infrastructure.CimInstance#MSFT_NetFirewallRule'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 5) { return }
        $enabled = 0
        $inbound = 0
        $block = 0
        foreach ($item in $items) {
            if ([string] $item.Enabled -eq 'True') { $enabled++ }
            if ([string] $item.Direction -eq 'Inbound') { $inbound++ }
            if ([string] $item.Action -eq 'Block') { $block++ }
        }
        @{ Value = $items.Count; Label = 'rules' }
        @{ Value = $enabled; Label = 'enabled' }
        @{ Value = $inbound; Label = 'inbound' }
        @{ Value = ($items.Count - $inbound); Label = 'outbound' }
        if ($block) { @{ Value = $block; Label = 'block' } }
    }
}
# Get-CimInstance Win32_Service: running and stopped, automatic services not running and services stopped with an error.
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_Service'
        'Microsoft.Management.Infrastructure.CimInstance#Win32_Service'
        'System.Management.ManagementObject#root\cimv2\Win32_Service'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 5) { return }
        $running = 0; $stopped = 0; $other = 0; $automatic = 0; $failed = 0
        foreach ($item in $items) {
            $state = [string] $item.State
            if ($state -eq 'Running') { $running++ } elseif ($state -eq 'Stopped') { $stopped++ } else { $other++ }
            if ($state -ne 'Running' -and [string] $item.StartMode -eq 'Auto') { $automatic++ }
            $code = [int] $item.ExitCode
            if ($code -eq 1066) { $code = [int] $item.ServiceSpecificExitCode }
            if ($state -eq 'Stopped' -and $code -ne 0 -and $code -ne 1077) { $failed++ }
        }
        if ($running) { @{ Value = $running; Label = 'running'; Role = 'Pass' } }
        if ($stopped) { @{ Value = $stopped; Label = 'stopped' } }
        if ($other) { @{ Value = $other; Label = 'starting or stopping' } }
        if ($automatic) { @{ Value = $automatic; Label = 'automatic not running'; Role = 'Warn' } }
        if ($failed) { @{ Value = $failed; Label = 'stopped with an error'; Role = 'Fail' } }
    }
}
# Get-CimInstance Win32_Process: how many, their memory together and the one using the most.
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#root/cimv2/Win32_Process'
        'Microsoft.Management.Infrastructure.CimInstance#Win32_Process'
        'System.Management.ManagementObject#root\cimv2\Win32_Process'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 5) { return }
        [decimal] $memory = 0; $top = $null
        foreach ($item in $items) {
            $memory += $item.WorkingSetSize
            if ($null -eq $top -or $item.WorkingSetSize -gt $top.WorkingSetSize) { $top = $item }
        }
        @{ Value = $items.Count; Label = 'processes' }
        @{ Value = $memory; Presenter = 'Bytes'; Label = 'memory' }
        if ($top) { @{ Caption = 'most memory'; Value = $top.Name } }
    }
}
# Get-ScheduledTaskInfo: tasks whose last run failed, missed runs, tasks that never ran and the next task to run.
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#Root/Microsoft/Windows/TaskScheduler/MSFT_TaskDynamicInfo'
        'Microsoft.Management.Infrastructure.CimInstance#MSFT_TaskDynamicInfo'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        $failed = 0; $never = 0; $missed = 0; $next = $null
        # The codes the Result column names; any other code is a failure.
        $known = 0, 267008, 267009, 267010, 267011, 267012, 267014, 267045, 2147750687, 2147946720, 3221225786
        foreach ($item in $items) {
            $time = $item.LastRunTime
            if (-not ($time -is [datetime] -and $time.Year -ge 2000)) { $never++ } elseif ($known -notcontains [uint32] $item.LastTaskResult) { $failed++ }
            if ($item.NumberOfMissedRuns -gt 0) { $missed++ }
            if ($item.NextRunTime -is [datetime] -and ($null -eq $next -or $item.NextRunTime -lt $next.NextRunTime)) { $next = $item }
        }
        @{ Value = $items.Count; Label = 'tasks' }
        if ($failed) { @{ Value = $failed; Label = 'failed last run'; Role = 'Fail' } }
        if ($missed) { @{ Value = $missed; Label = 'missed runs'; Role = 'Warn' } }
        if ($never) { @{ Value = $never; Label = 'never run' } }
        if ($next) {
            # Long generated names (a user's SID, a product GUID) are cut in the middle so the line stays short.
            $name = [string] $next.TaskName
            if ($name.Length -gt 40) { $name = $name.Substring(0, 19) + '…' + $name.Substring($name.Length - 20) }
            @{ Caption = 'next'; Value = $name }
            @{ Value = $next.NextRunTime; Presenter = 'DateRelative' }
        }
    }
}
# Get-LocalGroupMember: members by where they come from, and how many Windows cannot resolve.
@{
    TypeName = 'Microsoft.PowerShell.Commands.LocalPrincipal'
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        $sources = [ordered] @{}
        $unresolved = 0
        foreach ($item in $items) {
            $source = switch ([string] $item.PrincipalSource) { 'ActiveDirectory' { 'Active Directory' } 'AzureAD' { 'Azure AD' } 'MicrosoftAccount' { 'Microsoft account' } 'Local' { 'local' } '' { 'unknown' } default { $_ } }
            $sources[$source]++
            if ([string] $item.Name -match '^S-1-\d+(-\d+)+$') { $unresolved++ }
        }
        @{ Value = $items.Count; Label = 'members' }
        foreach ($source in $sources.Keys) { @{ Value = $sources[$source]; Label = $source } }
        if ($unresolved) { @{ Value = $unresolved; Label = 'unresolved'; Role = 'Warn' } }
    }
}
# Get-NetRoute: how many routes and where the default routes go.
@{
    TypeName = @(
        'Microsoft.Management.Infrastructure.CimInstance#ROOT/StandardCimv2/MSFT_NetRoute'
        'Microsoft.Management.Infrastructure.CimInstance#MSFT_NetRoute'
    )
    Summary = {
        param($items)
        if ($items.Count -lt 3) { return }
        $defaults = [Collections.Generic.List[string]]::new()
        foreach ($item in $items) {
            $prefix = [string] $item.DestinationPrefix
            $hop = [string] $item.NextHop
            if (($prefix -eq '0.0.0.0/0' -or $prefix -eq '::/0') -and $hop -and $hop -ne '0.0.0.0' -and $hop -ne '::') {
                $text = $hop + ' (' + $item.InterfaceAlias + ')'
                if (-not $defaults.Contains($text)) { $defaults.Add($text) }
            }
        }
        @{ Value = $items.Count; Label = 'routes' }
        if ($defaults.Count) { @{ Caption = 'default via'; Value = $defaults -join ', ' } }
    }
}

# Get-ChildItem on the registry: the keys, their values and subkeys together.
@{
    TypeName = 'Microsoft.Win32.RegistryKey'
    Summary = {
        param($items)
        if ($items.Count -lt 2) { return }
        [long] $values = 0; [long] $subkeys = 0
        foreach ($item in $items) {
            $values += $item.ValueCount
            $subkeys += $item.SubKeyCount
        }
        @{ Value = $items.Count; Label = 'keys' }
        @{ Value = $values; Label = $(if ($values -eq 1) { 'value' } else { 'values' }) }
        @{ Value = $subkeys; Label = $(if ($subkeys -eq 1) { 'subkey' } else { 'subkeys' }) }
    }
}
