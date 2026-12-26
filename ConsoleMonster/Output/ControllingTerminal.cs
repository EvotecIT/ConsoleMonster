using System;
using System.IO;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Input;
using ConsoleMonster.Interop;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Output {
    /// <summary>
    /// The terminal the process was started from, opened by name (<c>/dev/tty</c>, or the Windows console). It lets a command
    /// ask a question while its standard streams carry data: <c>$(cmon pick)</c>, or a list piped in.
    /// </summary>
    internal sealed class ControllingTerminal : IConsoleDriver, IDisposable {
        private const string UnixPath = "/dev/tty";
        private readonly int _descriptor = -1;
        private readonly IntPtr _windowsInput;
        private readonly IntPtr _windowsOutput;
        private readonly uint _windowsOutputMode;
        private readonly ITerminalWriter _writer;
        private readonly IInputSource _input;
        private bool _disposed;

        private ControllingTerminal(int descriptor, ITerminalWriter writer, UnixKeyInput input) {
            _descriptor = descriptor;
            _writer = writer;
            _input = new ConsoleKeyInput(input, ReadSize);
            Profile = Detect();
        }

        private ControllingTerminal(IntPtr input, IntPtr output, uint outputMode, ITerminalWriter writer, WindowsConsoleInput source) {
            _windowsInput = input;
            _windowsOutput = output;
            _windowsOutputMode = outputMode;
            _writer = writer;
            _input = source;
            Profile = Detect();
        }

        /// <summary>Opens the terminal, or returns null when the process has none (a service, a job, a detached process).</summary>
        /// <returns>The terminal, or null.</returns>
        internal static ControllingTerminal? TryOpen() => WindowsConsole.IsWindows ? TryOpenWindows() : TryOpenUnix();

        private static ControllingTerminal? TryOpenUnix() {
            int descriptor = -1;
            UnixKeyInput? input = null;
            StreamTerminalWriter? writer = null;
            try {
                descriptor = UnixInputNative.OpenTerminal(UnixPath);
                if (descriptor < 0) { return null; }
                input = UnixKeyInput.TryOpen(descriptor);
                if (input == null) { return null; }
                writer = new StreamTerminalWriter(new FileStream(UnixPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite), true) { IsProcessTerminal = true };
                // Before anything is drawn, as on Windows: a key pressed as the question appears belongs to it, Ctrl+C included.
                input.Activate();
                var terminal = new ControllingTerminal(descriptor, writer, input);
                descriptor = -1;
                input = null;
                writer = null;
                return terminal;
            } catch (Exception ex) when (ex is IOException || ex is InputClosedException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is DllNotFoundException) {
                return null;
            } finally {
                writer?.Dispose();
                input?.Dispose();
                if (descriptor >= 0) { UnixInputNative.Close(descriptor); }
            }
        }

        private static ControllingTerminal? TryOpenWindows() {
            IntPtr input = WindowsConsole.OpenConsole("CONIN$");
            IntPtr output = WindowsConsole.OpenConsole("CONOUT$");
            // The size callback outlives this method, which clears "output" when the terminal takes it over.
            IntPtr screen = output;
            WindowsConsoleInput? source = null;
            try {
                if (!WindowsConsole.TryGetMode(output, out uint mode)) { return null; }
                source = WindowsConsoleInput.TryOpen(input, () => WindowsConsole.TryGetSize(screen, out int width, out int height) ? new[] { width, height } : null);
                if (source == null) { return null; }
                var terminal = new ControllingTerminal(input, output, mode, new ConsoleHandleWriter(output), source);
                input = IntPtr.Zero;
                output = IntPtr.Zero;
                source = null;
                return terminal;
            } finally {
                source?.Dispose();
                WindowsConsole.Close(input);
                WindowsConsole.Close(output);
            }
        }

        /// <inheritdoc />
        public string Name => "controlling terminal";

        /// <inheritdoc />
        public TerminalProfile Profile { get; }

        /// <inheritdoc />
        public ITheme? Theme => null;

        /// <inheritdoc />
        public ITerminalWriter? Writer => _writer;

        /// <inheritdoc />
        public IInputSource? Input => _input;

        /// <inheritdoc />
        public bool TryGetWindow(out int left, out int top, out int width, out int height) {
            if (_windowsOutput != IntPtr.Zero) { return WindowsConsole.TryGetWindow(_windowsOutput, out left, out top, out width, out height); }
            left = 0;
            top = 0;
            return UnixTerminalSize.TryGet(_descriptor, out width, out height);
        }

        private int[]? ReadSize() => TryGetWindow(out _, out _, out int width, out int height) ? new[] { width, height } : null;

        private TerminalProfile Detect() {
            int[]? size = ReadSize();
            return new CapabilityDetector(TerminalEnvironment.CaptureTerminal(_windowsOutput, size?[0] ?? 0, size?[1] ?? 0)).Detect();
        }

        /// <summary>Gives the terminal back as it was found.</summary>
        public void Dispose() {
            if (_disposed) { return; }
            _disposed = true;
            try {
                _input.Dispose();
                _writer.Dispose();
            } finally {
                if (_descriptor >= 0) { UnixInputNative.Close(_descriptor); }
                if (_windowsOutput != IntPtr.Zero) {
                    WindowsConsole.TrySetMode(_windowsOutput, _windowsOutputMode);
                    WindowsConsole.Close(_windowsOutput);
                    WindowsConsole.Close(_windowsInput);
                }
            }
        }
    }
}
