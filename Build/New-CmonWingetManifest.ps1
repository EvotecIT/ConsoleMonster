<#
.SYNOPSIS
Writes the winget manifests for a cmon release.
.DESCRIPTION
Reads the Windows zip files of one cmon release (cmon-<version>-win-x64.zip and cmon-<version>-win-arm64.zip),
hashes them and writes the three winget manifests that point at their release download addresses. Submit the folder
with `wingetcreate submit <folder>` after the release is published.
.EXAMPLE
./Build/New-CmonWingetManifest.ps1 -Version 3.2.1 -Folder ./files -Tag ConsoleMonster-v3.2.1 -OutputPath ./winget
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidatePattern('^\d+\.\d+\.\d+$')] [string] $Version,
    [Parameter(Mandatory)] [string] $Folder,
    [Parameter(Mandatory)] [string] $Tag,
    [Parameter(Mandatory)] [string] $OutputPath,
    [string] $Repository = 'EvotecIT/ConsoleMonster'
)

$ErrorActionPreference = 'Stop'
$identifier = 'EvotecIT.ConsoleMonster.Cmon'
$manifestVersion = '1.10.0'
$schema = "https://aka.ms/winget-manifest.{0}.$manifestVersion.schema.json"

$installers = foreach ($architecture in 'x64', 'arm64') {
    $name = "cmon-$Version-win-$architecture.zip"
    $file = Join-Path $Folder $name
    if (-not (Test-Path -LiteralPath $file)) { throw "Missing $file" }
    @"
- Architecture: $architecture
  InstallerUrl: https://github.com/$Repository/releases/download/$Tag/$name
  InstallerSha256: $((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash)
"@
}

$files = [ordered] @{
    "$identifier.yaml" = @"
# yaml-language-server: `$schema=$($schema -f 'version')
PackageIdentifier: $identifier
PackageVersion: $Version
DefaultLocale: en-US
ManifestType: version
ManifestVersion: $manifestVersion
"@
    "$identifier.installer.yaml" = @"
# yaml-language-server: `$schema=$($schema -f 'installer')
PackageIdentifier: $identifier
PackageVersion: $Version
InstallerType: zip
NestedInstallerType: portable
NestedInstallerFiles:
- RelativeFilePath: cmon.exe
  PortableCommandAlias: cmon
Commands:
- cmon
ReleaseDate: $((Get-Date).ToUniversalTime().ToString('yyyy-MM-dd'))
Installers:
$($installers -join "`n")
ManifestType: installer
ManifestVersion: $manifestVersion
"@
    "$identifier.locale.en-US.yaml" = @"
# yaml-language-server: `$schema=$($schema -f 'defaultLocale')
PackageIdentifier: $identifier
PackageVersion: $Version
PackageLocale: en-US
Publisher: Evotec
PublisherUrl: https://evotec.xyz/
PackageName: cmon
PackageUrl: https://consolemonster.dev/
License: MIT
LicenseUrl: https://github.com/$Repository/blob/master/LICENSE
ShortDescription: Manage files, read documents, edit text and monitor your system in the terminal.
Description: Run cmon to choose an application, cmon files for the two-panel file manager or cmon view to open a document. cmon draws the ConsoleMonster shell prompt in bash, zsh, fish, nushell and cmd (through Clink), with the same settings and prompt theme files as the ConsoleMonster PowerShell module.
Moniker: cmon
Tags:
- file-manager
- editor
- markdown
- viewer
- prompt
- shell
- terminal
- bash
- zsh
- fish
- nushell
- clink
ReleaseNotesUrl: https://github.com/$Repository/releases/tag/$Tag
ManifestType: defaultLocale
ManifestVersion: $manifestVersion
"@
}

$OutputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
$target = Join-Path $OutputPath "manifests/e/EvotecIT/ConsoleMonster/Cmon/$Version"
New-Item -ItemType Directory -Path $target -Force | Out-Null
foreach ($entry in $files.GetEnumerator()) {
    $text = $entry.Value.Replace("`r`n", "`n") + "`n"
    [System.IO.File]::WriteAllText((Join-Path $target $entry.Key), $text, [System.Text.UTF8Encoding]::new($false))
}
Get-ChildItem -LiteralPath $target | Select-Object -ExpandProperty FullName
