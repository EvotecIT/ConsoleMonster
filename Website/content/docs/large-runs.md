---
title: Large runs
slug: large-runs
order: 32
description: Stream finished work into scrollback while a bounded dashboard keeps active items and problems visible.
summary: Follow hundreds of checks, files or deployments without fitting every finished item on one screen.
group: live
card: large-run-120
apis: [LiveRun, RunDashboard, RunBoard, RunTracker]
chips: [Scrollback, Concurrent workers, CI]
---

`LiveRun` monitors work scheduled by your application or script. Each finished item prints once above an inline dashboard, so completed work stays in normal terminal scrollback. The dashboard occupies at most 40% of terminal height by default.

## Try it

This example reports two illustrative outcomes without contacting either target. Replace the comments and updates with your own checks. Choose PowerShell or C#; the output comes from the C# program with a fixed clock, while PowerShell shows the time your script takes.

{{< cm-try key="large-run" ids="large-run-example" project="FleetChecks" >}}

## How it works

Declare the items, report state changes, then complete the run in `finally`. The monitor leaves your script's output and exit code alone:

```powershell
$run = Start-ConsoleRun -InputObject $checks -Label Name -Target Target -Group { $_.Category }
try {
    Update-Console -Run $run -Index 0 -Status Running -Label 'collecting'
    Update-Console -Run $run -Index 0 -Status Pass
} finally {
    $summary = Complete-ConsoleRun $run -PassThru
}
```

`-Label` and `-Group` accept property names or script blocks. Item positions start at zero. `Running` updates can change the phase without restarting elapsed time. `Pass`, `Fail`, `Warn` and `Skip` finish an item once. In C#, the handle's `Started` and `Finished` methods accept calls from worker threads.

The larger previews below show 214 illustrative checks with eight active workers partway through a run. Their [C# scene](https://github.com/EvotecIT/ConsoleMonster/blob/master/ConsoleMonster.Examples/LargeRunScene.cs) is also used by the golden-frame tests:

{{< cm-frame ids="large-run-120,large-run-60" >}}

## Which run API?

| | `Invoke-ConsoleRun`, `ConsoleRun.ForEachAsync` | `Start-ConsoleRun`, `LiveRun` |
|---|---|---|
| Who runs the work | ConsoleMonster runs your script block or async body for each item, with throttling, timeouts and retries | Your script or application schedules it; ConsoleMonster only monitors and never changes results |
| Finished items | Stay on one screen as cells; failures are listed when the run ends | Print once into scrollback above a dashboard of bounded height |
| Use it for | Running a script block over many items, one at a time or in parallel | Work already running elsewhere (jobs, worker threads, your own scheduler), or runs too long to keep on one screen |
| Pages | [Live runs](/docs/live-runs/) | [Large runs](/docs/large-runs/) |

## Full-screen run board

For a long run someone watches, `-Layout Board` (`LiveRunOptions.Layout = RunLayout.Board`) gives the run the whole screen. The board keeps the product's wordmark with a histogram of how long items took, the stage track, one lane per group with its counts in shared columns, one cell per item, the running items with their full titles and the latest results. A right rail holds boxed panels (results, failures by severity, fix first, slowest so far) and a row of insight charts (pass rate so far, time per item). Finished items reach the scrollback when the run ends, followed by the summary.

```powershell
$checks = foreach ($area in 'Identity', 'Mail flow', 'Devices') {
    foreach ($number in 1..20) { [pscustomobject] @{ Name = "$area check $number"; Area = $area } }
}
$run = Start-ConsoleRun -InputObject $checks -Label Name -Group Area -Layout Board
$run.Board.ItemsLabel = 'checks'
$run.Board.Wordmark = New-ConsoleLogo -Text 'ORION'
try {
    for ($index = 0; $index -lt $checks.Count; $index++) {
        Update-Console -Run $run -Index $index -Status Running
        Start-Sleep -Milliseconds 150
        Update-Console -Run $run -Index $index -Status $(if ($index % 9 -eq 4) { 'Fail' } else { 'Pass' })
    }
} finally {
    Complete-ConsoleRun $run
}
```

In C#, `LiveRun` with `RunLayout.Board` exposes the board as `run.Board`. The complete program under the assessment figure below configures it with a wordmark, a stage track, the host's own panels and a report link, and runs 300 simulated checks on eight workers:

```csharp
using LiveRun run = new LiveRun(items, new LiveRunOptions { Title = "Orion assessment", Layout = RunLayout.Board });
RunBoard board = run.Board!;
board.Wordmark = new Logo("ORION");
board.Panel(new RunBoardPanel("Target", target) { Caption = "2 of 3 connected", Order = 0, Priority = 85 });
board.Link("Report", "https://orion.example.com/reports/contoso");
```

The board is built from the dashboard parts: a `Dashboard` with its header bar and footer, `Panel`s, `Lanes`, a `CellMap` strip and the charts, laid out with `Columns` and `Rows`. Hosts add any widget as a panel, in the rail or the insight row, and set the title, subtitle and footer links. Panels fit the height by `Priority`: lower priorities shrink to their `MinHeight` and then drop out, so a panel is never cut and its title always shows. From 140 columns the work area and the rail sit side by side; from 100 columns the panels move under the running work in rows of boxes at least 40 columns wide, highest priority first; from 80 columns a compact board keeps the lanes, the running items and the results. Below 80 × 24 the board draws the dashboard above. `Parts` turns off built-in panels a run has no use for.

{{< cm-frame ids="run-board-assessment,run-board-release" >}}

## Height, output and controls

The header shows the progress bar, counts, elapsed time, smoothed ETA and throughput. Running rows show names, targets, phases and elapsed time. The next queued items and optional groups use spare height. Warnings and failures stay pinned. In a short terminal, groups disappear first, queued rows collapse to a count, and active rows collapse to the worker count.

At completion, the dashboard is removed and the full summary prints into scrollback: totals, groups, every problem with wrapped detail, and the optional report path. Terminal scrollback retention is controlled by the terminal application. A C# host that prints its own ending sets `LiveRunOptions.ShowSummary = false`, or passes `LiveRunOptions.Summary` a callback that builds its own summary widget from the final `RunSnapshot`.

CI and redirected output use append-only lines. `-NoLive` forces this mode. `-ProgressEvery` and `-ProgressIntervalSeconds` control compact progress updates. C# exposes the same settings through `LiveRunOptions`. `-HeightPercent` sets the share of the terminal the dashboard takes (40% by default), so a tall terminal shows more running work, queued items and problems.

Background workers can call `$run.Started($index, $phase)` and `$run.Finished($index, $state, $message)` directly. Use `Complete-ConsoleRun $run -Wait` on the calling pipeline to wait and finalize: its output pump keeps host progress moving. A timeout or cancellation leaves unfinished work open. For a non-finalizing checkpoint, wait on the actual PowerShell jobs or call the C# handle's `Wait` method, then join workers before finalization. In C#, observe `run.Cancellation`, let workers report their last outcomes, then call `Complete`.

`-InteractiveKeys` enables `p` to pause/resume completion lines, `f` to filter new log lines to problems, `g` to show/hide groups, and `?` for key help. Work and dashboard counts continue while the log is paused. Held lines flush on resume or completion. `-ShowTrend` adds a throughput sparkline when width permits. Without keyboard input these controls are omitted.

## Next

- [Threads and concurrency](/docs/threads/): report from worker threads and runspaces safely.
- [Live log tails](/docs/live-tails/): follow a file or event log beside a run.
- [Live runs](/docs/live-runs/): let ConsoleMonster run the items for you.
