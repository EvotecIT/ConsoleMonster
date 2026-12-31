using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using ConsoleMonster.Export;

namespace ConsoleMonster.Sessions {
    /// <summary>
    /// Records a child terminal to local asciicast v2. Raw input is forwarded but never stored, so password input
    /// remains private when applications disable echo. Secret patterns are applied to output before disk writes.
    /// </summary>
    public sealed partial class SessionRecorder : IDisposable {
        private readonly object _gate = new object();
        private readonly object _lifetime = new object();
        private readonly object _inputGate = new object();
        private readonly SessionCastWriter _writer;
        private readonly SessionRecordingOptions _options;
        private IPseudoTerminal? _terminal;
        private Thread? _reader;
        private Exception? _readError;
        private volatile bool _disposed;
        private volatile bool _stopping;
        private bool _captureEnabled = true;
        private VtScreen? _terminalScreen;
        private readonly List<string> _terminalReplies = new List<string>();

        // Demo setup still reaches its readiness observer but never the recording.
        internal void SetCaptureEnabled(bool enabled) {
            lock (_gate) {
                if (enabled && !_captureEnabled) { _writer.ResumeCapture(); }
                _captureEnabled = enabled;
            }
        }

        private SessionRecorder(SessionRecordingOptions options, Action<string>? output) {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            options.Validate();
            _captureEnabled = options.CaptureInitiallyEnabled;
            Output = output;
            _writer = new SessionCastWriter(options, options.InProcess ? "in-process output only" : RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "ConPTY" : "openpty");
            try {
                if (!options.InProcess) {
                    _terminal = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                        ? (IPseudoTerminal)new WindowsPseudoTerminal(options) : new UnixPseudoTerminal(options);
                }
                if (_terminal != null) {
                    if (options.RespondToCursorQueries && !RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
                        _terminalScreen = new VtScreen(options.Width, options.Height, keepScrollback: false) { TerminalResponse = _terminalReplies.Add };
                    }
                    _reader = new Thread(ReadOutput) { IsBackground = true, Name = "ConsoleMonster recording output" };
                    _reader.Start();
                }
            } catch { _terminal?.Dispose(); _writer.Dispose(); throw; }
        }

        /// <summary>Starts a recorded child process, or a labelled capture sink for a PowerShell host adapter.</summary>
        public static SessionRecorder Start(SessionRecordingOptions options, Action<string>? output = null) => new SessionRecorder(options, output);
        /// <summary>The local cast file.</summary>
        public string Path => _writer.Path;
        /// <summary>The capture mode, also stored in the cast header and sidecar.</summary>
        public string Mode => _writer.Mode;
        internal bool InProcess => _options.InProcess;
        /// <summary>Whether capture reached its configured byte cap.</summary>
        public bool LimitReached => _writer.LimitReached;
        /// <summary>Whether the child exited or Stop was called.</summary>
        public bool HasExited => _stopping || (_terminal?.HasExited ?? _disposed);
        /// <summary>Child exit code; available after WaitForExit.</summary>
        public int ExitCode { get; private set; }
        /// <summary>Whether the recorded child sent Stop-ConsoleRecording.</summary>
        public bool StopRequested => _writer.StopRequested;
        /// <summary>Live unredacted terminal output, with private recording controls consumed. Subscribers must not persist it.</summary>
        public event Action<string>? Output;

        private void ReadOutput() {
            Decoder decoder = new UTF8Encoding(false).GetDecoder();
            byte[] bytes = new byte[8192]; char[] chars = new char[Encoding.UTF8.GetMaxCharCount(8192)];
            try {
                while (true) {
                    int count = _terminal!.Read(bytes);
                    if (count <= 0) { break; }
                    int length = decoder.GetChars(bytes, 0, count, chars, 0, false);
                    string text = new string(chars, 0, length);
                    string visible;
                    string[] replies;
                    lock (_gate) {
                        visible = _captureEnabled ? _writer.Append(text) : text;
                        // Model mutations remain atomic with Resize; reply collection performs no terminal I/O.
                        _terminalScreen?.Feed(text);
                        replies = _terminalReplies.Count == 0 ? Array.Empty<string>() : _terminalReplies.ToArray();
                        _terminalReplies.Clear();
                    }
                    ObserveOutput(visible);
                    if (_writer.StopRequested) { _stopping = true; _terminal.Stop(); }
                    if (visible.Length > 0) { Output?.Invoke(visible); }
                    // A child that does not read replies cannot hold the recorder state lock or withhold this output.
                    foreach (string response in replies) { RespondToCursorQuery(response); }
                }
            } catch (IOException) when (_stopping || (_terminal?.HasExited ?? true)) {
                // A closed PTY is EOF, including Windows broken-pipe on child exit.
            } catch (Exception error) { _readError = error; _stopping = true; _terminal?.Stop(); }
            finally { lock (_observationGate) { _outputFinished = true; Monitor.PulseAll(_observationGate); } }
        }

        /// <summary>Forwards UTF-8 input without recording it. Applications control password echo through the PTY.</summary>
        public void SendInput(string input) {
            if (_disposed) { throw new ObjectDisposedException(nameof(SessionRecorder)); }
            if (_terminal == null) { throw new InvalidOperationException("The in-process adapter has no terminal input."); }
            lock (_inputGate) { _terminal.Write(Encoding.UTF8.GetBytes(input ?? throw new ArgumentNullException(nameof(input)))); }
        }
        /// <summary>Resizes the child terminal and records the new dimensions.</summary>
        public void Resize(int width, int height) {
            if (width < 2 || height < 2 || width > 1000 || height > 1000 || (long)width * height > 250000) { throw new ArgumentOutOfRangeException(nameof(width)); }
            lock (_gate) {
                if (_disposed) { throw new ObjectDisposedException(nameof(SessionRecorder)); }
                _terminal?.Resize(width, height);
                _terminalScreen?.ResizeAroundCursor(width, height);
                _writer.Resize(width, height);
            }
        }
        /// <summary>Adds a chapter without printing it to the terminal.</summary>
        public void AddMarker(string label) { lock (_gate) { _writer.Marker(label ?? throw new ArgumentNullException(nameof(label))); } }
        /// <summary>Adds an export hold without waiting during capture. A label also starts a chapter.</summary>
        public void AddMarker(TimeSpan hold, string? label = null) { lock (_gate) { _writer.Marker(label ?? string.Empty, hold, null, label != null); } }
        /// <summary>Records the reading pace for subsequent exported output.</summary>
        public void SetPace(RecordingPace pace) { lock (_gate) { _writer.Marker(string.Empty, TimeSpan.Zero, pace, false); } }
        /// <summary>Writes PowerShell host output into an explicitly selected in-process recording.</summary>
        public void CapturePowerShellOutput(string text) => CaptureOutput(text);

        /// <summary>Writes hosted VT output into an explicitly selected in-process recording, before any terminal transport
        /// can coalesce repaints. This does not capture input, start a child or intercept Console writes.</summary>
        /// <param name="text">Output emitted by the host, including VT sequences and recording markers.</param>
        public void CaptureOutput(string text) {
            if (!_options.InProcess) { throw new InvalidOperationException("Only an in-process recording can submit output."); }
            if (text == null) { throw new ArgumentNullException(nameof(text)); }
            lock (_gate) { if (_disposed) { throw new ObjectDisposedException(nameof(SessionRecorder)); } _writer.Append(text); }
        }
        /// <summary>Waits for the child, drains its output, and finalizes both local files. Cancellation stops the owned child.</summary>
        public void WaitForExit(CancellationToken cancellationToken = default) => WaitForExitCore(null, cancellationToken);

        /// <summary>Waits for the child and optionally sends Ctrl+C after the given time from process startup.
        /// Drains output and stops only the owned child on timeout or cancellation.</summary>
        public void WaitForExitWithInterrupt(TimeSpan interruptAfter, CancellationToken cancellationToken = default) => WaitForExitCore(interruptAfter, cancellationToken);

        private void WaitForExitCore(TimeSpan? interruptAfter, CancellationToken cancellationToken) {
            if (interruptAfter < TimeSpan.Zero) { throw new ArgumentOutOfRangeException(nameof(interruptAfter)); }
            if (_terminal == null) { return; }
            Stopwatch wait = Stopwatch.StartNew();
            try {
                while (!_terminal.HasExited && !_stopping) {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (wait.Elapsed > _options.Timeout || SessionExpired) { throw new TimeoutException("The recorded child exceeded its configured timeout."); }
                    if (interruptAfter.HasValue && !Interrupted && _sessionClock.Elapsed >= interruptAfter.Value) {
                        try {
                            SendBoundedInput("\u0003", cancellationToken, _options.Timeout - wait.Elapsed);
                            Interrupted = true;
                        } catch (Exception error) when ((error is IOException || error is System.ComponentModel.Win32Exception)
                            && (_stopping || _writer.StopRequested || _terminal.HasExited) && _readError == null) {
                            // A naturally completed child no longer needs the scheduled interrupt. Scripted input stays strict.
                            cancellationToken.ThrowIfCancellationRequested();
                            if (wait.Elapsed > _options.Timeout || SessionExpired) { throw new TimeoutException("The recorded child exceeded its configured timeout."); }
                        }
                    }
                    Thread.Sleep(20);
                }
                ExitCode = _writer.StopRequested ? 0 : _terminal.ExitCode;
            } finally { Dispose(); }
            if (_readError != null) { throw new IOException("Reading the recorded terminal failed.", _readError); }
        }
        /// <summary>Stops the owned child and finalizes the recording. Does not affect other terminals.</summary>
        public void Stop() { _stopping = true; Dispose(); }
        /// <summary>Creates the private OSC chapter control for a child shell to write to its output.</summary>
        public static string MarkerSequence(string label) => SessionCastWriter.ControlPrefix + "marker;" + Convert.ToBase64String(Encoding.UTF8.GetBytes(label ?? throw new ArgumentNullException(nameof(label)))) + "\a";
        /// <summary>Private OSC export-hold control for any recorded child script. A label also starts a chapter.</summary>
        public static string MarkerSequence(TimeSpan hold, string? label = null) => SessionCastWriter.ControlPrefix + "timeline;" + Convert.ToBase64String(Encoding.UTF8.GetBytes(SessionMarkerData.Write(label ?? string.Empty, hold, null, label != null))) + "\a";
        /// <summary>Private OSC stop control for the recorded child shell.</summary>
        public static string StopSequence => SessionCastWriter.ControlPrefix + "stop\a";
        /// <summary>Stops and disposes this recorder's transport and files.</summary>
        public void Dispose() {
            if (_reader == Thread.CurrentThread) {
                // A subscriber may request Stop while handling live output. The waiting/calling thread performs
                // teardown after this callback returns, so ConPTY can keep draining on its reader thread.
                _stopping = true; _terminal?.Stop(); return;
            }
            lock (_lifetime) { Finish(); }
        }
        private void Finish() {
            if (_disposed) { return; }
            _stopping = true;
            _terminal?.Stop();
            // Closing ConPTY must happen concurrently with the output reader, which drains its final writes.
            _terminal?.Complete();
            if (_reader != null && _reader != Thread.CurrentThread && !_reader.Join(TimeSpan.FromSeconds(10))) {
                bool finished;
                if (_terminal is WindowsPseudoTerminal windows) {
                    // ConPTY shutdown may leave a synchronous pipe read pending. Disposal alone cannot
                    // unblock it, especially on .NET Framework. Repeat cancellation to cover a read
                    // starting between its cancellation check and the native call; keep the pipe alive.
                    Stopwatch abort = Stopwatch.StartNew();
                    do { windows.CancelRead(); finished = _reader.Join(20); }
                    while (!finished && abort.Elapsed < TimeSpan.FromSeconds(2));
                } else { _terminal?.Dispose(); finished = _reader.Join(TimeSpan.FromSeconds(2)); }
                if (!finished) { throw new IOException("The recording output reader did not finish."); }
            }
            _terminal?.Dispose();
            lock (_gate) { if (!_disposed) { _writer.Dispose(); _disposed = true; } }
        }
    }
}
