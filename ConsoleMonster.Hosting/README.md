# ConsoleMonster.Hosting

A live console dashboard for .NET generic host applications. It depends only on
`Microsoft.Extensions.Hosting.Abstractions` and ConsoleMonster.

```bash
dotnet add package ConsoleMonster.Hosting
dotnet add package ConsoleMonster.Extensions.Logging
```

```csharp
using ConsoleMonster.Extensions.Logging;
using ConsoleMonster.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();            // the default console logger would print over the view
builder.Logging.AddConsoleMonster();
builder.Services.AddHostedService<QueueWorker>();
builder.Services.AddHostedService<CacheWarmer>();
builder.Services.AddConsoleDashboard(dashboard => dashboard.Title = "Orders");   // after AddHostedService
await builder.Build().RunAsync();
```

```text
 Orders · Production                                                  ctrl+c stops · 00:01:12
 ⠹ Queue        running      1m 10s  42 messages waiting
 ✓ CacheWarmer  completed       58s
 ✗ Reports      failed          12s  InvalidOperationException: the template folder is missing
 14:05:12        Queue  picked up order 1042
 14:05:13 ▴ WARN Queue  payment slow for order 1042
```

## What it shows

- A header with the title (default: the application name), the environment and the elapsed time.
- One line per hosted service registered before `AddConsoleDashboard`:
  - its state: waiting, starting, running, stopping, stopped, completed or failed;
  - elapsed time from the beginning of its `StartAsync` to its own stop, completion or failure;
  - the failure message when it fails.
  For a `BackgroundService`, the line also follows its `ExecuteAsync`: it shows completed when the method returns and
  failed when it throws.
- Your own entries through `IConsoleDashboard`, which you can inject anywhere:
  - `SetStatus("Import", ServiceState.Running, "file 3 of 10")`;
  - `SetDetail(...)`;
  - `Log(...)`;
  - `Snapshot()`.
- A log region. `ConsoleMonster.Extensions.Logging` writes into it while the dashboard shows, so log lines never print
  over the view. Remove the default console logger (`builder.Logging.ClearProviders()`) before adding it. Entries with an
  exception print above the dashboard instead, with their details, so they stay in the scrollback.

Hosted-service elapsed time uses a monotonic clock and includes startup and shutdown work. It freezes at that
service's first terminal outcome, so later host shutdown and wall-clock adjustments do not change the final duration.
Application-reported entries continue to show time in their current state; `ServiceStatus.Since` remains the timestamp
of the latest state change.

Only the hosted services the dashboard draws are wrapped, and the wrappers forward every call. A `BackgroundService`
stays a `BackgroundService` for the host, which logs a failure and applies `BackgroundServiceExceptionBehavior` as
usual. Lifecycle callbacks (`IHostedLifecycleService`) still reach the service. Where the dashboard won't draw, the
services are left as registered.

When the host stops, the dashboard stops last and leaves its final state in the scrollback (`KeepFinalState`).

## Metrics and activities

Add one option and the dashboard also shows what the application measures about itself, with no exporter, collector or
browser:

```csharp
builder.Services.AddConsoleDashboard(dashboard => dashboard.ShowTelemetry = true);
```

```text
── metrics ─────────────────────────────────────────────────────────────────────────────────────
                             value    rate    p50    p95    p99   trend
orders.processed region=eu      53     2/s                        █▅▇█▇▄▆▂
orders.waiting                  17                                ▆▂▂▄▅█▇▆
order.duration region=eu      n 54     2/s  133ms  394ms  733ms   ▂▃▄▂▂▃▃█
── activities ──────────────────────────────────────────────────────────────────────────────────
✓ process order    ▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆   57ms  order.id=6739 region=eu
✓   reserve stock  ▆▆▆▆▆▆▆▆▆▆▆                          19ms  db.system=postgresql
✗   charge card               ▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆▆   38ms  TimeoutException: no answer
✓     fraud check             ▆▆▆▆▆▆                   8.9ms
```

It reads the `Meter` and `ActivitySource` types that .NET already has, so code instrumented for OpenTelemetry works
unchanged and both can run side by side.

- Counters show their total and rate, gauges their current value. The trend covers the last 60 samples.
- Histograms show how many values they recorded, and p50, p95 and p99 of the last minute (or since the last sample, when
  `SampleInterval` is longer). A percentile is within 12.5% of
  the exact value, for values between a billionth and eight trillion. Their trend is the average of each interval. When the terminal is tall enough, the busiest histogram is
  also drawn as a bar chart.
- Finished activities appear as traces: children are indented below their parent, each bar sits where the activity ran,
  and failed ones are marked and show their error. For 15 seconds a failure takes precedence over newer successful runs, as far as the rows allow. An activity that is still
  running appears once something inside it has finished.

Choose what is recorded with name patterns; separate several with `;` and put `!` before one to leave names out:

```csharp
builder.Services.AddConsoleDashboard(dashboard => {
    dashboard.ShowTelemetry = true;
    dashboard.Telemetry.Meters = "Orders.*;System.Runtime";
    dashboard.Telemetry.Instruments = "!*.internal";
    dashboard.Telemetry.ActivitySources = "*";
});
```

By default, everything except `System.*`, `Microsoft.*` and `Experimental.*` is recorded. Meters and activity sources
belong to the process, so with several hosts in one process, use the name patterns to keep them apart.

Recording happens inside the application's own calls, so it takes no locks and lets no exception out. Observable
instruments are read once per `SampleInterval`; raise it when their callbacks are slow. Memory is bounded: past
`MaxTagCombinations`, counters and histograms add up in one row named "other tags", as do measurements with more than 16
tags or a tag value longer than 256 characters.

Tag values, activity names and error messages go through the masking the rest of ConsoleMonster uses, so passwords, tokens
and connection strings show as `[REDACTED]`. It recognizes secrets by name and shape and cannot know every one.
`CONSOLEMONSTER_SECRETS=Shown` turns it off.

Listening to activities makes .NET create them, as any tracing does. `HttpClient` then sends a `traceparent` header, and
the host adds trace and span ids to log scopes (`builder.Logging.Configure(o => o.ActivityTrackingOptions =
ActivityTrackingOptions.None)` removes those). Set `Telemetry.ShowActivities` to `false` to record metrics only.

Where the dashboard isn't drawn, nothing is recorded or written. Set `Telemetry.PlainSummary` to `true` to record anyway
and write a plain summary of the whole run when the host stops. Observable instruments whose meter is gone by then appear
with their last reading:

```text
Metrics
  orders.processed region=eu   49
  order.duration region=eu     50 values, p50 119ms, p95 174ms, p99 515ms
Activities
  charge card    179 runs, p50 88ms, p95 220ms, p99 576ms, 3 failed
  process order  179 runs, p50 120ms, p95 235ms, p99 576ms
```

## When it stays out of the way

With `Mode = Auto` (the default), the dashboard draws only on an interactive terminal. It draws nothing when:

- the output is redirected, or the app runs in CI or a container log;
- the process is not user-interactive (a Windows service);
- the app runs as a daemon without a terminal.

In those cases the host and its logging run exactly as they would without it. `Always` draws whenever the terminal can,
and `Never` only tracks the statuses, for `Snapshot()`. Ctrl+C stays with the host: it stops the application, and the
dashboard ends with it.

## Options

| Option | Default | Meaning |
| --- | --- | --- |
| `Title` | application name | The header title. |
| `Mode` | `Auto` | `Auto`, `Always` or `Never`. |
| `ShowServices` | `true` | Lists the hosted services and your entries. |
| `ShowLog` | `true` | Shows the log region. |
| `LogHeight` | `8` | Rows of the log region. |
| `ShowTelemetry` | `false` | Shows the application's metrics and activities. |
| `Telemetry` | | What to record and show; see the next table. |
| `KeepFinalState` | `true` | Leaves the last frame in the scrollback. |
| `ServiceName` | type name | Names a hosted service from its type. |

Options of `Telemetry`:

| Option | Default | Meaning |
| --- | --- | --- |
| `ShowMetrics`, `ShowActivities`, `ShowDistribution` | `true` | The metric rows, the traces and the bar chart. |
| `Meters`, `ActivitySources` | `!System.*;!Microsoft.*;!Experimental.*` | Names to record. |
| `Instruments` | `*` | Instrument names to record. |
| `MetricRows`, `ActivityRows` | `10`, `8` | The most rows of each. |
| `MaxTagCombinations` | `20` | Tag combinations kept per instrument. |
| `MaxSeries` | `500` | Tag combinations kept in all. |
| `MaxActivities` | `500` | Finished activities kept, besides up to 100 recent failures. |
| `SampleInterval` | 1 second | How often rates are computed and observable instruments read. |
| `PlainSummary` | `false` | Writes a plain summary at the end when the dashboard wasn't drawn. |

The package works with trimming and native AOT on .NET 10 and later.

`dotnet new install ConsoleMonster.Templates` and `dotnet new consolemonster` start an app with this dashboard already
wired up. [Hosting dashboard](https://consolemonster.dev/docs/hosting/) · [ConsoleMonster](https://consolemonster.dev/)
