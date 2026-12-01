# Review an assessment

Use this workflow to see an assessment run, inspect an original result, then share a readable report and the source that explains a failed check. The example replays a small, local fixture shaped after the check, target, group and outcome fields used by TestimoX. It performs no DNS, disk, or replication checks.

## Inspect and share results

```powershell
Import-Module ConsoleMonster
./Module/Examples/Example-AssessmentWorkflow.ps1 -NoLive -ReportPath ./assessment.html
```

Remove `-NoLive` to see running work in a terminal. A short pane keeps failures ahead of warnings in the attention area. Each completion still appears in the output, and the final summary includes the counts. Add `-Interactive` for the scope picker, filter form, original-object grid, detail view and export confirmation. In the grid, Enter opens details and Escape closes them. Use Ctrl+Enter or F10 to return the focused check. From the grid itself, Escape clears the filter first and then exits. Use the default run for scripts and redirected output.

Use `New-ConsoleTable` to build a table for composition or export. Use `Show-ConsoleTable -PassThru` to display a table and keep the original objects in the pipeline. For a live table, use `New-ConsoleTable -Live -Filter 'west fail'` and change its filter from the owning session with `Update-Console -WidgetId checks -Filter 'west fail'`. Give the table the same `-WidgetId checks` on creation. Filtering uses cell values before presentation, so enter `1024` for a byte count displayed as `1 KiB`. An empty filter restores the latest value of each retained row.

The [assessment review gallery example](../Website/examples/gallery/assessment-review) shows the report and the exact code excerpt in PowerShell, C# initializers, and C# fluent code.

### Replay a saved assessment

Pass your own checks to review an existing export locally. This example reads the pass and fail rows from a TestimoX assessment document.

```powershell
$assessment = Get-Content -LiteralPath ./assessment.json -Raw | ConvertFrom-Json
$checks = foreach ($result in $assessment.results) {
    if ($result.outcome -in 'Pass', 'Fail') {
        [pscustomobject] @{
            Check = $result.title
            Target = $result.target.displayName
            Group = $result.source
            Status = $result.outcome
            Detail = $result.result
        }
    }
}
./Module/Examples/Example-AssessmentWorkflow.ps1 -Checks $checks -Interactive
```

## Share a failed run

Capture only the output you intend to share. The example uses fictional data and is suitable for a self-contained HTML replay.

```powershell
# Run from this checkout so the child shell can find the example.
Invoke-ConsoleRecording -ScriptBlock {
    & ./Module/Examples/Example-AssessmentWorkflow.ps1
} -Path ./assessment-replay.html -Width 88 -Height 24
```

Open the HTML report for a static result or the recording for a timeline. From a C# host, export the composed widget with `ToHtml` and record the real terminal session through `SessionRecorder`.

## Share the code that explains a check

```powershell
$code = Show-Console -View Code -Path ./Checks.ps1 -FunctionName Test-NameResolution -AsWidget
$code | Export-ConsoleFrame -Format Png -Preset Slide16x9 -Path ./dns.png
```

`-FunctionName` includes the whole first and last lines of the function, preserving indentation. Use `-SourceLines 20,35` to select an inclusive range. C# can use `CodeView.FromLines(source, 20, 35)` or the fluent `Ui.Code(excerpt).LineNumbers().FirstLine(20)` for already selected text.

The slide preset fits a short excerpt on one canvas. For longer excerpts, add `-LinesPerPage 12` or use `CodeView.Paginate(12)` from C#. Wrapped source lines can use several display rows, so adjust it for dense code. Multiple output files get suffixes such as `dns-001.png`. Keep the adjacent `.consolemonster-pages` folder if you plan to export again to the same path. The receipts let ConsoleMonster move unchanged obsolete pages to `.consolemonster-retired` for recovery. Edited or unrelated files at obsolete page paths stay in place. Each export overwrites its active output paths, such as `dns-001.png`. Move any edited active page you want to keep before exporting again.

## Use the same theme in the shell

```powershell
Enable-ConsoleFormatting -Include Prompt -PromptLayout TwoLine -PromptSegments 'Path, Git, Status'
(Get-ConsoleCapability).Decisions
Disable-ConsoleFormatting -Feature Prompt
```

The compact prompt is the default. The two-line layout gives the input marker its own line and uses a muted continuation marker in supported, already loaded PSReadLine versions. Choose only the segments you need. Omitting Git and Duration also skips their lookups. `-ProfileSnippet` prints reusable settings and `-Save` saves your chosen layout and segments. The C# model exposes the same layout through `new ShellPrompt { Layout = ShellPromptLayout.TwoLine }` and `Ui.ShellPrompt().Layout(ShellPromptLayout.TwoLine)`.

PowerShell continues to own input editing. A standalone Bash or Zsh installer and transient redraw would need their own host integration and latency review.

## Explore related workflows

- [Format data and inspect objects](Everyday-Formatting.md)
- [Run live work and show progress](Usage.md#inline-live-area-and-write-progress)
- [Build an interactive app](Interactive-Apps.md)
- [Export tables, charts, diagrams, and recordings](Output-Exports.md)
