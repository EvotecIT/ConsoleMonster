using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using ConsoleMonster.Interop;
using ConsoleMonster.Output;

namespace ConsoleMonster.Input {
    /// <summary>
    /// The kitty keyboard protocol on the terminal the keys come from. Terminals that speak it report Shift+Enter, Ctrl+Enter,
    /// Ctrl+I and Escape as keys of their own instead of the bytes they share with Enter, Tab and a sequence start.
    /// </summary>
    /// <remarks>
    /// The terminal keeps one stack of keyboard modes for the main screen and one for the alternate screen, so a view that
    /// switches screens reports it here and each screen gets exactly one push and one pop. The sequences go to the input
    /// descriptor, never through the output writer: a recording must not switch the keyboard of the terminal it is played in.
    /// </remarks>
    internal static class EnhancedKeyboard {
        // Disambiguate keys (1) and report the shifted and US-layout key as well (4), so Ctrl+C works on a Cyrillic layout.
        private const string Push = "\u001b[>5u";
        private const string Pop = "\u001b[<u";
        private static readonly object Gate = new object();
        private static int _descriptor = -1;
        private static bool _wanted;
        private static bool _alternate;
        private static bool _mainPushed;
        private static bool _alternatePushed;

        /// <summary>Turns the protocol on while an input reads the terminal, if the terminal is known to speak it.</summary>
        internal static void Enable(int descriptor) {
            if (!IsSupported(Environment.GetEnvironmentVariable)) { return; }
            lock (Gate) {
                if (_descriptor < 0) { _descriptor = UnixInputNative.Duplicate(descriptor); }
                _wanted = _descriptor >= 0;
                Update();
            }
        }

        /// <summary>Gives the keyboard back; the other screen's mode follows when the view returns to it.</summary>
        internal static void Disable() {
            lock (Gate) {
                _wanted = false;
                Update();
            }
        }

        /// <summary>A view is about to switch to the main screen, whose keyboard modes are separate.</summary>
        internal static void LeavingAlternateScreen(ITerminalWriter writer) {
            if (!WritesToTerminal(writer)) { return; }
            lock (Gate) {
                if (_alternatePushed && Send(Pop)) { _alternatePushed = false; }
            }
        }

        /// <summary>A view switched the screen and flushed the switch.</summary>
        internal static void ScreenChanged(ITerminalWriter writer, bool alternate) {
            if (!WritesToTerminal(writer)) { return; }
            lock (Gate) {
                _alternate = alternate;
                Update();
            }
        }

        private static void Update() {
            ref bool pushed = ref _mainPushed;
            if (_alternate) { pushed = ref _alternatePushed; }
            // A mode the terminal did not take stays recorded as it was, so the next change of screen or input tries again.
            if (pushed != _wanted && _descriptor >= 0 && Send(_wanted ? Push : Pop)) { pushed = _wanted; }
            if (!_wanted && !_mainPushed && !_alternatePushed) { Release(); }
        }

        private static void Release() {
            if (_descriptor >= 0) { UnixInputNative.Close(_descriptor); }
            _descriptor = -1;
            _mainPushed = _alternatePushed = false;
        }

        // False when the terminal did not take the whole sequence. A signal or a full queue only delays it.
        private static bool Send(string sequence) {
            byte[] bytes = Encoding.ASCII.GetBytes(sequence);
            for (int attempt = 0; attempt < 20; attempt++) {
                int written = (int)UnixInputNative.Write(_descriptor, bytes, new UIntPtr((uint)bytes.Length));
                if (written >= bytes.Length) { return true; }
                if (written > 0) {
                    byte[] rest = new byte[bytes.Length - written];
                    Array.Copy(bytes, written, rest, 0, rest.Length);
                    bytes = rest;
                    continue;
                }
                int error = Marshal.GetLastWin32Error();
                // EINTR, and EAGAIN on Linux and macOS.
                if (error != 4 && error != 11 && error != 35) {
                    // The terminal is gone or never took writes: there is no mode left to give back.
                    Release();
                    return false;
                }
                Thread.Sleep(2);
            }
            return false;
        }

        private static bool WritesToTerminal(ITerminalWriter writer) => writer is Sessions.RecordingTeeWriter tee ? WritesToTerminal(tee.Inner) : writer is StreamTerminalWriter { IsProcessTerminal: true };

        /// <summary>
        /// Whether the terminal takes the sequences. Only terminals known to speak the protocol, or to skip it while it is
        /// turned off in their settings, are asked: an older terminal can read them as "restore the cursor". Multiplexers
        /// name the outer terminal in the environment and don't pass the protocol on.
        /// </summary>
        internal static bool IsSupported(Func<string, string?> environment) {
            string Get(string name) => (environment(name) ?? string.Empty).Trim();
            switch (Get("CONSOLEMONSTER_KEYBOARD").ToLowerInvariant()) {
                case "enhanced": return true;
                case "basic": return false;
            }
            string term = Get("TERM").ToLowerInvariant();
            if (term == "dumb" || Get("TMUX").Length > 0 || Get("STY").Length > 0 || Get("ZELLIJ").Length > 0) { return false; }
            foreach (string name in new[] { "kitty", "ghostty", "alacritty", "foot", "wezterm", "rio" }) {
                if (term == name || term == "xterm-" + name || term.StartsWith(name + "-", StringComparison.Ordinal)) { return true; }
            }
            switch (Get("TERM_PROGRAM").ToLowerInvariant()) {
                case "iterm.app": case "wezterm": case "ghostty": case "vscode": case "warpterminal": case "rio": return true;
            }
            return Get("KITTY_WINDOW_ID").Length > 0 || Get("ALACRITTY_WINDOW_ID").Length > 0 || Get("WT_SESSION").Length > 0;
        }
    }
}
