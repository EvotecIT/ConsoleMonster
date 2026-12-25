---
title: Hosting dashboard
description: "ConsoleMonster.Hosting adds a live dashboard to a .NET generic host: each hosted service's state, failures, metrics, traces and the log."
slug: hosting
order: 36
group: live
card: hosting
chips: [Generic host]
summary: "A live dashboard for .NET generic host applications."
---

Add the dashboard and the logging provider to an existing host:

```terminal
dotnet add package ConsoleMonster.Hosting
dotnet add package ConsoleMonster.Extensions.Logging
```

The dashboard depends only on `Microsoft.Extensions.Hosting.Abstractions` and ConsoleMonster.

{{< cm-demo id="hosting" heading="h2" >}}

## What it shows

- A header with the title (default: the application name), the environment and the elapsed time.
- One line per hosted service registered before `AddConsoleDashboard`, with its state (waiting, starting, running, stopping, stopped, completed or failed), how long it has been in it and the failure message when it fails. A `BackgroundService` shows completed when `ExecuteAsync` returns and failed when it throws.
- Your own entries through `IConsoleDashboard`, which you can inject anywhere: `SetStatus("Import", ServiceState.Running, "file 3 of 10")`, `SetDetail`, `Log` and `Snapshot`.
- A log region that `ConsoleMonster.Extensions.Logging` writes into while the dashboard shows. Remove the default console logger (`builder.Logging.ClearProviders()`) first, so it does not print over the view.

When the host stops, the dashboard stops last and leaves its final state in the scrollback. Ctrl+C stays with the host.

## Metrics and activities

{{< cm-since text="ShowTelemetry" >}}

Set `ShowTelemetry` and the dashboard also shows what the application measures about itself, with no exporter, collector or browser:

```csharp
builder.Services.AddConsoleDashboard(dashboard => dashboard.ShowTelemetry = true);
```

{{< cm-demo id="telemetry" heading="h3" >}}

It reads the `Meter` and `ActivitySource` types that .NET already has, so code instrumented for OpenTelemetry works unchanged and both can run side by side.

- **Counters** show their total and rate, and **gauges** their current value. The trend covers the last 60 samples.
- **Histograms** show p50, p95 and p99 of the last minute, each within 12.5% of the exact value for values between a billionth and eight trillion. In a tall terminal the busiest one is also a bar chart.
- **Activities** appear as traces. Children are indented under their parent, each bar sits where the activity ran, and failed ones show their error. For 15 seconds a failure takes precedence over newer successful runs, as far as the rows allow.
- **Secrets** in tags, names and errors, such as passwords and connection strings, show as `[REDACTED]`. Detection goes by name and shape, so it can miss one.

Everything except `System.*`, `Microsoft.*` and `Experimental.*` is recorded. Choose other names with patterns; `;` separates several and `!` leaves one out:

```csharp
builder.Services.AddConsoleDashboard(dashboard => {
    dashboard.ShowTelemetry = true;
    dashboard.Telemetry.Meters = "Store.*;System.Runtime";
    dashboard.Telemetry.ActivitySources = "Store.*";
});
```

Where the dashboard isn't drawn, nothing is recorded. Set `Telemetry.PlainSummary` to `true` to record anyway and write a plain summary when the host stops, for example in CI.

## When it stays out of the way

With `Mode = Auto` (the default) the dashboard draws only on an interactive terminal: not when output is redirected, in CI or a container log, in a Windows service or a daemon without a terminal. There the host and its logging run exactly as they would without it. `Always` draws whenever the terminal can, and `Never` only tracks the statuses for `Snapshot()`.

| Option | Default | Meaning |
| --- | --- | --- |
| `Title` | application name | The header title. |
| `Mode` | `Auto` | `Auto`, `Always` or `Never`. |
| `ShowServices` | `true` | Lists the hosted services and your entries. |
| `ShowLog` | `true` | Shows the log region. |
| `ShowTelemetry` | `false` | Shows the application's metrics and activities. |
| `LogHeight` | `8` | Rows of the log region. |
| `KeepFinalState` | `true` | Leaves the last frame in the scrollback. |
| `ServiceName` | type name | Names a hosted service from its type. |

## Next

- [Recording and replay](/docs/recording/): record a session and export a player or GIF.
- [Logging](/docs/logging/): the provider that writes into the dashboard's log region.
- [Threads and concurrency](/docs/threads/): how updates reach the screen.
