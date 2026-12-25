# Regenerate the site's real terminal output and reject stale committed artifacts in CI.
# The render also fails when a page types a version, count or framework list by hand (SiteFactsCheck) and reports
# captures made before the current release; -RequireCurrentCaptures fails on those too (the release capture refresh).
param([switch] $RequireCurrentCaptures)
$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$previousRequirement = $env:SITEFRAMES_REQUIRE_CURRENT_CAPTURES
Push-Location $repository
try {
    if ($RequireCurrentCaptures) { $env:SITEFRAMES_REQUIRE_CURRENT_CAPTURES = '1' }
    dotnet run --project Website/tools/SiteFrames -c Release -- render Website
    if ($LASTEXITCODE -ne 0) { throw 'SiteFrames rendering failed.' }
    # Captures older than the current release are expected while they still look the same; the captures workflow compares them.
    $staleReport = Join-Path $PSScriptRoot '../_reports/stale-captures.json'
    if (Test-Path -LiteralPath $staleReport) {
        $stale = Get-Content -LiteralPath $staleReport -Raw | ConvertFrom-Json
        if (@($stale.stale).Count -gt 0) {
            $message = "$(@($stale.stale).Count) captures were made before ConsoleMonster $($stale.release); the Website captures workflow proposes the ones that look different now."
            if ($env:GITHUB_ACTIONS -eq 'true') { Write-Host "::notice title=Older site captures::$message" } else { Write-Host $message }
        }
    }
    # Every gallery initializer and fluent program compiles on its own, and fluent ones build UI through Ui and content builders.
    dotnet run --project Website/tools/SiteFrames -c Release --no-build -- verify-gallery-sources Website
    if ($LASTEXITCODE -ne 0) { throw 'Gallery sources failed verification.' }
    $generated = @(
        'Website/data', 'Website/content/pages/demos', 'Website/static/frames', 'Website/static/replays',
        'Website/static/recordings', 'Website/static/site', 'Website/static/css/frames.css',
        'Website/static/assets/player', 'Website/tools/SiteFrames/glyphs.txt',
        'Website/content/docs/api-parity.md', 'Docs/Api-Parity.md',
        'Website/content/docs/prompt.md', 'Website/content/docs/csharp-quick-start.md', 'Website/content/docs/commands.md', 'Website/content/docs/cmon.md',
        'Website/content/guides/read-markdown.md', 'Website/content/docs/product-views.md', 'Website/content/guides/migrating-to-3.md'
    )
    $changes = @(git status --porcelain --untracked-files=all -- $generated)
    if ($LASTEXITCODE -ne 0) { throw 'Could not inspect generated website output.' }
    if ($changes.Count) {
        $reportRoot = Join-Path $PSScriptRoot '../_reports'
        New-Item -ItemType Directory -Path $reportRoot -Force | Out-Null
        $changes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $reportRoot 'site-frames-drift.json') -Encoding utf8
        $changes | ForEach-Object { Write-Host $_ }
        throw 'Generated website output differs. Run SiteFrames render and commit the resulting output.'
    }
} finally {
    $env:SITEFRAMES_REQUIRE_CURRENT_CAPTURES = $previousRequirement
    Pop-Location
}
