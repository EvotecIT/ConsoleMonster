Import-Module ConsoleMonster

# Invented data, returned by a command that takes a while.
function Get-ServerHealth {
    [pscustomobject] @{ Name = 'web01'; CPU = 34; Disk = 61; Status = 'OK' }
    [pscustomobject] @{ Name = 'web02'; CPU = 92; Disk = 58; Status = 'Busy' }
    [pscustomobject] @{ Name = 'sql01'; CPU = 71; Disk = 94; Status = 'Disk' }
    [pscustomobject] @{ Name = 'app01'; CPU = 88; Disk = 47; Status = 'Busy' }
    [pscustomobject] @{ Name = 'dc01'; CPU = 12; Disk = 40; Status = 'OK' }
}

Enable-ConsoleFormatting

# Run it and forget to keep the result
Get-ServerHealth

# The objects are still there
Get-ConsoleLastOutput | Where-Object Status -ne 'OK' | Sort-Object CPU -Descending
