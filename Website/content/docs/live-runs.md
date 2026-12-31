---
title: Live runs
description: Run a script block for many items in parallel with a live view, re-run a command with Watch-Console, and watch Pester tests as they run.
slug: live-runs
order: 31
group: live
card: parallel
apis: [Invoke-ConsoleRun, Watch-Console]
chips: [Pester]
summary: "Invoke-ConsoleRun in parallel, Watch-Console and Pester runs, recorded."
---

Three commands turn long-running work into a live view on an interactive console and into plain lines everywhere else: `Invoke-ConsoleRun` for many items, `Watch-Console` for a command you want to see change, and `Invoke-ConsolePester` for tests. Each writes ordinary PowerShell output when it ends, so it fits into a script like the commands it replaces.

{{< cm-demo id="parallel" heading="h2" autoplay="true" >}}

## What the run view shows

- A summary bar: done of total, the percentage, the time left (estimated from the time so far), and counters for passed, failed, skipped and running items. Counters keep their order, and zeros are dimmed rather than hidden, so the line does not jump.
- A cell map: one symbol per item in its status colour, so a run of hundreds of items still fits on a few rows.
- The items running now, with how long each has been running.
- The failures, listed with their messages when the run ends. An item that runs past `-TimeoutSeconds` is stopped and counted as failed.

A failed item is an ordinary PowerShell error: the script goes on and ends with exit code 0. To fail a build, collect the errors with `-ErrorVariable failed` and end with `if ($failed) { exit 1 }`.

Without `-Parallel` the items run one at a time in the caller's scope, as with `ForEach-Object`. With it, up to `-ThrottleLimit` items run at a time in their own runspaces on Windows PowerShell 5.1 and PowerShell 7; pass the caller's variables with `$using:name`. In redirected output, CI and jobs, the view becomes one line per finished item and a summary.

`-RetryCount 2 -RetryDelaySeconds 5` runs a failed or timed-out item again, up to twice, five seconds apart. Only its last attempt's output and errors are kept; while it retries its cell turns to the warning colour, the running list says `retry 1 of 2`, and the summary counts retried items. In C# the same options are `RunOptions.RetryCount` and `RetryDelay`, and each `RunResult` reports its `Attempts`.

The summary bar and the cell map are widgets of their own, for your own views:

```powershell
$states = @('Pass') * 28 + @('Fail') * 2 + @('Warn') + @('Running') * 4
New-ConsoleRows -Gap 1 -Content {
    New-ConsoleSummaryBar -Value 31 -Total 40 -ElapsedSeconds 42 -Counter ([ordered] @{ passed = 28; failed = 2; warnings = 1 })
    New-ConsoleCellMap -InputObject $states -Count 40
} | Show-Console
```

In C#, `ConsoleRun.ForEachAsync` runs the same view around any async work, and `SummaryBar` and `CellMap` are in `ConsoleMonster.Widgets`.

## Which run API?

| | `Invoke-ConsoleRun`, `ConsoleRun.ForEachAsync` | `Start-ConsoleRun`, `LiveRun` |
|---|---|---|
| Who runs the work | ConsoleMonster runs your script block or async body for each item, with throttling, timeouts and retries | Your script or application schedules it; ConsoleMonster only monitors and never changes results |
| Finished items | Stay on one screen as cells; failures are listed when the run ends | Print once into scrollback above a dashboard of bounded height |
| Use it for | Running a script block over many items, one at a time or in parallel | Work already running elsewhere (jobs, worker threads, your own scheduler), or runs too long to keep on one screen |
| Pages | [Live runs](/docs/live-runs/) | [Large runs](/docs/large-runs/) |

{{< cm-demo id="watch" heading="h2" >}}

`Watch-Console` runs the script block every `-PollIntervalSeconds` seconds and replaces the view with its latest output, shaped as `Show-ConsoleTable` shapes it. `-Differences` marks the cells that changed since the previous run, a run that fails shows its error and the watch goes on, and `-Count` ends it after that many runs. Ctrl+C ends it and leaves the last frame in the scrollback. Piped on, or without an interactive console, every run is printed instead.

{{< cm-demo id="pester" heading="h2" >}}

`Invoke-ConsolePester` takes Pester's own parameters (`-Path`, `-TagFilter`, `-Configuration`...) and shows the run as it happens: a file list with progress, one cell per test, the test running now and each failure with its expected and actual values. It returns Pester's result object with `-PassThru`. When the run ends, a table of results by file, the failures and the totals are written; in redirected output and CI they are plain text.

## Next

- [Large runs](/docs/large-runs/): monitor work your script already schedules, with finished items in scrollback.
- [Threads and concurrency](/docs/threads/): runspaces, parallel workers and what is safe from which thread.
- [Live sessions](/docs/live-sessions/): build a view of your own around running work.
