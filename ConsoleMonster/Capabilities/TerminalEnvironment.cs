using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ConsoleMonster.Interop;
using ConsoleMonster.Output;

namespace ConsoleMonster.Capabilities {

    /// <summary>An immutable snapshot of the process inputs used by capability detection.</summary>
    public sealed class TerminalEnvironment {

        /// <summary>Creates a snapshot, copying variables with the platform's name comparison.</summary>
        /// <param name="environmentVariables">Environment variables; absent entries behave as empty strings.</param>
        /// <param name="isOutputRedirected">Whether stdout is redirected.</param>
        /// <param name="isWindows">Whether the host is Windows.</param>
        /// <param name="windowsBuild">Windows build number, or zero when unknown.</param>
        /// <param name="isConsoleHandle">Whether GetConsoleMode succeeded for stdout.</param>
        /// <param name="virtualTerminalEnabled">Result of enabling VT, or null when not attempted.</param>
        /// <param name="consoleFontFace">Console font face, if available.</param>
        /// <param name="consoleFontIsRaster">Whether the font is raster.</param>
        /// <param name="windowWidth">Visible columns, or zero when unavailable.</param>
        /// <param name="windowHeight">Visible rows, or zero when unavailable.</param>
        /// <param name="isInputRedirected">Whether standard input is redirected.</param>
        public TerminalEnvironment(IReadOnlyDictionary<string, string>? environmentVariables = null,
            bool isOutputRedirected = false, bool isWindows = false, int windowsBuild = 0,
            bool isConsoleHandle = false, bool? virtualTerminalEnabled = null,
            string? consoleFontFace = null, bool consoleFontIsRaster = false,
            int windowWidth = 0, int windowHeight = 0, bool isInputRedirected = false)
            : this(false, environmentVariables, isOutputRedirected, isWindows, windowsBuild, isConsoleHandle,
                  virtualTerminalEnabled, consoleFontFace, consoleFontIsRaster, windowWidth, windowHeight, isInputRedirected) { }

        internal TerminalEnvironment(bool highContrast, IReadOnlyDictionary<string, string>? environmentVariables = null,
            bool isOutputRedirected = false, bool isWindows = false, int windowsBuild = 0,
            bool isConsoleHandle = false, bool? virtualTerminalEnabled = null,
            string? consoleFontFace = null, bool consoleFontIsRaster = false,
            int windowWidth = 0, int windowHeight = 0, bool isInputRedirected = false) {
            Dictionary<string, string> copy = new Dictionary<string, string>(isWindows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            if (environmentVariables != null) {
                foreach (KeyValuePair<string, string> entry in environmentVariables) {
                    copy[entry.Key] = entry.Value;
                }
            }
            EnvironmentVariables = new ReadOnlyDictionary<string, string>(copy);
            IsOutputRedirected = isOutputRedirected;
            IsWindows = isWindows;
            WindowsBuild = windowsBuild;
            IsConsoleHandle = isConsoleHandle;
            VirtualTerminalEnabled = virtualTerminalEnabled;
            ConsoleFontFace = consoleFontFace;
            ConsoleFontIsRaster = consoleFontIsRaster;
            WindowWidth = windowWidth;
            WindowHeight = windowHeight;
            IsInputRedirected = isInputRedirected;
            HighContrast = highContrast;
        }

        /// <summary>Copied environment variables, case-insensitive on Windows.</summary>
        public IReadOnlyDictionary<string, string> EnvironmentVariables { get; }

        /// <summary>Whether stdout is redirected.</summary>
        public bool IsOutputRedirected { get; }

        /// <summary>Whether the host is Windows.</summary>
        public bool IsWindows { get; }

        /// <summary>Windows build, or zero when unknown.</summary>
        public int WindowsBuild { get; }

        /// <summary>Whether GetConsoleMode succeeded for stdout.</summary>
        public bool IsConsoleHandle { get; }

        /// <summary>Result of enabling VT, or null when not attempted.</summary>
        public bool? VirtualTerminalEnabled { get; }

        /// <summary>Console font face, when available.</summary>
        public string? ConsoleFontFace { get; }

        /// <summary>Whether the console font is raster.</summary>
        public bool ConsoleFontIsRaster { get; }

        /// <summary>Visible columns, or zero when unavailable.</summary>
        public int WindowWidth { get; }

        /// <summary>Visible rows, or zero when unavailable.</summary>
        public int WindowHeight { get; }
        /// <summary>Whether standard input is redirected.</summary>
        public bool IsInputRedirected { get; }

        /// <summary>Whether the Windows system High Contrast setting is enabled in this snapshot.</summary>
        public bool HighContrast { get; }

        // The console output code page at capture, or zero when unknown. Redirected Windows output is written in it.
        internal int OutputCodePage { get; private set; }

        // Whether stdout is a file on disk. A CI log arrives through a pipe, so a file there is one that something else reads.
        internal bool IsOutputFile { get; private set; }

        internal TerminalEnvironment WithOutputFile(bool isFile) {
            var copy = (TerminalEnvironment)MemberwiseClone();
            copy.IsOutputFile = isFile;
            return copy;
        }

        internal TerminalEnvironment WithOutputCodePage(int codePage) {
            var copy = (TerminalEnvironment)MemberwiseClone();
            copy.OutputCodePage = codePage;
            return copy;
        }

        /// <summary>Captures real process inputs, enabling Windows VT output without changing code pages.</summary>
        /// <returns>A snapshot for deterministic detection.</returns>
        public static TerminalEnvironment Capture() {
            bool windows = WindowsConsole.IsWindows;
            Dictionary<string, string> variables = CaptureVariables(windows);
            bool redirected = true;
            bool inputRedirected = true;
            try {
                redirected = Console.IsOutputRedirected;
            } catch (Exception) {
                // Hosts without a console use the conservative stream path.
            }
            try { inputRedirected = Console.IsInputRedirected; } catch (Exception) { }
            IntPtr handle = WindowsConsole.StandardOutput;
            bool console = WindowsConsole.TryGetMode(handle, out uint mode);
            bool? vt = console ? DetectionOutputMode.Enable(handle, mode) : (bool?)null;
            WindowsConsole.TryGetFont(handle, out string? face, out bool raster);
            TerminalSize.TryGet(out int width, out int height);
            return new TerminalEnvironment(WindowsAccessibility.HighContrastEnabled(), variables, redirected, windows, WindowsConsole.BuildNumber(), console, vt, face, raster, width, height, inputRedirected)
                .WithOutputCodePage(StreamEncoding.CurrentCodePage()).WithOutputFile(redirected && StandardOutputFile.IsFile(handle));
        }

        /// <summary>The environment of a terminal that is not the process's standard output (see <see cref="ControllingTerminal"/>).</summary>
        /// <param name="handle">The console output handle on Windows, else zero.</param>
        /// <param name="width">The window's columns, or zero when unknown.</param>
        /// <param name="height">The window's rows, or zero when unknown.</param>
        /// <returns>The environment. Input counts as redirected, so nothing is asked of the terminal through standard input.</returns>
        internal static TerminalEnvironment CaptureTerminal(IntPtr handle, int width, int height) {
            bool windows = WindowsConsole.IsWindows;
            bool console = WindowsConsole.TryGetMode(handle, out uint mode);
            bool? vt = console ? DetectionOutputMode.Enable(handle, mode) : (bool?)null;
            WindowsConsole.TryGetFont(handle, out string? face, out bool raster);
            return new TerminalEnvironment(WindowsAccessibility.HighContrastEnabled(), CaptureVariables(windows), false, windows, WindowsConsole.BuildNumber(), console, vt, face, raster, width, height, true);
        }

        private static Dictionary<string, string> CaptureVariables(bool windows) {
            Dictionary<string, string> variables = new Dictionary<string, string>(windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables()) {
                if (entry.Key is string key && entry.Value is string value) {
                    variables[key] = value;
                }
            }
            // The user's settings file and this process's settings stand in for the variables they correspond to.
            ConsoleSettings.Overlay(variables);
            return variables;
        }
    }
}
