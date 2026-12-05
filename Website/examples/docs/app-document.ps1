Import-Module ConsoleMonster

$runbook = @'
# Service health
Check the dashboard before restarting a node.

## Recovery
Drain traffic before restarting.

## Verification
Wait for three consecutive healthy checks.
'@

Show-ConsoleApp -Content {
    New-ConsoleDocumentViewer -Key Runbook -Label 'On-call runbook' -Markdown $runbook -Height 12
    New-ConsoleButton -Key Refresh -Label 'Refresh status'
}
