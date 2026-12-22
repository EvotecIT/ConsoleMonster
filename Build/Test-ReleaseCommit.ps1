<#
.SYNOPSIS
    Checks that the checked-out commit is the prepared release commit and returns the build configuration to publish it with.

.DESCRIPTION
    PowerForge tags the commit it builds from. This stops a publish whose commit does not carry its own version: the
    working tree must be clean, the commit must be on the remote default branch, the version must not be tagged on
    another commit, the changelog and the rendered website must name it, and the publisher must resolve the same version.
    Build/Prepare-Release.ps1 makes such a commit.

    The returned file is a copy of the build configuration with every version pattern replaced by this commit's version. A
    pattern such as 3.2.X moves on to the next version as soon as the first package is on the gallery, so publishing with
    it could finish an interrupted release under another number. The copy is ignored by Git and sits beside the original,
    whose relative paths it shares.

.PARAMETER ConfigPath
    The project build configuration to publish with.

.PARAMETER Resume
    Continue a release that already published some packages. The publisher's version lookup then no longer returns this
    version, so that one check is skipped; the returned configuration still publishes exactly this version.

.PARAMETER Remote
    The Git remote the release is pushed to.

.PARAMETER Branch
    The default branch that must contain the release commit.

.EXAMPLE
    ./Build/Test-ReleaseCommit.ps1
#>
[CmdletBinding()]
param(
    [string] $ConfigPath = "$PSScriptRoot/project.build.json",
    [switch] $Resume,
    [string] $Remote = 'origin',
    [string] $Branch = 'master'
)

$ErrorActionPreference = 'Stop'
$prepare = 'Run Build/Prepare-Release.ps1 and push its commit first.'
$repository = Split-Path -Parent $PSScriptRoot
$ConfigPath = (Resolve-Path -LiteralPath $ConfigPath).ProviderPath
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

    $null = & (Join-Path $PSScriptRoot 'Update-Changelog.ps1') -Check -Version $version
    $rendered = (Get-Content -LiteralPath 'Website/data/facts.json' -Raw | ConvertFrom-Json).version
    if ($rendered -ne $version) { throw "The rendered website says $rendered but the module manifest says $version. $prepare" }

    if (-not $Resume) {
        Import-Module PSPublishModule -ErrorAction Stop
        $plan = Invoke-ProjectBuild -ConfigPath $ConfigPath -Plan -UpdateVersions -Quiet -NoInteractive
        if (-not $plan.Success) { throw "Resolving the release version failed: $($plan.ErrorMessage)" }
        $resolved = $plan.Release.ResolvedVersion
        if ($resolved -ne $version) {
            throw "This commit is $version but publishing would release $resolved. $prepare To continue a release that already published some packages, pass -Resume."
        }
    }

    $configuration = Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json
    if ($configuration.ExpectedVersion -or -not $configuration.ExpectedVersionMap) {
        $configuration | Add-Member -NotePropertyName ExpectedVersion -NotePropertyValue $version -Force
    }
    if ($configuration.ExpectedVersionMap) {
        foreach ($project in @($configuration.ExpectedVersionMap.PSObject.Properties)) { $project.Value = $version }
    }
    $pinned = [IO.Path]::ChangeExtension($ConfigPath, '.publish.json')
    [IO.File]::WriteAllText($pinned, ($configuration | ConvertTo-Json -Depth 20))
    Write-Host "Commit $head is ready to publish as ConsoleMonster $version."
    $pinned
} finally {
    Pop-Location
}
