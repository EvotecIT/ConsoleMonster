# Show a summary of settings as aligned key and value pairs in a panel.
Import-Module -Name ConsoleMonster

# Layout: an ordered hashtable gives plain pairs; objects with a Status add a mark to their value.
$summary = New-ConsolePanel -Title 'Deployment' -Content {
    $keyValueOptions = @{
        InputObject = [ordered] @{
            Application = 'Orders API'
            Version = '4.2.1'
            Environment = 'staging'
            Region = 'westeurope'
        }
        Content = {
            [pscustomobject] @{ Key = 'Health check'; Value = 'passing'; Status = 'Pass' }
            [pscustomobject] @{ Key = 'Migration'; Value = 'waiting for approval'; Status = 'Warn' }
        }
    }
    New-ConsoleKeyValue @keyValueOptions
}

# Behaviour: print once.
$summary | Show-Console
