using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Headless;
using ConsoleMonster.Hosting;
using ConsoleMonster.Input;
using ConsoleMonster.Layout;
using ConsoleMonster.Output;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace ConsoleMonster.Extensions.Tests {
    /// <summary>The dashboard's metrics and activities: aggregation, limits, concurrent recording, masking and when anything is written.</summary>
    public sealed class HostingTelemetryTests {
        // Meters and sources are process-wide, so every test records only names of its own.
        private readonly string _name = "Test" + Guid.NewGuid().ToString("N");

        private TelemetryRecorder Record(Action<ConsoleTelemetryOptions>? configure = null, Func<long>? timestamp = null, bool summarize = false) {
            ConsoleTelemetryOptions options = new ConsoleTelemetryOptions { Meters = _name + "*", ActivitySources = _name + "*" };
            configure?.Invoke(options);
            TelemetryRecorder recorder = new TelemetryRecorder(options, summarize, timestamp);
            recorder.Start();
            return recorder;
        }

        private static KeyValuePair<string, object?> Tag(string key, object? value) => new KeyValuePair<string, object?>(key, value);

        private static IReadOnlyList<MetricRow> Rows(TelemetryRecorder recorder) {
            recorder.Sample();
            return recorder.Latest.Metrics;
        }

        private static string Draw(TelemetryRecorder recorder, int width = 120, int height = 30) {
            TelemetrySection section = new TelemetrySection(() => recorder.Latest, new ConsoleTelemetryOptions());
            RenderContext context = new RenderContext(TerminalProfile.Fixed(width, height, ColorDepth.None, GlyphTier.Ascii), Theme.Dark);
            CellBuffer buffer = new CellBuffer(width, section.Measure(new Constraints(width, height), context).Height);
            section.Render(new Region(buffer), context);
            return buffer.ToPlainText();
        }

        [Fact]
        public void Instruments_AggregateByTheirKind() {
            long now = 0;
            using (Meter meter = new Meter(_name))
            using (TelemetryRecorder recorder = Record(timestamp: () => now)) {
                Counter<int> counter = meter.CreateCounter<int>("counter");
                UpDownCounter<int> upDown = meter.CreateUpDownCounter<int>("updown");
                Gauge<double> gauge = meter.CreateGauge<double>("gauge");
                long produced = 1000;
                meter.CreateObservableCounter("observed", () => produced);
                Assert.Equal(0, Rows(recorder).Single(row => row.Name == "observed").Rate);

                counter.Add(30, Tag("a", 1), Tag("b", "x"));
                counter.Add(10, Tag("b", "x"), Tag("a", 1));
                upDown.Add(5);
                upDown.Add(-2);
                gauge.Record(7.5);
                gauge.Record(2.5);
                produced = 1020;
                now += 2 * Stopwatch.Frequency;

                Dictionary<string, MetricRow> rows = Rows(recorder).ToDictionary(row => row.Name);
                // Tag order does not matter, so both measurements are one row.
                Assert.Equal(40, rows["counter"].Value);
                Assert.Equal(20, rows["counter"].Rate);
                Assert.Equal(3, rows["updown"].Value);
                Assert.Equal(2.5, rows["gauge"].Value);
                // An observable counter reports its total: it is neither summed nor counted as a jump from zero.
                Assert.Equal(1020, rows["observed"].Value);
                Assert.Equal(10, rows["observed"].Rate);
            }
        }

        [Theory]
        [InlineData(0.000000000001)]
        [InlineData(0.0001)]
        [InlineData(1)]
        [InlineData(1000000)]
        public void Histogram_PercentilesStayWithinABucketAtAnyScale(double scale) {
            using (Meter meter = new Meter(_name))
            using (TelemetryRecorder recorder = Record()) {
                Histogram<double> histogram = meter.CreateHistogram<double>("latency");
                for (int i = 1; i <= 10000; i++) {
                    histogram.Record(i * scale);
                }
                MetricRow row = Assert.Single(Rows(recorder));
                Assert.Equal(10000, row.Value);
                Assert.InRange(row.P50, 5000 * scale / 1.125, 5000 * scale * 1.125);
                Assert.InRange(row.P95, 9500 * scale / 1.125, 9500 * scale * 1.125);
                Assert.InRange(row.P99, 9900 * scale / 1.125, 10000 * scale);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(15)]
        public void Histogram_LivePercentilesCoverTheLastMinuteAndTheSummaryTheWholeRun(int interval) {
            long now = 0;
            using (Meter meter = new Meter(_name))
            using (TelemetryRecorder recorder = Record(timestamp: () => now)) {
                Histogram<double> histogram = meter.CreateHistogram<double>("latency");
                for (int i = 0; i < 100; i++) {
                    histogram.Record(1000);
                }
                Assert.InRange(Rows(recorder)[0].P50, 890, 1000);
                for (int second = 0; second < 75; second += interval) {
                    now += interval * Stopwatch.Frequency;
                    recorder.Sample();
                }
                histogram.Record(10);
                Assert.InRange(Rows(recorder)[0].P99, 10, 11.25);
                Assert.InRange(recorder.WholeRun()[0].P50, 890, 1000);
            }
        }

        [Fact]
        public void Histogram_KeepsWhatWasRecordedSinceTheLastSampleHoweverLongAgo() {
            long now = 0;
            using (Meter meter = new Meter(_name))
            using (TelemetryRecorder recorder = Record(timestamp: () => now)) {
                Histogram<double> histogram = meter.CreateHistogram<double>("latency");
                foreach (int value in new[] { 1000, 10 }) {
                    histogram.Record(value);
                    now += 300 * Stopwatch.Frequency;
                    Assert.Equal(value, Rows(recorder)[0].P50, value / 8.0);
                    Assert.Equal(1, recorder.Latest.Distribution!.Total);
                }
            }
        }

        [Fact]
        public void ObservableInstruments_OfTheSameNameAddUpAndKeepADisposedCountersShare() {
            long now = 0;
            using (Meter first = new Meter(_name))
            using (Meter second = new Meter(_name))
            using (TelemetryRecorder recorder = Record(timestamp: () => now)) {
                int produced = 20;
                first.CreateObservableCounter("orders", () => 10);
                first.CreateObservableUpDownCounter("open", () => 1);
                first.CreateObservableGauge("temperature", () => 21);
                Assert.Equal(10, Rows(recorder)[0].Value);
                second.CreateObservableCounter("orders", () => produced);
                second.CreateObservableUpDownCounter("open", () => 2);
                second.CreateObservableGauge("temperature", () => 21);
                now += Stopwatch.Frequency;
                Dictionary<string, MetricRow> rows = Rows(recorder).ToDictionary(row => row.Name);
                Assert.Equal(30, rows["orders"].Value);
                // The second counter was at 20 already; that is no burst of 20 orders.
                Assert.Equal(0, rows["orders"].Rate);
                Assert.Equal(3, rows["open"].Value);
                Assert.Equal(21, rows["temperature"].Value);

                first.Dispose();
                produced = 25;
                now += Stopwatch.Frequency;
                rows = Rows(recorder).ToDictionary(row => row.Name);
                Assert.Equal(35, rows["orders"].Value);
                Assert.Equal(5, rows["orders"].Rate);
                Assert.Equal(2, rows["open"].Value);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void GaugeAndUpDownCounter_OfTheSameNameStayApart(bool gaugeFirst) {
            using (Meter first = new Meter(_name))
            using (Meter second = new Meter(_name))
            using (TelemetryRecorder recorder = Record()) {
                Gauge<int>? gauge = gaugeFirst ? first.CreateGauge<int>("open") : null;
                UpDownCounter<int> upDown = second.CreateUpDownCounter<int>("open");
                gauge ??= first.CreateGauge<int>("open");
                foreach (int value in new[] { 50, 40 }) {
                    gauge.Record(value);
                    upDown.Add(1);
                }
                Assert.Equal(new double[] { 2, 40 }, Rows(recorder).Select(row => row.Value).OrderBy(value => value));
            }
        }

        [Fact]
        public async Task FinalSample_FollowsTheOneInProgress() {
            using (ManualResetEventSlim reading = new ManualResetEventSlim())
            using (ManualResetEventSlim go = new ManualResetEventSlim())
            using (Meter meter = new Meter(_name))
            using (TelemetryRecorder recorder = Record()) {
                int reads = 0;
                meter.CreateObservableGauge("reads", () => {
                    reads++;
                    reading.Set();
                    go.Wait(TimeSpan.FromSeconds(20));
                    return reads;
                });
                Task periodic = Task.Run(() => recorder.Sample());
                Assert.True(reading.Wait(TimeSpan.FromSeconds(20)));
                Task final = Task.Run(() => recorder.SampleLast(TimeSpan.FromSeconds(20)));
                await Task.WhenAny(final, Task.Delay(TimeSpan.FromMilliseconds(500)));
                Assert.False(final.IsCompleted);
                go.Set();
                await final;
                Assert.Equal(2, Assert.Single(recorder.Latest.Metrics).Value);
                await periodic;
            }
        }

        [Fact]
        public async Task FinalSample_GivesUpOnOneThatHangs() {
            using (ManualResetEventSlim reading = new ManualResetEventSlim())
            using (ManualResetEventSlim go = new ManualResetEventSlim())
            using (Meter meter = new Meter(_name))
            using (TelemetryRecorder recorder = Record()) {
                meter.CreateObservableGauge("reads", () => {
                    reading.Set();
                    go.Wait();
                    return 1;
                });
                Task periodic = Task.Run(() => recorder.Sample());
                try {
                    Assert.True(reading.Wait(TimeSpan.FromSeconds(20)));
                    Task final = Task.Run(() => recorder.SampleLast(TimeSpan.FromMilliseconds(50)));
                    Assert.Same(final, await Task.WhenAny(final, Task.Delay(TimeSpan.FromSeconds(20))));
                } finally {
                    go.Set();
                    await periodic;
                }
            }
        }

        [Fact]
        public void ActivityTotals_CountFailuresPastTheNameLimit() {
            using (ActivitySource source = new ActivitySource(_name))
            using (TelemetryRecorder recorder = Record(summarize: true)) {
                for (int i = 0; i < 100; i++) {
                    using (source.StartActivity("work " + i)) { }
                }
                Finish(source, "late", DateTime.UtcNow, 5, "declined");
                KeyValuePair<MetricRow, long> other = recorder.ActivityTotals().Single(total => total.Value > 0);
                Assert.Equal("other activities", other.Key.Name);
                Assert.Equal(1, other.Value);
            }
        }

        [Fact]
        public void TagCombinations_PastTheLimitKeepTheTotalInOneRow() {
            using (Meter meter = new Meter(_name))
            using (TelemetryRecorder recorder = Record(options => options.MaxTagCombinations = 3)) {
                Counter<int> counter = meter.CreateCounter<int>("requests");
                Gauge<int> gauge = meter.CreateGauge<int>("level");
                for (int user = 0; user < 1000; user++) {
                    counter.Add(1, Tag("user", user));
                    gauge.Record(user, Tag("user", user));
                }
                counter.Add(1, Tag("note", new string('x', 100000)));
                IReadOnlyList<MetricRow> rows = Rows(recorder);
                List<MetricRow> requests = rows.Where(row => row.Name == "requests").ToList();
                Assert.Equal(new[] { "user=0", "user=1", "user=2", "other tags" }, requests.Select(row => row.Tags));
                Assert.Equal(1001, requests.Sum(row => row.Value));
                // Gauges cannot be added up, so the row says that some are missing instead of showing a wrong number.
                List<MetricRow> levels = rows.Where(row => row.Name == "level").ToList();
                Assert.Equal(4, levels.Count);
                Assert.True(levels[3].IsLeftOut);
            }
        }

        [Fact]
        public void Series_AreBoundedAcrossInstruments() {
            using (Meter meter = new Meter(_name))
            using (TelemetryRecorder recorder = Record(options => options.MaxSeries = 5)) {
                for (int i = 0; i < 50; i++) {
                    Counter<int> counter = meter.CreateCounter<int>("counter" + i);
                    counter.Add(1, Tag("a", 1));
                    counter.Add(1, Tag("a", 2));
                }
                IReadOnlyList<MetricRow> rows = Rows(recorder);
                Assert.Equal(5, rows.Count(row => row.Tags != "other tags"));
                Assert.Equal(5, rows.Select(row => row.Name).Distinct().Count());
                Assert.Equal(10, rows.Sum(row => row.Value));
            }
        }

        [Fact]
        public async Task ConcurrentRecording_LosesNothingWhileSampling() {
            const int Threads = 8;
            const int PerThread = 20000;
            using (Meter meter = new Meter(_name))
            using (TelemetryRecorder recorder = Record(options => options.MaxTagCombinations = 10)) {
                Counter<long> counter = meter.CreateCounter<long>("requests");
                Histogram<double> histogram = meter.CreateHistogram<double>("latency");
                using (ManualResetEventSlim go = new ManualResetEventSlim()) {
                    Task[] workers = Enumerable.Range(0, Threads).Select(worker => Task.Factory.StartNew(() => {
                        go.Wait();
                        for (int i = 0; i < PerThread; i++) {
                            // 40 combinations for 10 places, so threads race to add rows and to pass the limit.
                            counter.Add(2, Tag("shard", i % 40));
                            histogram.Record(3, Tag("shard", i % 40));
                        }
                    }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
                    Task all = Task.WhenAll(workers);
                    go.Set();
                    while (!all.IsCompleted) {
                        recorder.Sample();
                    }
                    await all;
                }
                IReadOnlyList<MetricRow> rows = Rows(recorder);
                List<MetricRow> requests = rows.Where(row => row.Name == "requests").ToList();
                Assert.Equal(2L * Threads * PerThread, requests.Sum(row => row.Value));
                Assert.Equal(11, requests.Select(row => row.Tags).Distinct().Count());
                Assert.Equal(11, requests.Count);
                Assert.Equal((long)Threads * PerThread, rows.Where(row => row.Name == "latency").Sum(row => row.Value));
                Assert.All(rows.Where(row => row.Name == "latency"), row => Assert.Equal(3, row.P99));
            }
        }

        private readonly struct FaultyTag {
            public override int GetHashCode() => throw new InvalidOperationException("hash");

            public override string ToString() => throw new InvalidOperationException("text");
        }

        [Fact]
        public void Recording_KeepsFailuresAwayFromTheApplication() {
            using (Meter meter = new Meter(_name))
            using (ActivitySource source = new ActivitySource(_name))
            using (TelemetryRecorder recorder = Record()) {
                Counter<int> counter = meter.CreateCounter<int>("requests");
                meter.CreateObservableGauge("broken", new Func<int>(() => throw new InvalidOperationException("callback")));
                meter.CreateObservableGauge("working", () => 4);
                counter.Add(1, Tag("faulty", new FaultyTag()));
                counter.Add(1);
                using (Activity? activity = source.StartActivity("work")) {
                    activity!.SetTag("faulty", new FaultyTag());
                }
                IReadOnlyList<MetricRow> rows = Rows(recorder);
                Assert.Equal(1, rows.Single(row => row.Name == "requests").Value);
                Assert.Equal(4, rows.Single(row => row.Name == "working").Value);
                Assert.Contains("faulty=(FaultyTag)", Draw(recorder));
            }
        }

        [Fact]
        public void ObservableCounter_RateSpansTheRoundsItWasNotReportedIn() {
            long now = 0;
            using (Meter meter = new Meter(_name))
            using (TelemetryRecorder recorder = Record(timestamp: () => now)) {
                meter.CreateObservableCounter("orders", () => now == Stopwatch.Frequency
                    ? Array.Empty<Measurement<long>>()
                    : new[] { new Measurement<long>(100 + now / Stopwatch.Frequency) });
                recorder.Sample();
                now += Stopwatch.Frequency;
                Assert.Empty(Rows(recorder));
                now += Stopwatch.Frequency;
                Assert.Equal(1, Assert.Single(Rows(recorder)).Rate);
            }
        }

        [Fact]
        public void ObservableCounter_RateOfSeveralSpansTheRoundsEachWasNotReportedIn() {
            long now = 0;
            using (Meter steady = new Meter(_name))
            using (Meter pausing = new Meter(_name))
            using (TelemetryRecorder recorder = Record(timestamp: () => now)) {
                steady.CreateObservableCounter("orders", () => now / Stopwatch.Frequency);
                pausing.CreateObservableCounter("orders", () => now == Stopwatch.Frequency
                    ? Array.Empty<Measurement<long>>()
                    : new[] { new Measurement<long>(now / Stopwatch.Frequency) });
                recorder.Sample();
                now += Stopwatch.Frequency;
                Assert.Equal(1, Assert.Single(Rows(recorder)).Rate);
                now += Stopwatch.Frequency;
                MetricRow row = Assert.Single(Rows(recorder));
                Assert.Equal(4, row.Value);
                Assert.Equal(2, row.Rate);
            }
        }

        [Fact]
        public void ObservableInstrument_HidesTagsItNoLongerReports() {
            using (Meter meter = new Meter(_name))
            using (TelemetryRecorder recorder = Record()) {
                List<string> queues = new List<string> { "a", "b" };
                meter.CreateObservableGauge("depth", () => queues.Select(queue => new Measurement<int>(1, Tag("queue", queue))));
                Assert.Equal(new[] { "queue=a", "queue=b" }, Rows(recorder).Select(row => row.Tags));
                queues.Remove("a");
                Assert.Equal(new[] { "queue=b" }, Rows(recorder).Select(row => row.Tags));
            }
        }

        [Fact]
        public void Filters_ChooseMetersInstrumentsAndSources() {
            using (Meter orders = new Meter(_name + ".Orders"))
            using (Meter noise = new Meter(_name + ".Noise"))
            using (ActivitySource wanted = new ActivitySource(_name + ".Orders"))
            using (ActivitySource unwanted = new ActivitySource(_name + ".Noise"))
            using (TelemetryRecorder recorder = Record(options => {
                options.Meters = options.ActivitySources = _name + ".*;!*.Noise";
                options.Instruments = "order*";
            })) {
                orders.CreateCounter<int>("orders").Add(1);
                orders.CreateCounter<int>("internal").Add(1);
                noise.CreateCounter<int>("orders").Add(1);
                Assert.Equal(1, Assert.Single(Rows(recorder)).Value);
                Assert.True(wanted.HasListeners());
                Assert.False(unwanted.HasListeners());
            }
        }

        [Fact]
        public void DefaultFilters_LeaveOutWhatDotNetReportsAboutItself() {
            using (Meter runtime = new Meter("System." + _name))
            using (Meter framework = new Meter("Microsoft." + _name))
            using (Meter own = new Meter(_name))
            using (ActivitySource client = new ActivitySource("System." + _name))
            using (TelemetryRecorder recorder = new TelemetryRecorder(new ConsoleTelemetryOptions())) {
                recorder.Start();
                Assert.False(runtime.CreateCounter<int>("requests").Enabled);
                Assert.False(framework.CreateCounter<int>("requests").Enabled);
                Assert.True(own.CreateCounter<int>("requests").Enabled);
                Assert.False(client.HasListeners());
            }
        }

        [Fact]
        public void Activities_FormATreeWithErrorsAndBarsWhereTheyRan() {
            using (ActivitySource source = new ActivitySource(_name))
            using (TelemetryRecorder recorder = Record()) {
                DateTime start = DateTime.UtcNow.AddSeconds(-10);
                using (Activity order = source.StartActivity("order")!) {
                    order.SetStartTime(start);
                    Finish(source, "stock", start, 100, null);
                    Finish(source, "payment", start.AddMilliseconds(500), 500, "declined");
                    order.SetEndTime(start.AddMilliseconds(1000));
                }
                recorder.Sample();
                string[] lines = Draw(recorder).Split('\n').SkipWhile(line => !line.Contains("activities")).Skip(1).ToArray();
                Assert.Matches(@"^\S+ order +#+ +1\.0s", lines[0]);
                Assert.Matches(@"^\S+   stock +#+ +100ms", lines[1]);
                Assert.Matches(@"^\S+   payment +#+ +500ms +declined", lines[2]);
                int left = lines[0].IndexOf('#');
                int right = lines[0].LastIndexOf('#');
                Assert.Equal(left, lines[1].IndexOf('#'));
                Assert.InRange(lines[2].IndexOf('#'), (left + right) / 2, (left + right) / 2 + 1);
                Assert.Equal(right, lines[2].LastIndexOf('#'));
            }
        }

        private static void Finish(ActivitySource source, string name, DateTime start, int milliseconds, string? error) {
            using (Activity activity = source.StartActivity(name)!) {
                activity.SetStartTime(start);
                if (error != null) {
                    activity.SetStatus(ActivityStatusCode.Error, error);
                }
                activity.SetEndTime(start.AddMilliseconds(milliseconds));
            }
        }

        [Fact]
        public void Activities_BelowARunningRootShowUnderIt() {
            using (ActivitySource source = new ActivitySource(_name))
            using (TelemetryRecorder recorder = Record()) {
                using (Activity root = source.StartActivity("worker")!) {
                    root.SetStartTime(DateTime.UtcNow.AddSeconds(-30));
                    using (source.StartActivity("step")) { }
                    recorder.Sample();
                    ActivityTrace running = Assert.Single(recorder.Latest.Traces);
                    Assert.Equal(new[] { "worker", "step" }, running.Rows.Select(row => row.Activity.Name));
                    Assert.True(running.Rows[0].Activity.IsRunning);
                }
                recorder.SampleLast(TimeSpan.FromSeconds(20));
                ActivityTrace finished = Assert.Single(recorder.Latest.Traces);
                Assert.Equal(new[] { "worker", "step" }, finished.Rows.Select(row => row.Activity.Name));
                Assert.False(finished.Rows[0].Activity.IsRunning);
            }
        }

        [Fact]
        public void Activities_FailureStaysWhileOthersOverrunTheLog() {
            using (ActivitySource source = new ActivitySource(_name))
            using (TelemetryRecorder recorder = Record(options => options.MaxActivities = 10)) {
                using (Activity root = source.StartActivity("order")!) {
                    root.SetStartTime(DateTime.UtcNow.AddSeconds(-30));
                    Finish(source, "payment", DateTime.UtcNow, 0, "declined");
                    Overrun();
                    recorder.Sample();
                    Assert.Contains("payment", Shown());
                }
                Overrun();
                recorder.SampleLast(TimeSpan.FromSeconds(20));
                // Its root finished and left the log, so it is not shown as if that were still running.
                Assert.Contains("payment", Shown());
                Assert.DoesNotContain(recorder.Latest.Traces.SelectMany(trace => trace.Rows), row => row.Activity.IsRunning);

                void Overrun() {
                    Activity? order = Activity.Current;
                    Activity.Current = null;
                    for (int i = 0; i < 20; i++) {
                        using (source.StartActivity("work")) { }
                    }
                    Activity.Current = order;
                }

                IEnumerable<string> Shown() => recorder.Latest.Traces.SelectMany(trace => trace.Rows).Select(row => row.Activity.Name);
            }
        }

        [Fact]
        public void Distribution_KeepsProportionsAtHighCounts() {
            long[] counts = new long[HistogramBuckets.Count];
            int bucket = HistogramBuckets.IndexOf(1);
            foreach (long unit in new[] { 4000000L, 4000000000L }) {
                counts[bucket] = 2 * unit;
                counts[bucket + 1] = unit;
                Histogram histogram = DistributionView.Build(new Distribution("latency", null, counts, 3 * unit), 2);
                Assert.Equal(2.0, (double)histogram.Counts[0] / histogram.Counts[1], 3);
            }
        }

        [Fact]
        public void Activities_AreBoundedAndTheNewestStay() {
            using (ActivitySource source = new ActivitySource(_name))
            using (TelemetryRecorder recorder = Record(options => {
                options.MaxActivities = 10;
                options.ActivityRows = 100;
            })) {
                Parallel.For(0, 1000, i => {
                    using (source.StartActivity("old")) { }
                });
                for (int i = 0; i < 10; i++) {
                    using (source.StartActivity("new " + i)) { }
                }
                recorder.Sample();
                Assert.Equal(Enumerable.Range(0, 10).Select(i => "new " + i), recorder.Latest.Traces.Select(trace => trace.RootName).OrderBy(name => name, StringComparer.Ordinal));
            }
        }

        [Fact]
        public void SecretsInTagsNamesAndErrors_AreNeverShown() {
            using (Meter meter = new Meter(_name))
            using (ActivitySource source = new ActivitySource(_name))
            using (TelemetryRecorder recorder = Record(summarize: true)) {
                meter.CreateCounter<int>("logins").Add(1, Tag("api_key", "hunter2hunter2"), Tag("db", "Host=a;Password=hunter2"),
                    Tag("password.previous", "hunter2"), Tag("region", "eu"));
                meter.CreateCounter<int>("pins").Add(1, Tag("password.previous", 90210907), Tag("shard", 4));
                using (Activity activity = source.StartActivity("GET https://bob:hunter2@shop.example/")!) {
                    activity.SetTag("http.request.header.authorization", "Bearer hunter2hunter2hunter2");
                    activity.SetTag("user", "bob");
                }
                using (Activity activity = source.StartActivity("connect")!) {
                    activity.SetStatus(ActivityStatusCode.Error, "Login failed for Server=db;Password=hunter2;");
                }
                recorder.Sample();
                string text = Draw(recorder, 200) + TelemetrySummary.Text(recorder.WholeRun(), recorder.ActivityTotals());
                Assert.DoesNotContain("hunter2", text);
                Assert.DoesNotContain("90210907", text);
                Assert.Contains("shard=4", text);
                Assert.Contains("api_key=[REDACTED]", text);
                Assert.Contains("region=eu", text);
                Assert.Contains("user=bob", text);
                Assert.Contains("Login failed for", text);
            }
        }

        [Fact]
        public void SecretsCutByTheLengthLimit_AreNeverShown() {
            string password = new string('p', 3000);
            using (ActivitySource source = new ActivitySource(_name))
            using (TelemetryRecorder recorder = Record()) {
                using (Activity activity = source.StartActivity("GET https://bob:" + password + "@shop.example/")!) {
                    activity.SetTag("target", "https://bob:" + password + "@shop.example/");
                    activity.SetTag("note", "plain " + string.Concat(Enumerable.Repeat("words ", 1000)));
                }
                using (Activity activity = source.StartActivity("connect")!) {
                    activity.SetStatus(ActivityStatusCode.Error, "No answer from https://bob:" + password + "@shop.example/");
                }
                using (source.StartActivity("PUT https://bob:\u001b[31m" + password + "@shop.example/")) { }
                recorder.Sample();
                string text = Draw(recorder, 300);
                Assert.Contains("PUT https", text);
                Assert.DoesNotContain("ppp", text);
                Assert.Contains("GET https", text);
                Assert.Contains("No answer from https", text);
                Assert.Contains("note=plain words words", text);
            }
        }

        private sealed class MeasuredWorker : BackgroundService {
            private readonly string _name;

            public MeasuredWorker(string name) {
                _name = name;
            }

            protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
                using (Meter meter = new Meter(_name))
                using (ActivitySource source = new ActivitySource(_name)) {
                    meter.CreateCounter<int>("orders").Add(41);
                    // Can only be read until the worker stops and disposes the meter.
                    meter.CreateObservableCounter("handled", () => 7);
                    using (source.StartActivity("handle order")) { }
                    try {
                        await Task.Delay(Timeout.Infinite, stoppingToken);
                    } catch (OperationCanceledException) {
                        // Measured while the host stops; the final state still has it.
                        meter.CreateCounter<int>("orders").Add(1);
                    }
                }
            }
        }

        private IHost Build(Action<ConsoleDashboardOptions> configure) {
            HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
            builder.Services.AddHostedService(_ => new MeasuredWorker(_name));
            builder.Services.AddConsoleDashboard(options => {
                options.ShowTelemetry = true;
                options.Telemetry.Meters = options.Telemetry.ActivitySources = _name;
                configure(options);
            });
            return builder.Build();
        }

        [Fact]
        public async Task Dashboard_DrawsTelemetryOnATerminal() {
            using (HeadlessTerminal terminal = new HeadlessTerminal(100, 40))
            using (Terminal.Use(terminal))
            using (IHost host = Build(options => {
                options.Mode = ConsoleDashboardMode.Always;
                options.Telemetry.SampleInterval = TimeSpan.FromMilliseconds(100);
            })) {
                await host.StartAsync();
                terminal.WaitForText("handle order", TimeSpan.FromSeconds(20));
                Assert.Contains("orders", terminal.Snapshot().ToPlainText());
                await host.StopAsync();
                Assert.Matches(@"orders +42 ", terminal.Snapshot().ToPlainText());
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Dashboard_WithoutATerminalWritesNothingOrThePlainSummary(bool summary) {
            RecordingTarget target = new RecordingTarget(TerminalProfile.Fixed(80, 20, ColorDepth.None, GlyphTier.Ascii, OutputMode.Stream));
            using (Terminal.Use(target))
            using (ActivitySource probe = new ActivitySource(_name))
            using (IHost host = Build(options => {
                options.Telemetry.PlainSummary = summary;
                options.Telemetry.SampleInterval = TimeSpan.FromMilliseconds(100);
            })) {
                await host.StartAsync();
                Assert.Equal(summary, probe.HasListeners());
                // The worker starts on the pool; its activity is the last thing it does before waiting.
                Assert.True(!summary || SpinWait.SpinUntil(() => HostedRecorder(host).ActivityTotals().Count > 0
                    && HostedRecorder(host).WholeRun().Any(row => row.Name == "handled"), TimeSpan.FromSeconds(20)));
                await host.StopAsync();
                Assert.False(probe.HasListeners());
            }
            if (summary) {
                Assert.Matches(@"Metrics\s+orders +42\s+handled +7\s+Activities\s+handle order +1 run,", target.Output);
            } else {
                Assert.Equal(string.Empty, target.Output);
            }
        }

        // Interactive, but its output cannot be opened.
        private sealed class BrokenTerminal : ITerminalTarget {
            public string Name => "broken";
            public TerminalProfile Profile { get; } = TerminalProfile.Fixed(80, 20, ColorDepth.None, GlyphTier.Ascii, OutputMode.Interactive);
            public ITheme? Theme => null;
            public ITerminalWriter? Writer => throw new InvalidOperationException("no output");
            public IInputSource? Input => null;
        }

        [Fact]
        public async Task Dashboard_ThatFailsToStartStopsListening() {
            using (Terminal.Use(new BrokenTerminal()))
            using (ActivitySource probe = new ActivitySource(_name))
            using (IHost host = Build(options => options.Mode = ConsoleDashboardMode.Always)) {
                InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartAsync());
                Assert.Equal("no output", error.Message);
                Assert.False(probe.HasListeners());
            }
        }

        // Of the application's own types only value types are formatted; others are shown as their name.
        private readonly struct HangingText {
            private readonly ManualResetEventSlim _go;
            private readonly ManualResetEventSlim? _started;

            public HangingText(ManualResetEventSlim go, ManualResetEventSlim? started = null) {
                _go = go;
                _started = started;
            }

            public override string ToString() {
                _started?.Set();
                _go.Wait();
                return "late";
            }
        }

        [Fact]
        public async Task Dashboard_StopsWhileAnActivityTagHangs() {
            using (HeadlessTerminal terminal = new HeadlessTerminal(100, 40))
            using (Terminal.Use(terminal))
            using (ManualResetEventSlim go = new ManualResetEventSlim())
            using (ManualResetEventSlim started = new ManualResetEventSlim())
            using (ActivitySource source = new ActivitySource(_name))
            using (IHost host = Build(options => {
                options.Mode = ConsoleDashboardMode.Always;
                options.Telemetry.SampleInterval = TimeSpan.FromMilliseconds(100);
            })) {
                ConsoleDashboardService dashboard = host.Services.GetServices<IHostedService>().OfType<ConsoleDashboardService>().Single();
                await dashboard.StartAsync(CancellationToken.None);
                using (Activity activity = source.StartActivity("pay")!) {
                    activity.SetTag("shop", new HangingText(go, started));
                }
                try {
                    Assert.True(started.Wait(TimeSpan.FromSeconds(20)));
                    Task stop = Task.Run(() => dashboard.StopAsync(CancellationToken.None));
                    Assert.Same(stop, await Task.WhenAny(stop, Task.Delay(TimeSpan.FromSeconds(20))));
                    await stop;
                } finally {
                    go.Set();
                }
            }
        }

        // Its output takes nothing until told to, like a pipe nobody reads.
        private sealed class StalledWriter : ITerminalWriter {
            private readonly ManualResetEventSlim _go;

            public StalledWriter(ManualResetEventSlim go) {
                _go = go;
            }

            public bool IsConsole => false;

            public void Write(string text) => _go.Wait();

            public void Flush() => _go.Wait();

            public void Dispose() { }
        }

        private sealed class StalledTerminal : ITerminalTarget {
            public StalledTerminal(ManualResetEventSlim go) {
                Writer = new StalledWriter(go);
            }

            public string Name => "stalled";
            public TerminalProfile Profile { get; } = TerminalProfile.Fixed(80, 20, ColorDepth.None, GlyphTier.Ascii, OutputMode.Stream);
            public ITheme? Theme => null;
            public ITerminalWriter? Writer { get; }
            public IInputSource? Input => null;
        }

        [Fact]
        public async Task PlainSummary_ThatCannotBeWrittenDoesNotHoldUpTheShutdown() {
            using (ManualResetEventSlim go = new ManualResetEventSlim())
            using (Terminal.Use(new StalledTerminal(go)))
            using (Meter meter = new Meter(_name))
            using (IHost host = Build(options => options.Telemetry.PlainSummary = true)) {
                ConsoleDashboardService dashboard = host.Services.GetServices<IHostedService>().OfType<ConsoleDashboardService>().Single();
                await dashboard.StartAsync(CancellationToken.None);
                meter.CreateCounter<int>("orders").Add(3);
                try {
                    Task stop = Task.Run(() => dashboard.StopAsync(new CancellationToken(true)));
                    Assert.Same(stop, await Task.WhenAny(stop, Task.Delay(TimeSpan.FromSeconds(20))));
                    await stop;
                } finally {
                    go.Set();
                }
            }
        }

        [Fact]
        public async Task PlainSummary_IsWrittenWhenTheHostsShutdownTimeIsUsedUp() {
            RecordingTarget target = new RecordingTarget(TerminalProfile.Fixed(80, 20, ColorDepth.None, GlyphTier.Ascii, OutputMode.Stream));
            using (Terminal.Use(target))
            using (Meter meter = new Meter(_name))
            using (IHost host = Build(options => options.Telemetry.PlainSummary = true)) {
                ConsoleDashboardService dashboard = host.Services.GetServices<IHostedService>().OfType<ConsoleDashboardService>().Single();
                await dashboard.StartAsync(CancellationToken.None);
                meter.CreateCounter<int>("orders").Add(3);
                await dashboard.StopAsync(new CancellationToken(true));
                Assert.Matches(@"Metrics\s+orders +3", target.Output);
            }
        }

        [Fact]
        public async Task PlainSummary_WaitsNoLongerThanTheHostForATagValue() {
            RecordingTarget target = new RecordingTarget(TerminalProfile.Fixed(80, 20, ColorDepth.None, GlyphTier.Ascii, OutputMode.Stream));
            using (Terminal.Use(target))
            using (ManualResetEventSlim go = new ManualResetEventSlim())
            using (CancellationTokenSource shutdown = new CancellationTokenSource())
            using (Meter meter = new Meter(_name))
            using (IHost host = Build(options => options.Telemetry.PlainSummary = true)) {
                ConsoleDashboardService dashboard = host.Services.GetServices<IHostedService>().OfType<ConsoleDashboardService>().Single();
                await dashboard.StartAsync(CancellationToken.None);
                meter.CreateCounter<int>("orders").Add(1, Tag("shop", new HangingText(go)));
                try {
                    shutdown.Cancel();
                    Task stop = dashboard.StopAsync(shutdown.Token);
                    Assert.Same(stop, await Task.WhenAny(stop, Task.Delay(TimeSpan.FromSeconds(20))));
                    await stop;
                    Assert.Equal(string.Empty, target.Output);
                } finally {
                    go.Set();
                }
            }
        }

        private static TelemetryRecorder HostedRecorder(IHost host) => host.Services.GetServices<IHostedService>().OfType<ConsoleDashboardService>().Single().Telemetry!;
    }
}
