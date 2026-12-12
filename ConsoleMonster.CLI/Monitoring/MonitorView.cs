using System;
using System.Collections.Generic;
using System.Threading;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Commands;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;

namespace ConsoleMonster.CLI.Monitoring {
    internal static class MonitorView {
        internal static Option<bool> Once() => new Option<bool>("--once") {
            Description = "Print one snapshot. Redirected output always uses this mode."
        };

        internal static bool CanWatch(TerminalProfile profile) =>
            profile.IsLive && !profile.IsOutputRedirected && !profile.IsContinuousIntegration &&
            InteractiveOptions.Default.ResolveMode() == InteractionMode.Rich;

        internal static void Show(string title, bool once, Func<IReadOnlyList<ProcessSnapshot>, IWidget> render, CancellationToken token) {
            if (once || !CanWatch(Terminal.GetCurrentProfile())) {
                Terminal.Write(render(ProcessSnapshot.Read(token)));
                return;
            }

            ConsoleWatch.Run(_ => render(ProcessSnapshot.Read(token)), new WatchOptions {
                Title = title + "   [muted]Ctrl+C to stop[/]",
                Differences = true,
                PollInterval = TimeSpan.FromSeconds(2),
                Session = new LiveSessionOptions {
                    Mode = LiveMode.FullScreen, HandleCancelKey = false, CaptureConsole = false,
                    PrintFinalState = false, TaskbarProgress = false
                }
            }, token);
        }
    }
}
