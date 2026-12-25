using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Extensions.Logging;
using ConsoleMonster.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ConsoleMonster.Examples.Extensions {
    /// <summary>
    /// A shop that takes synthetic orders and reports them the usual .NET way, with a Meter and an ActivitySource. The only
    /// line about the terminal is AddConsoleDashboard.
    /// </summary>
    internal static class TelemetryExample {
        internal static async Task RunAsync(int seconds, bool summary) {
            HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { ApplicationName = "Shop", EnvironmentName = "Staging" });
            builder.Logging.ClearProviders();
            builder.Logging.AddConsoleMonster();
            builder.Logging.SetMinimumLevel(LogLevel.Warning);
            // The host adds trace and span ids to every log scope once activities are recorded; here they would only be noise.
            builder.Logging.Configure(logging => logging.ActivityTrackingOptions = ActivityTrackingOptions.None);
            builder.Services.AddSingleton<ShopTelemetry>();
            builder.Services.AddHostedService<OrderWorker>();
            builder.Services.AddHostedService<StockSync>();
            builder.Services.AddConsoleDashboard(dashboard => {
                dashboard.ShowTelemetry = true;
                dashboard.Telemetry.PlainSummary = summary;
                dashboard.LogHeight = 4;
            });
            using IHost host = builder.Build();
            using CancellationTokenSource stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
            await host.RunAsync(stop.Token).ConfigureAwait(false);
        }

        /// <summary>What the shop measures.</summary>
        private sealed class ShopTelemetry : IDisposable {
            private readonly Meter _meter = new Meter("Shop.Orders");
            private int _waiting = 24;

            public ShopTelemetry() {
                Orders = _meter.CreateCounter<long>("orders.processed", "{order}", "Orders finished, by region.");
                Failures = _meter.CreateCounter<long>("orders.failed", "{order}", "Orders that failed, by reason.");
                Duration = _meter.CreateHistogram<double>("order.duration", "ms", "Time to process an order.");
                _meter.CreateObservableGauge("orders.waiting", () => Volatile.Read(ref _waiting), "{order}", "Orders in the queue.");
                _meter.CreateObservableGauge("process.memory", () => Environment.WorkingSet, "By", "Working set.");
            }

            public ActivitySource Source { get; } = new ActivitySource("Shop.Orders");

            public Counter<long> Orders { get; }

            public Counter<long> Failures { get; }

            public Histogram<double> Duration { get; }

            public void QueueMoved(int change) {
                if (Interlocked.Add(ref _waiting, change) < 0) {
                    Interlocked.Exchange(ref _waiting, 0);
                }
            }

            public void Dispose() {
                Source.Dispose();
                _meter.Dispose();
            }
        }

        private sealed class OrderWorker : BackgroundService {
            private static readonly string[] Regions = { "eu", "us", "apac" };
            private readonly ShopTelemetry _telemetry;
            private readonly ILogger<OrderWorker> _log;

            public OrderWorker(ShopTelemetry telemetry, ILogger<OrderWorker> log) {
                _telemetry = telemetry;
                _log = log;
            }

            protected override Task ExecuteAsync(CancellationToken stoppingToken) {
                List<Task> lanes = new List<Task>();
                for (int lane = 0; lane < 4; lane++) {
                    int seed = 42 + lane;
                    lanes.Add(Task.Run(() => LoopAsync(new Random(seed), stoppingToken), CancellationToken.None));
                }
                return Task.WhenAll(lanes);
            }

            private async Task LoopAsync(Random random, CancellationToken cancellationToken) {
                int id = random.Next(1000, 9000);
                try {
                    while (true) {
                        await ProcessAsync(id++, random, cancellationToken).ConfigureAwait(false);
                        _telemetry.QueueMoved(random.Next(-3, 4));
                    }
                } catch (OperationCanceledException) {
                    // The host stops.
                }
            }

            private async Task ProcessAsync(int id, Random random, CancellationToken cancellationToken) {
                string region = Regions[Math.Min(random.Next(5), 2)];
                long started = Stopwatch.GetTimestamp();
                using (Activity? order = _telemetry.Source.StartActivity("process order")) {
                    order?.SetTag("order.id", id).SetTag("region", region);
                    using (Activity? stock = _telemetry.Source.StartActivity("reserve stock")) {
                        stock?.SetTag("db.system", "postgresql");
                        // A connection string in a tag happens; the dashboard shows [REDACTED].
                        stock?.SetTag("db.connection_string", "Host=stock;Username=shop;Password=not-a-real-one");
                        await Task.Delay(random.Next(5, 40), cancellationToken).ConfigureAwait(false);
                    }
                    bool failed;
                    using (Activity? payment = _telemetry.Source.StartActivity("charge card", ActivityKind.Client)) {
                        payment?.SetTag("provider", "examplepay");
                        using (_telemetry.Source.StartActivity("fraud check")) {
                            await Task.Delay(random.Next(3, 25), cancellationToken).ConfigureAwait(false);
                        }
                        // Most payments are quick, some are slow.
                        await Task.Delay(random.Next(20) == 0 ? random.Next(300, 700) : random.Next(20, 120), cancellationToken).ConfigureAwait(false);
                        failed = random.Next(60) == 0;
                        if (failed) {
                            payment?.SetStatus(ActivityStatusCode.Error, "TimeoutException: examplepay did not answer");
                        }
                    }
                    if (failed) {
                        _telemetry.Failures.Add(1, new KeyValuePair<string, object?>("reason", "payment"));
                        _log.LogWarning("Payment for order {Order} timed out", id);
                    } else {
                        using (_telemetry.Source.StartActivity("send confirmation")) {
                            await Task.Delay(random.Next(2, 15), cancellationToken).ConfigureAwait(false);
                        }
                        _telemetry.Orders.Add(1, new KeyValuePair<string, object?>("region", region));
                    }
                }
                _telemetry.Duration.Record((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency, new KeyValuePair<string, object?>("region", region));
            }
        }

        private sealed class StockSync : BackgroundService {
            private readonly ShopTelemetry _telemetry;

            public StockSync(ShopTelemetry telemetry) {
                _telemetry = telemetry;
            }

            protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
                Random random = new Random(7);
                while (!stoppingToken.IsCancellationRequested) {
                    using (Activity? sync = _telemetry.Source.StartActivity("sync stock")) {
                        sync?.SetTag("warehouse", "north");
                        await Task.Delay(random.Next(150, 400), stoppingToken).ConfigureAwait(false);
                    }
                    await Task.Delay(1500, stoppingToken).ConfigureAwait(false);
                }
            }
        }
    }
}
