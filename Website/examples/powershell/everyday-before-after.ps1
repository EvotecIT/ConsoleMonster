Import-Module ConsoleMonster

# Invented data: log levels, an API reply and two inventories.
$levels = 'Info', 'Warning', 'Info', 'Error', 'Info'
$reply = '[{"Name":"api-01","Settings":{"Region":"west"},"Tags":["blue","ready"]},
{"Name":"api-02","Settings":{"Region":"north"},"Tags":[]}]'
$before = @(
    [pscustomobject] @{ Name = 'web01'; Port = 80 }
    [pscustomobject] @{ Name = 'sql01'; Port = 1433 }
)
$after = @(
    [pscustomobject] @{ Name = 'web01'; Port = 443 }
    [pscustomobject] @{ Name = 'dc01'; Port = 389 }
)

# PowerShell's own output
$reply | ConvertFrom-Json
$levels | Group-Object
Compare-Object $before $after -Property Name, Port
New-TimeSpan -Minutes 102 -Seconds 5

Enable-ConsoleFormatting

# The same commands now
$reply | ConvertFrom-Json
$levels | Group-Object
Compare-Object $before $after -Property Name, Port
New-TimeSpan -Minutes 102 -Seconds 5
