using System;
using System.IO;
using System.Threading;
using ConsoleMonster.Interactive;
using ConsoleMonster.Live;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.TestHost {
    /// <summary>Programs a Unix PTY parent signals or types ahead into: an open view that never ends by itself, and prompts in a row.</summary>
    internal static class UnixTerminalLifetimeProbe {
        internal static int Run(string scenario, string resultPath) {
            switch (scenario) {
                case "live":
                    using (LiveSession session = new LiveSession(new TextBlock("PROBE_READY"), new LiveSessionOptions { Mode = LiveMode.FullScreen })) {
                        session.Start();
                        Thread.Sleep(Timeout.Infinite);
                    }
                    return 0;
                case "handled":
                case "handled-first":
                    // A program that takes the signal and stops in its own time, with its handler added after or before the
                    // terminal's cleanup.
                    if (scenario == "handled") { new Output.TerminalGuard(() => { }, false).Dispose(); }
                    using (ManualResetEventSlim stopping = new ManualResetEventSlim())
#if !NETFRAMEWORK
                    using (System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM, context => { context.Cancel = true; stopping.Set(); }))
                    using (System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGHUP, context => { context.Cancel = true; stopping.Set(); }))
#endif
                    using (LiveSession session = new LiveSession(new TextBlock("PROBE_READY"), new LiveSessionOptions { Mode = LiveMode.FullScreen })) {
                        session.Start();
                        stopping.Wait();
                        Thread.Sleep(200);
                        // The view still owns the screen while the host shuts down.
                        return session.CanOverlay ? 0 : 3;
                    }
                case "app":
                    ConsoleApp.Run(new TextBlock("PROBE_READY"));
                    return 0;
                case "prompt":
                    new SelectPrompt<string>("PROBE_READY", new[] { "one", "two" }).Show();
                    return 0;
                case "answers":
                    string first = new TextPrompt("First").Show();
                    string second = new TextPrompt("Second").Show();
                    string third = Console.ReadLine() ?? string.Empty;
                    File.WriteAllLines(resultPath, new[] { first, second, third });
                    return 0;
                default:
                    throw new ArgumentException("Unknown scenario " + scenario);
            }
        }
    }
}
