Import-Module ConsoleMonster

# Save a sample runbook to a temporary file and open it with a table of contents.
#region more
$runbook = @'
# Orders runbook

## Request path

```mermaid
flowchart LR
  web[Store] --> api[Orders API]
  api --> db[Orders DB]
```

## Before the rollout

- [x] Copy the previous release.
- [x] Drain the first node.
- [ ] Verify every health check.

| Node | Build | State |
| :--- | ----: | :---- |
| api-01 | 42 | Ready |
| api-02 | 41 | Draining |

## Health checks

```powershell
Get-Service -Name 'Orders*' | Select-Object Name, Status
```

> [!IMPORTANT]
> Keep the second node online until the first passes every check.

## Rollback

Restore the previous build and check the queue.
Return the healthy node to service.
'@
$file = New-TemporaryFile
#endregion
try {
    Set-Content -LiteralPath $file.FullName -Value $runbook -Encoding UTF8
    Show-Console -View Markdown -Path $file.FullName -TableOfContents
} finally {
    Remove-Item -LiteralPath $file.FullName
}
