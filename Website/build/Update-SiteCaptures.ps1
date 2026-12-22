<#
.SYNOPSIS
    Regenerates every capture and recording the website shows from its committed scripts, then renders the site.

.DESCRIPTION
    Builds the ConsoleMonster module the captures load (Release, both target frameworks), runs SiteFrames capture for
    every area (or the ones named), and renders the frames, replays and data from the new captures. Each capture records
    the ConsoleMonster release that made it in Website/captures/versions.json. With -RequireCurrent the render fails when
    a capture this machine produces is older than the release in Module/ConsoleMonster.psd1, which is how the release
    refresh proves it replaced everything. Windows produces the Windows PowerShell 5.1 captures; macOS and Linux keep the
    committed ones and produce their own platform-tagged files.

.PARAMETER Area
    Capture only these SiteFrames areas (for example live, demos, gallery, docs). Omit to capture everything.

.PARAMETER SkipBuild
    Use the existing Release build of ConsoleMonster.PowerShell.

.PARAMETER RenderOnly
    Keep the committed captures and only render the site and the README from the current sources (Build/Prepare-Release.ps1).

.PARAMETER RequireCurrent
    Fail the render when a capture this machine produces was made before the current release.

.EXAMPLE
    pwsh Website/build/Update-SiteCaptures.ps1
    pwsh -Command "& ./Website/build/Update-SiteCaptures.ps1 -Area live, demos"
#>
[CmdletBinding()]
param(
    [string[]] $Area,
    [switch] $SkipBuild,
    [switch] $RenderOnly,
    [switch] $RequireCurrent
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Push-Location $repository
try {
    if (-not $SkipBuild) {
        dotnet build ConsoleMonster.PowerShell -c Release -nologo -v q
        if ($LASTEXITCODE -ne 0) { throw 'Building ConsoleMonster.PowerShell failed.' }
        & ./.github/scripts/Initialize-PowerForgeLoader.ps1
        dotnet build Website/tools/SiteFrames -c Release -nologo -v q
        if ($LASTEXITCODE -ne 0) { throw 'Building SiteFrames failed.' }
    }
    # An empty name captures every area in one run.
    $areas = @($Area | Where-Object { $_ })
    if ($areas.Count -eq 0) { $areas = @('') }
    if ($RenderOnly) { $areas = @() }
    foreach ($name in $areas) {
        $arguments = @('run', '--project', 'Website/tools/SiteFrames', '-c', 'Release', '--no-build', '--', 'capture', 'Website')
        if ($name) { $arguments += $name }
        Write-Host ('Capturing ' + $(if ($name) { $name } else { 'every area' }))
        dotnet @arguments
        if ($LASTEXITCODE -ne 0) { throw "SiteFrames capture failed$(if ($name) { " for $name" })." }
    }
    $previous = $env:SITEFRAMES_REQUIRE_CURRENT_CAPTURES
    try {
        if ($RequireCurrent) { $env:SITEFRAMES_REQUIRE_CURRENT_CAPTURES = '1' }
        # The README's blocks and image sizes follow the rendered site: render, write the README, then render again to check.
        dotnet run --project Website/tools/SiteFrames -c Release --no-build -- render Website
        dotnet run --project Website/tools/SiteFrames -c Release --no-build -- readme Website
        if ($LASTEXITCODE -ne 0) { throw 'Writing the README from the site failed.' }
        dotnet run --project Website/tools/SiteFrames -c Release --no-build -- render Website
        if ($LASTEXITCODE -ne 0) { throw 'SiteFrames render failed after the capture.' }
    } finally {
        $env:SITEFRAMES_REQUIRE_CURRENT_CAPTURES = $previous
    }
} finally {
    Pop-Location
}
