<#
.SYNOPSIS
    Moves the changelog's Unreleased entries into a dated section for a release.

.DESCRIPTION
    Build/Prepare-Release.ps1 calls this before a version is published, so the tagged commit carries the changelog section
    for that version and the Unreleased section starts empty again. With -Check it only verifies that there is something
    to release or, with -Version, that the version already has its section (the check before publishing).

.PARAMETER Version
    The released version. Defaults to ModuleVersion in Module/ConsoleMonster.psd1, which the release preparation updates.

.PARAMETER Date
    The release date (yyyy-MM-dd). Defaults to today in UTC.

.PARAMETER Check
    Verify only. Without -Version: fails when Unreleased has no entries. With -Version: fails when that version has no section.

.PARAMETER Path
    The changelog. Defaults to CHANGELOG.MD at the repository root.

.EXAMPLE
    ./Build/Update-Changelog.ps1 -Check
    ./Build/Update-Changelog.ps1 -Version 3.0.4
#>
[CmdletBinding()]
param(
    [string] $Version,
    [string] $Date = [DateTime]::UtcNow.ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture),
    [switch] $Check,
    [string] $Path = (Join-Path (Split-Path -Parent $PSScriptRoot) 'CHANGELOG.MD')
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
$checkSection = $Check -and $PSBoundParameters.ContainsKey('Version')
if (-not $Version) {
    $Version = (Import-PowerShellDataFile -LiteralPath (Join-Path $repository 'Module/ConsoleMonster.psd1')).ModuleVersion
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "'$Version' is not a release version (x.y.z)." }
if ($Date -notmatch '^\d{4}-\d{2}-\d{2}$') { throw "'$Date' is not a date in yyyy-MM-dd form." }

$text = [IO.File]::ReadAllText($Path).Replace("`r`n", "`n")
$lines = [Collections.Generic.List[string]]::new()
foreach ($line in $text.Split("`n")) { $lines.Add($line) }

$unreleased = $lines.IndexOf('### Unreleased')
if ($unreleased -lt 0) { throw "$Path has no '### Unreleased' section." }
$next = $lines.Count
for ($i = $unreleased + 1; $i -lt $lines.Count; $i++) {
    if ($lines[$i].StartsWith('### ')) { $next = $i; break }
}
$versionPattern = '^### ' + [regex]::Escape($Version) + '(\s|$)'
$existing = @($lines | Where-Object { $_ -match $versionPattern }).Count -gt 0
$body = @($lines.GetRange($unreleased + 1, $next - $unreleased - 1))
$entries = @($body | Where-Object { $_ -match '^\s*([-*]|\|)\s' }).Count

if ($checkSection) {
    if (-not $existing) { throw "CHANGELOG.MD has no section for $Version. Run Build/Prepare-Release.ps1, or Build/Update-Changelog.ps1 -Version $Version for the changelog alone." }
    Write-Host "CHANGELOG.MD has a section for $Version."
    return
}
if ($Check) {
    if ($entries -eq 0) { throw 'CHANGELOG.MD has no Unreleased entries, so this release would ship without notes. Add them first.' }
    Write-Host "CHANGELOG.MD has $entries Unreleased entries to release."
    return
}
if ($existing) {
    if ($entries -gt 0) { throw "CHANGELOG.MD already has a section for $Version while Unreleased still has entries; merge them by hand." }
    Write-Host "CHANGELOG.MD already has a section for $Version."
    return
}
if ($entries -eq 0) { throw 'CHANGELOG.MD has no Unreleased entries to move into the release section.' }

# Trim the blank lines around the moved entries, then put an empty Unreleased section above the new release.
while ($body.Count -gt 0 -and [string]::IsNullOrWhiteSpace($body[0])) { $body = @($body | Select-Object -Skip 1) }
while ($body.Count -gt 0 -and [string]::IsNullOrWhiteSpace($body[-1])) { $body = @($body | Select-Object -SkipLast 1) }
$section = [Collections.Generic.List[string]]::new()
$section.Add('### Unreleased')
$section.Add('')
$section.Add("### $Version - $Date")
$section.Add('')
foreach ($line in $body) { $section.Add($line) }
$section.Add('')
$lines.RemoveRange($unreleased, $next - $unreleased)
$lines.InsertRange($unreleased, $section)
[IO.File]::WriteAllText($Path, ($lines -join "`n"), [Text.UTF8Encoding]::new($false))
Write-Host "CHANGELOG.MD: moved $entries Unreleased entries into $Version ($Date)."
