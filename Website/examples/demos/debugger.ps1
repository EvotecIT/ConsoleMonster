Import-Module ConsoleMonster

# Save a small script with a bug, then stop where it adds up the order.
#region more
$script = @'
$order = @(
    [pscustomobject]@{ Item = 'Mouse'; Price = 80; Count = 2 }
    [pscustomobject]@{ Item = 'Cable'; Price = 5; Count = 3 }
)

function Get-OrderTotal($Lines) {
    $total = 0
    foreach ($line in $Lines) {
        $total = $line.Price * $line.Count
    }
    $total
}

"Order total: $(Get-OrderTotal $order)"
'@
$folder = Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName())
$null = New-Item -ItemType Directory -Path $folder
$file = Join-Path $folder 'order.ps1'
#endregion
try {
    Set-Content -LiteralPath $file -Value $script -Encoding UTF8
    Invoke-ConsoleDebugger $file -Breakpoint 9 -NoInitialStop
} finally {
    Remove-Item -LiteralPath $folder -Recurse
}
