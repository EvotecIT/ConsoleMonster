using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Interop;
using ConsoleMonster.Output;

namespace ConsoleMonster.Sessions {
    /// <summary>
    /// Runs a shell on a terminal of its own that passes everything on to this one, and keeps the text of the last command in
    /// memory. The shell reads it back over a private channel. Nothing is written to disk and input is never kept.
    /// </summary>
    internal static class RecordedShell {
        /// <summary>Runs the shell until it exits.</summary>
        /// <param name="options">The shell to start; its size is the terminal's.</param>
        /// <param name="lineLimit">How many screen rows to keep of one command.</param>
        /// <param name="cancellation">Stops the shell.</param>
        /// <returns>The shell's exit code.</returns>
        internal static int Run(SessionRecordingOptions options, int lineLimit, CancellationToken cancellation) {
            if (Console.IsInputRedirected || Console.IsOutputRedirected) { throw new InvalidOperationException("A recorded shell needs a terminal: input and output must not be redirected."); }
            if (Terminal.ConsoleOwner != null) { throw new InvalidOperationException("A live view is using this terminal. Start the recorded shell when it has finished."); }
            TerminalProfile profile = Terminal.GetCurrentProfile();
            if (!TerminalSize.TryGet(out int width, out int height) || width < 2 || height < 2) { width = profile.Width; height = profile.Height; }
            options.Width = width;
            options.Height = height;
            // The shell draws on this terminal in the end, so it should see its real name.
            string? term = Environment.GetEnvironmentVariable("TERM");
            if (!string.IsNullOrEmpty(term) && !options.Environment.ContainsKey("TERM")) { options.Environment["TERM"] = term; }
            string secret = Guid.NewGuid().ToString("N");
            ShellTranscript transcript = new ShellTranscript(secret, width, height, lineLimit);
            using (ShellOutputServer server = new ShellOutputServer(secret, transcript)) {
                options.Environment[ShellOutputClient.Variable] = server.Address;
                options.Validate();
                using (ITerminalWriter output = TerminalWriterFactory.Create(profile))
                using (WindowsOutputModeScope.Activate(output))
                using (IPseudoTerminal terminal = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                    ? (IPseudoTerminal)new WindowsPseudoTerminal(options) : new UnixPseudoTerminal(options)) {
                    Action<string> write = text => { output.Write(text); output.Flush(); };
                    TerminalRelay relay = new TerminalRelay(terminal, text => transcript.Accept(text, write)) { Resizing = transcript.Resize };
                    try { return relay.Run(width, height, cancellation); }
                    finally { write(transcript.Restore()); }
                }
            }
        }
    }
}
