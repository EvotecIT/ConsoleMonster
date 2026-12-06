# Show nested data as a tree, with a status and a detail on any node.
Import-Module -Name ConsoleMonster

# Data: an invented site layout; Children holds the next level, as objects or plain strings.
$sites = @(
    [pscustomobject] @{ Label = 'Warsaw'; Status = 'Pass'; Detail = '2 servers'; Children = @(
            [pscustomobject] @{ Label = 'dc01'; Status = 'Pass'; Detail = 'domain controller' }
            [pscustomobject] @{ Label = 'fs01'; Status = 'Pass'; Detail = 'file server' }
        ) }
    [pscustomobject] @{ Label = 'Berlin'; Status = 'Warn'; Detail = '3 servers'; Children = @(
            [pscustomobject] @{ Label = 'dc02'; Status = 'Fail'; Detail = 'replication 3 h behind' }
            [pscustomobject] @{ Label = 'sql01'; Status = 'Warn'; Detail = 'disk at 81%' }
            [pscustomobject] @{ Label = 'web01'; Status = 'Pass'; Detail = 'web server' }
        ) }
    [pscustomobject] @{ Label = 'Lisbon'; Detail = 'planned'; Children = @('no servers yet') }
)

# Layout: the title is the root; each object's Label, Status, Detail and Children shape its branch.
$tree = New-ConsoleTree -Title '[bold]contoso.example[/]' -InputObject $sites

# Behaviour: print once.
$tree | Show-Console
