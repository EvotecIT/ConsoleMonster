Import-Module ConsoleMonster

# An SVG export carries the code it shows; Import-ConsoleCodeFrame reads it back.
$source = @'
function Get-Uptime {
    param([string] $ComputerName = $env:COMPUTERNAME)
    $os = Get-CimInstance -ClassName Win32_OperatingSystem -ComputerName $ComputerName
    (Get-Date) - $os.LastBootUpTime
}
'@
$path = Join-Path ([IO.Path]::GetTempPath()) 'uptime.svg'
$frame = Show-Console -View Code -Content $source -Language PowerShell -LineNumbers -AsWidget
$frame | Export-ConsoleFrame -Format Svg -Path $path
Import-ConsoleCodeFrame -Path $path | Format-List
Remove-Item -LiteralPath $path
