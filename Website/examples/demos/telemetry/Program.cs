using System.Diagnostics;
using System.Diagnostics.Metrics;
using ConsoleMonster.Extensions.Logging;
using ConsoleMonster.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// A store that measures itself with a Meter and an ActivitySource. ShowTelemetry is all the dashboard needs.
HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    ApplicationName = "Store",
    EnvironmentName = "Staging"
});
builder.Logging.ClearProviders();
builder.Logging.AddConsoleMonster();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Logging.Configure(
    logging => logging.ActivityTrackingOptions = ActivityTrackingOptions.None);
builder.Services.AddHostedService<OrderWorker>();
builder.Services.AddConsoleDashboard(dashboard =>
{
    dashboard.ShowTelemetry = true;
    dashboard.LogHeight = 3;
});
await builder.Build().RunAsync();

// What the store measures, in the types .NET already has. OpenTelemetry reads the same ones.
static class StoreTelemetry {
    static readonly Meter Meter = new("Store.Orders");
    static int waiting = 24;

    public static readonly ActivitySource Source = new("Store.Orders");
    public static readonly Counter<long> Orders = Meter.CreateCounter<long>("orders.processed");
    public static readonly Counter<long> Failures = Meter.CreateCounter<long>("orders.failed");
    public static readonly Histogram<double> Duration =
        Meter.CreateHistogram<double>("order.duration", "ms");
    public static readonly ObservableGauge<int> Waiting =
        Meter.CreateObservableGauge("orders.waiting", () => Volatile.Read(ref waiting));

    public static void QueueMoved(int change) => Interlocked.Add(ref waiting, change);
}

sealed class OrderWorker(ILogger<OrderWorker> log) : BackgroundService {
    static readonly string[] Regions = ["eu", "us"];

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Enumerable.Range(0, 3).Select(lane => LoopAsync(lane, stoppingToken)));

    async Task LoopAsync(int lane, CancellationToken stoppingToken) {
        Random random = new(42 + lane);
        int order = 1000 * (lane + 1);
        try {
            while (true) {
                await ProcessAsync(++order, random, stoppingToken);
                StoreTelemetry.QueueMoved(random.Next(-1, 3));
            }
        } catch (OperationCanceledException) {
            // The host stops.
        }
    }

    async Task ProcessAsync(int id, Random random, CancellationToken stoppingToken) {
        KeyValuePair<string, object?> region = new("region", Regions[random.Next(2)]);
        long started = Stopwatch.GetTimestamp();
        using Activity? order = StoreTelemetry.Source.StartActivity("process order");
        order?.SetTag("order.id", id);
        using (Activity? stock = StoreTelemetry.Source.StartActivity("reserve stock")) {
            // A password in a tag is masked on the dashboard.
            stock?.SetTag("db.user", "store").SetTag("db.password", "example");
            await Task.Delay(random.Next(20, 60), stoppingToken);
        }
        using (Activity? payment = StoreTelemetry.Source.StartActivity("charge card")) {
            bool slow = random.Next(12) == 0;
            await Task.Delay(slow ? random.Next(400, 700) : random.Next(60, 160), stoppingToken);
            if (random.Next(25) == 0) {
                payment?.SetStatus(ActivityStatusCode.Error, "The payment provider did not answer");
                StoreTelemetry.Failures.Add(1);
                log.LogWarning("Payment for order {Order} timed out", id);
                return;
            }
        }
        StoreTelemetry.Orders.Add(1, region);
        StoreTelemetry.Duration.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds, region);
    }
}
