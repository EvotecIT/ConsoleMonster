<#
.SYNOPSIS
    Checks that the checked-out commit is the prepared release commit, before anything is published from it.

.DESCRIPTION
    PowerForge tags the commit it builds from. This stops a publish whose commit does not carry its own version: the
    working tree must be clean, the commit must be on the remote default branch, the version must not be tagged on
    another commit, the changelog and the rendered website must name it, and the publisher must resolve the same version.
    Build/Prepare-Release.ps1 makes such a commit.

.PARAMETER Resume
    Continue a release that already published some packages. The publisher's version lookup then no longer returns this
    version, so that one check is skipped.

.PARAMETER Remote
    The Git remote the release is pushed to.

.PARAMETER Branch
    The default branch that must contain the release commit.

.EXAMPLE
    ./Build/Test-ReleaseCommit.ps1
#>
[CmdletBinding()]
param(
    [switch] $Resume,
    [string] $Remote = 'origin',
    [string] $Branch = 'master'
)

$ErrorActionPreference = 'Stop'
$prepare = 'Run Build/Prepare-Release.ps1 and push its commit first.'
$repository = Split-Path -Parent $PSScriptRoot
Push-Location $repository
try {
    $version = (Import-PowerShellDataFile -LiteralPath 'Module/ConsoleMonster.psd1').ModuleVersion
    $head = git rev-parse HEAD
    if (git status --porcelain) { throw 'The working tree has changes that the release tag would not contain. Commit or discard them first.' }

    git fetch --quiet $Remote $Branch
    if ($LASTEXITCODE -ne 0) { throw "Could not fetch $Remote/$Branch." }
    git merge-base --is-ancestor HEAD FETCH_HEAD
    if ($LASTEXITCODE -ne 0) { throw "Commit $head is not on $Remote/$Branch yet. Push it before publishing." }

    # An annotated tag lists its own object first and the commit it points at last (^{}).
    $tag = "ConsoleMonster-v$version"
    $tagged = @(git ls-remote $Remote "refs/tags/$tag" "refs/tags/$tag^{}")
    if ($LASTEXITCODE -ne 0) { throw "Could not read the tags on $Remote." }
    if ($tagged.Count -gt 0 -and ($tagged[-1] -split '\s+')[0] -ne $head) { throw "$tag already exists on another commit, so $version is released. $prepare" }

    & (Join-Path $PSScriptRoot 'Update-Changelog.ps1') -Check -Version $version
    $rendered = (Get-Content -LiteralPath 'Website/data/facts.json' -Raw | ConvertFrom-Json).version
    if ($rendered -ne $version) { throw "The rendered website says $rendered but the module manifest says $version. $prepare" }

    if (-not $Resume) {
        Import-Module PSPublishModule -ErrorAction Stop
        $plan = Invoke-ProjectBuild -ConfigPath (Join-Path $PSScriptRoot 'project.build.json') -Plan -UpdateVersions -Quiet -NoInteractive
        if (-not $plan.Success) { throw "Resolving the release version failed: $($plan.ErrorMessage)" }
        $resolved = $plan.Release.ResolvedVersion
        if ($resolved -ne $version) {
            throw "This commit is $version but publishing would release $resolved. $prepare To continue a release that already published some packages, pass -Resume."
        }
    }
    Write-Host "Commit $head is ready to publish as ConsoleMonster $version."
} finally {
    Pop-Location
}
