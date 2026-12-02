Import-Module ConsoleMonster
Import-Module ./Contoso.Inventory
Enable-ConsoleFormatting

# 80 processes on one computer: its name moves into the header, and the table stops at 50 rows
Get-InventoryProcess -Count 80

# One wide record is a card: the fields that have a value, and a count of the empty ones
Get-InventoryTemplate

# Computers that never logged on say so, instead of a date in year 1
Get-InventoryComputer
