<#
.SYNOPSIS
Runs the file-based example apps against a package of this checkout, with dotnet run and as published executables.

.DESCRIPTION
The examples are copied outside the repository, so they build with the defaults any file gets: implicit usings, and
native AOT with trimming on publish, unless the file turns it off. The package is packed as version 999.0.0 into a feed of its own, and it is
installed into a cache of its own, so neither a published version nor the shared cache can stand in for it. A trim or
AOT warning fails the run, and so does output that loses a value in the native build.
#>
param(
    # Where the run creates its own folder, which it deletes at the end.
    [string] $WorkFolder = [IO.Path]::GetTempPath()
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$examples = Join-Path $root 'ConsoleMonster.Examples.FileBased'

# What each example must print, however it is built, as patterns. An example without an entry fails, so a new one is not
# forgotten. The rows under Busy are looked for between their headings, because the first table has the same names.
$expected = @{
    'dump.cs'   = 'All servers', 'web-02', 'Degraded', '(?s)Busy\n.*web-01.*sql-01.*Names\n', 'One server', 'eu-west', 'Checked'
    'stream.cs' = 'Checks', 'Certificate', 'Milliseconds', '1 failed'
    'reload.cs' = 'Checks', '5 of 5 checks finished'
}

function Assert-Output([string] $Name, [string] $How, [string[]] $Lines) {
    $text = $Lines -join "`n"
    Write-Host "--- $Name ($How)`n$text"
    if ($LASTEXITCODE -ne 0) { throw "$Name ($How) exited with code $LASTEXITCODE." }
    foreach ($part in $expected[$Name]) {
        if ($text -cnotmatch $part) { throw "$Name ($How) did not print '$part'." }
    }
}

$parent = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkFolder)
$WorkFolder = Join-Path $parent "cm-file-apps-$([Guid]::NewGuid().ToString('N'))"
$feed = Join-Path $WorkFolder 'feed'
$apps = Join-Path $WorkFolder 'apps'
$null = New-Item -ItemType Directory -Force -Path $feed, $apps
$saved = @{}
foreach ($name in 'NUGET_PACKAGES', 'CONSOLEMONSTER_COLOR', 'CONSOLEMONSTER_CULTURE', 'CONSOLEMONSTER_SNAPSHOT') { $saved[$name] = [Environment]::GetEnvironmentVariable($name) }
try {
    dotnet pack (Join-Path $root 'ConsoleMonster/ConsoleMonster.csproj') -c Release -p:PackageVersion=999.0.0 -o $feed | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Could not pack ConsoleMonster.' }

    @"
<configuration>
  <packageSources><clear /><add key="local" value="$([Security.SecurityElement]::Escape($feed))" /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="ConsoleMonster" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath (Join-Path $apps 'nuget.config') -Encoding utf8
    $env:NUGET_PACKAGES = Join-Path $WorkFolder 'packages'
    # CI logs are coloured by default, and a colour change inside a line would split the expected text.
    $env:CONSOLEMONSTER_COLOR = 'none'
    $env:CONSOLEMONSTER_CULTURE = 'en-US'
    $env:CONSOLEMONSTER_SNAPSHOT = '1'

    Push-Location $apps
    try {
        foreach ($example in Get-ChildItem -LiteralPath $examples -Filter *.cs | Sort-Object Name) {
            $name = $example.Name
            if (-not $expected.ContainsKey($name)) { throw "Add the text $name must print to this script." }
            Copy-Item -LiteralPath $example.FullName -Destination $apps
            Assert-Output $name 'dotnet run' @(dotnet run $name)

            $output = Join-Path $WorkFolder "published/$($example.BaseName)"
            $log = @(dotnet publish $name -o $output)
            $log | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "$name did not publish." }
            $warnings = @($log | Where-Object { $_ -match 'warning\s+IL\d+' })
            if ($warnings.Count -gt 0) { throw "$name published with $($warnings.Count) trim or AOT warnings." }
            $executable = Join-Path $output ($example.BaseName + $(if ($IsWindows) { '.exe' } else { '' }))
            Assert-Output $name 'published' @(& $executable)
        }
    } finally { Pop-Location }
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
    Remove-Item -LiteralPath $WorkFolder -Recurse -Force -ErrorAction SilentlyContinue
}
