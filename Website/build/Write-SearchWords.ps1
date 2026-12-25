# Writes _site/search/words.json for the site search (site.js): for each page in the search index, its headings and the
# words of its text. The index itself holds only the first lines of a page. Run after the site build.
param([string]$Site = './_site')
$ErrorActionPreference = 'Stop'
$index = Join-Path $Site 'search/index.json'
$strip = { param($Html) [Net.WebUtility]::HtmlDecode(($Html -replace '<[^>]+>', ' ')) -replace '\s+', ' ' }
$pages = [ordered]@{}
foreach ($entry in Get-Content -LiteralPath $index -Raw | ConvertFrom-Json) {
    $file = Join-Path $Site ($entry.url.Trim('/') + '/index.html')
    if (-not (Test-Path -LiteralPath $file)) { continue }
    $main = [regex]::Match([IO.File]::ReadAllText($file), '(?s)<main\b.*</main>').Value -replace '(?s)<(nav|script|style|svg|pre|figure|template)\b.*?</\1>', ' '
    $headings = foreach ($match in [regex]::Matches($main, '(?s)<h[2-4]\b[^>]*>(.*?)</h[2-4]>')) { (& $strip $match.Groups[1].Value).Trim() }
    $words = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($match in [regex]::Matches($main, '(?s)<(p|li|td|th|dd)\b[^>]*>(.*?)</\1>')) {
        foreach ($word in (& $strip $match.Groups[2].Value).ToLowerInvariant() -split '[^\p{L}\p{N}.#+_-]+') {
            $word = $word.Trim('.', '-')
            if ($word.Length -gt 2) { $null = $words.Add($word) }
        }
    }
    # Long reference tables would make up most of the file; their first words and all headings are enough to find them.
    $text = $words -join ' '
    $pages[$entry.url] = [ordered]@{ headings = ($headings | Select-Object -Unique) -join ' | '; text = $text.Substring(0, [Math]::Min($text.Length, 4000)) }
}
if (-not $pages.Count) { throw "No page of $index was found in $Site." }
[IO.File]::WriteAllText((Join-Path (Resolve-Path $Site) 'search/words.json'), ($pages | ConvertTo-Json -Compress))
Write-Output "Search words written for $($pages.Count) pages"
