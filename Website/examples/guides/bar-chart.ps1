# Draw a bar per value, coloured where it crosses a warning or critical threshold.
Import-Module -Name ConsoleMonster

# Data: invented disk use per server, in percent of capacity.
$disks = @(
    [pscustomobject] @{ Server = 'fs01'; Used = 62 }
    [pscustomobject] @{ Server = 'fs02'; Used = 81 }
    [pscustomobject] @{ Server = 'sql01'; Used = 93 }
    [pscustomobject] @{ Server = 'web01'; Used = 40 }
    [pscustomobject] @{ Server = 'web02'; Used = 57 }
)

# Layout: Property picks the value, Label the name; Maximum makes each bar a share of 100.
$chartOptions = @{
    Property = 'Used'
    Label = 'Server'
    Unit = '%'
    Maximum = 100
    Warning = 80
    Critical = 90
}
$chart = $disks | New-ConsoleChart @chartOptions

# Behaviour: print once.
$chart | Show-Console
