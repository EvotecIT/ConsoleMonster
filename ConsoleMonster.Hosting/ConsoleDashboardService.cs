using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Widgets;
using Microsoft.Extensions.Hosting;

namespace ConsoleMonster.Hosting {
    /// <summary>
    /// Shows the dashboard while the host runs: it starts first and stops last, draws the header, the services and the
    /// log as an inline live view, and leaves the final state in the scrollback. Without an interactive terminal (output
    /// redirected, CI, a Windows service or daemon) it draws nothing and the host runs as usual.
    /// </summary>
    internal sealed class ConsoleDashboardService : IHostedService, IDisposable {
        private static readonly TimeSpan ShortestInterval = TimeSpan.FromMilliseconds(100);
        private static readonly TimeSpan LongestInterval = TimeSpan.FromHours(1);
        private static readonly TimeSpan FinalSampleTimeout = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan SummaryTimeout = TimeSpan.FromSeconds(1);

        private readonly ConsoleDashboardTracker _tracker;
        private readonly ConsoleDashboardOptions _options;
        private readonly IHostEnvironment? _environment;
        private LiveSession? _session;
        private Timer? _ticker;
        private TelemetryRecorder? _telemetry;
        private Timer? _sampler;

        public ConsoleDashboardService(ConsoleDashboardTracker tracker, ConsoleDashboardOptions options, IHostEnvironment? environment = null) {
            _tracker = tracker;
            _options = options;
            _environment = environment;
        }

        /// <summary>What records the telemetry while the host runs, or null.</summary>
        internal TelemetryRecorder? Telemetry => _telemetry;

        /// <summary>Whether the dashboard should draw here.</summary>
        internal static bool ShouldShow(ConsoleDashboardMode mode, TerminalProfile profile, bool userInteractive) {
            switch (mode) {
                case ConsoleDashboardMode.Never:
                    return false;
                case ConsoleDashboardMode.Always:
                    return profile.Mode == OutputMode.Interactive;
                default:
                    return profile.Mode == OutputMode.Interactive && userInteractive;
            }
        }

        public Task StartAsync(CancellationToken cancellationToken) {
            bool show = ShouldShow(_options.Mode, Terminal.GetCurrentProfile(), Environment.UserInteractive);
            try {
                if (_options.ShowTelemetry && (show || _options.Telemetry.PlainSummary)) {
                    StartTelemetry(!show);
                }
                if (show) {
                    Show();
                }
            } catch {
                // The host doesn't stop a service that failed to start, so nothing else would end the listeners.
                Close();
                throw;
            }
            return Task.CompletedTask;
        }

        private void Show() {
            string title = _options.Title ?? _environment?.ApplicationName ?? "Application";
            HeaderBar header = new HeaderBar(title) {
                Subtitle = _environment?.EnvironmentName,
                ShowElapsed = true,
                HeaderRight = "ctrl+c stops"
            };
            List<IWidget> parts = new List<IWidget> { header };
            if (_options.ShowServices) {
                parts.Add(new ServicesView(_tracker));
            }
            if (_telemetry != null) {
                TelemetryRecorder telemetry = _telemetry;
                parts.Add(new Prioritized(new TelemetrySection(() => telemetry.Latest, _options.Telemetry), 1, TelemetrySection.SmallestPart));
            }
            if (_options.ShowLog) {
                // The live log counts time from the start (mm:ss); lines printed above the dashboard (exceptions) and the
                // scrollback use the clock. The rule says which is which.
                string started = Presenters.PresentationOptions.ReferenceNow().ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
                parts.Add(new Rule("[muted]log · times since " + started + "[/]"));
                parts.Add(new LogRegion("log") { PreferredHeight = Math.Max(1, _options.LogHeight) });
            }
            // On a short terminal the telemetry shrinks, then leaves whole, before the log and the services are cut.
            LiveSession session = new LiveSession(new Rows(parts.ToArray()) { DropByPriority = _telemetry != null }, new LiveSessionOptions {
                Mode = LiveMode.Inline,
                PrintFinalState = _options.KeepFinalState,
                // Ctrl+C belongs to the host: it stops the application, which stops the dashboard last.
                HandleCancelKey = false
            });
            // Cleans up after itself when it fails.
            session.Start();
            _session = session;
            _tracker.Session = session;
            _tracker.Changed += Redraw;
            // Elapsed times and the clock move on even when nothing reports.
            _ticker = new Timer(_ => Redraw(), null, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(500));
        }

        public async Task StopAsync(CancellationToken cancellationToken) {
            TelemetryRecorder? telemetry = _telemetry;
            if (telemetry != null) {
                // The last measurements, so the final state is the real one. Reading observable instruments runs the
                // application's callbacks; one that hangs does not hold up the shutdown.
                await Task.WhenAny(Task.Run(() => telemetry.SampleLast(FinalSampleTimeout)), Task.Delay(FinalSampleTimeout)).ConfigureAwait(false);
            }
            bool shown = _session != null;
            Close();
            if (telemetry != null && !shown) {
                // Formats tag values, which can be the application's own value types, so one that hangs ends with the host's shutdown
                // time. A service that used that time up first leaves a second, enough for any other summary.
                Task<string> summary = Task.Run(() => TelemetrySummary.Text(telemetry.WholeRun(), telemetry.ActivityTotals()));
                await Task.WhenAny(summary, Task.WhenAll(Task.Delay(SummaryTimeout), Task.Delay(Timeout.Infinite, cancellationToken))).ConfigureAwait(false);
                if (!summary.IsCompleted) {
                    return;
                }
                string text = await summary.ConfigureAwait(false);
                if (text.Length > 0) {
                    Terminal.Write(TextBlock.Plain(text));
                }
            }
        }

        public void Dispose() => Close();

        private void StartTelemetry(bool summarize) {
            _telemetry = new TelemetryRecorder(_options.Telemetry, summarize);
            _telemetry.Start();
            // Also when nobody watches: a meter disposed before the host stops can only be read while it is there.
            TimeSpan interval = _options.Telemetry.SampleInterval;
            if (interval < ShortestInterval || interval > LongestInterval) {
                interval = interval < ShortestInterval ? ShortestInterval : LongestInterval;
            }
            _sampler = new Timer(state => ((TelemetryRecorder)state!).Sample(), _telemetry, interval, interval);
        }

        private void Redraw() => _session?.Invalidate();

        private void Close() {
            _ticker?.Dispose();
            _ticker = null;
            _sampler?.Dispose();
            _sampler = null;
            _telemetry?.Dispose();
            _telemetry = null;
            _tracker.Changed -= Redraw;
            LiveSession? session = _session;
            _session = null;
            if (session != null) {
                session.Invalidate();
                session.Stop();
                session.Dispose();
            }
            _tracker.Session = null;
        }
    }
}
