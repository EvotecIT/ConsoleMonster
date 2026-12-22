<#
.SYNOPSIS
    Makes the commit a release is published from: versions, changelog section and rendered website.

.DESCRIPTION
    PowerForge tags the commit that is checked out when publishing starts, so everything that names the new version has
    to be committed first. From a clean checkout of the current default branch this script resolves the next version (the
    same lookup the publisher uses), writes it to the project files, manifest, template and module docs, moves the
    changelog's Unreleased entries into the version's section, renders the website and commits the result.

    It does not push, tag or publish. Push the commit, let its checks pass, then run
    Module/Build/Build-Module.ps1 -RunMode Publish from it.

.PARAMETER NoCommit
    Leave the changes in the working tree instead of committing them.

.PARAMETER Remote
    The Git remote the release is pushed to.

.PARAMETER Branch
    The default branch the release commit is based on.

.EXAMPLE
    ./Build/Prepare-Release.ps1
    git push origin HEAD:master
    ./Module/Build/Build-Module.ps1 -RunMode Publish
#>
[CmdletBinding()]
param(
    [switch] $NoCommit,
    [string] $Remote = 'origin',
    [string] $Branch = 'master'
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
Push-Location $repository
try {
    if (git status --porcelain) { throw 'The working tree has changes. A release is prepared from a clean checkout.' }
    git fetch --quiet $Remote $Branch
    if ($LASTEXITCODE -ne 0) { throw "Could not fetch $Remote/$Branch." }
    if ((git rev-parse HEAD) -ne (git rev-parse FETCH_HEAD)) { throw "Check out the current $Remote/$Branch first; the release commit goes on top of it." }

    & (Join-Path $PSScriptRoot 'Update-Changelog.ps1') -Check

    Import-Module PSPublishModule -Force -ErrorAction Stop
    $versions = Invoke-ProjectBuild -ConfigPath (Join-Path $PSScriptRoot 'project.build.json') -UpdateVersions -Build:$false -PublishNuget:$false -PublishGitHub:$false -NoInteractive
    if (-not $versions.Success) { throw "Updating the versions failed: $($versions.ErrorMessage)" }
    $version = (Import-PowerShellDataFile -LiteralPath 'Module/ConsoleMonster.psd1').ModuleVersion
    if ($version -ne $versions.Release.ResolvedVersion) { throw "The module manifest says $version but the release resolves to $($versions.Release.ResolvedVersion)." }

    & (Join-Path $PSScriptRoot 'Update-Changelog.ps1') -Version $version
    & (Join-Path $repository 'Website/build/Update-SiteCaptures.ps1') -RenderOnly

    if ($NoCommit) {
        Write-Host "ConsoleMonster $version is prepared in the working tree. Commit it before publishing."
        return
    }
    git add --all
    if ($LASTEXITCODE -ne 0) { throw 'Staging the release changes failed.' }
    git commit --quiet --message "chore(release): publish ConsoleMonster $version"
    if ($LASTEXITCODE -ne 0) { throw 'Committing the release failed.' }
    git show --stat --format='%h %s' HEAD
    Write-Host ''
    Write-Host "ConsoleMonster $version is committed. Next:"
    Write-Host "  git push $Remote HEAD:$Branch"
    Write-Host '  ./Module/Build/Build-Module.ps1 -RunMode Publish    # once the checks on that commit pass'
} finally {
    Pop-Location
}
