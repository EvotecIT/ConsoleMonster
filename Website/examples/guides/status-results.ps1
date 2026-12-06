# Show check results as status lines: a symbol and colour per result, the name, then a detail.
Import-Module -Name ConsoleMonster

# Data: invented nightly checks; nothing is queried or changed.
$checks = @(
    [pscustomobject] @{ Name = 'Backups completed'; Result = 'Pass'; Note = '02:10 · 41 GB' }
    [pscustomobject] @{ Name = 'Certificates'; Result = 'Pass'; Note = 'next expiry in 64 days' }
    [pscustomobject] @{ Name = 'Disk space'; Result = 'Warn'; Note = 'sql01 at 81%' }
    [pscustomobject] @{ Name = 'Replication'; Result = 'Fail'; Note = 'dc02 last synced 3 h ago' }
    [pscustomobject] @{ Name = 'Patch window'; Result = 'Skip'; Note = 'not scheduled tonight' }
)

# Layout: one line per check. Label, Status and Detail are the properties the list reads.
$list = $checks | ForEach-Object {
    [pscustomobject] @{ Label = $_.Name; Status = $_.Result; Detail = $_.Note }
} | New-ConsoleStatusList

# Behaviour: print once.
$list | Show-Console
