using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using ConsoleMonster.Interop;
using ConsoleMonster.Output;

namespace ConsoleMonster.Input {
    /// <summary>Reads an exclusively leased Unix TTY through the shared VT decoder and restores its exact saved mode.</summary>
    internal sealed class UnixKeyInput : IDisposable {
        private readonly IntPtr _saved;
        private readonly int _descriptor;
        private readonly Decoder _utf8 = new UTF8Encoding(false).GetDecoder();
        private readonly byte[] _byte = new byte[1];
        private readonly char[] _chars = new char[Encoding.UTF8.GetMaxCharCount(1)];
        private readonly List<InputEvent> _events = new List<InputEvent>();
        private VtInputDecoder _decoder = new VtInputDecoder { IgnoreBackgroundReplies = true };
        private readonly Stopwatch _quiet = new Stopwatch();
        private readonly TerminalGuard _guard;
        // Held while the mode changes, so a signal waits for a change in progress instead of ending the process halfway.
        private readonly object _modeGate = new object();
        private volatile bool _active;
        private bool _ending;
        // Set when more input was already waiting behind a carriage return: a line feed there belongs to the same pasted
        // line ending. It outlives a prompt that ended on that carriage return.
        private static bool _returnPending;
        private bool _suspended;
        private bool _disposed;
        private bool _cancelKeyProcessing;

        private UnixKeyInput(int descriptor, IntPtr saved) {
            _descriptor = descriptor;
            _saved = saved;
            // A signal that ends the process during a prompt must not leave the shell in raw mode.
            _guard = new TerminalGuard(() => {
                lock (_modeGate) { _ending = true; RestoreMode(); }
            }, false);
        }

        internal static UnixKeyInput? TryOpen(int source = 0) {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && !RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) { return null; }
            int descriptor = UnixInputNative.Duplicate(source);
            if (descriptor < 0) { return null; }
            if (!UnixInputNative.CanWait(descriptor)) {
                UnixInputNative.Close(descriptor);
                return null;
            }
            IntPtr saved = Marshal.AllocHGlobal(UnixInputNative.AttributesCapacity);
            Marshal.Copy(new byte[UnixInputNative.AttributesCapacity], 0, saved, UnixInputNative.AttributesCapacity);
            if (UnixInputNative.GetAttributes(descriptor, saved) == 0) { return new UnixKeyInput(descriptor, saved); }
            Marshal.FreeHGlobal(saved);
            UnixInputNative.Close(descriptor);
            return null;
        }

        /// <summary>
        /// Reads the next event. Bytes are taken one at a time and only until they make an event, so whatever was typed or
        /// pasted after it stays in the terminal's own queue for the next prompt, the script or the shell.
        /// </summary>
        internal InputEvent? Read(TimeSpan timeout, CancellationToken cancellationToken) {
            if (_disposed) { throw new ObjectDisposedException(nameof(UnixKeyInput)); }
            if (!_active) {
                // Until now the terminal itself turned Enter into a line feed, so one that waits is a key of its own.
                _decoder.AfterReturn = false;
                Activate();
            }
            Stopwatch wait = Stopwatch.StartNew();
            do {
                cancellationToken.ThrowIfCancellationRequested();
                if (_events.Count > 0) {
                    InputEvent next = _events[0];
                    _events.RemoveAt(0);
                    return next;
                }
                // Waiting bytes are read past the timeout, so a sequence that has arrived is one event even for a caller that
                // only polls. The margin keeps a long paste from holding up a caller that also draws.
                if (wait.Elapsed >= timeout + ReadAhead) { return null; }
                if (UnixInputNative.PendingInput.TryDequeue(out byte pending)) {
                    Decode(pending);
                    continue;
                }
                if (UnixInputNative.Ready(_descriptor)) {
                    long count = UnixInputNative.Read(_descriptor, _byte, new UIntPtr(1)).ToInt64();
                    if (count == 0) { throw new InputClosedException(ClosedMessage()); }
                    if (count < 0) {
                        if (Marshal.GetLastWin32Error() == 4) { continue; }
                        throw new InputClosedException(ClosedMessage());
                    }
                    Decode(_byte[0]);
                    continue;
                }
                if (_decoder.HasPending && _quiet.ElapsedMilliseconds >= 50) {
                    _decoder.Flush(_events);
                    if (_events.Count > 0) { continue; }
                }
                if (wait.Elapsed >= timeout) { return null; }
                cancellationToken.WaitHandle.WaitOne(10);
            } while (true);
        }

        private static readonly TimeSpan ReadAhead = TimeSpan.FromMilliseconds(50);

        private void Decode(byte value) {
            // A line feed some time after a carriage return is Ctrl+J, a key of its own.
            if (_quiet.ElapsedMilliseconds >= 50) { _decoder.AfterReturn = false; }
            _quiet.Restart();
            bool sameLineEnding = value == '\n' && _returnPending;
            _returnPending = value == '\r' && (!UnixInputNative.PendingInput.IsEmpty || UnixInputNative.Ready(_descriptor));
            if (sameLineEnding) { _decoder.AfterReturn = false; return; }
            _byte[0] = value;
            int length = _utf8.GetChars(_byte, 0, 1, _chars, 0, false);
            if (length > 0) { _decoder.Feed(new string(_chars, 0, length), _events); }
        }

        internal void Suspend() {
            if (_disposed) { throw new ObjectDisposedException(nameof(UnixKeyInput)); }
            _suspended = true;
            RestoreMode();
        }

        /// <summary>Restores the saved mode if a nested read reactivated a suspended input.</summary>
        internal void RestoreSuspendedMode() {
            if (!_disposed && _suspended) { Suspend(); }
        }

        /// <summary>Lets the TTY deliver SIGINT while a live runner reads its other keys.</summary>
        internal void EnableCancelKeyProcessing() {
            if (_disposed) { throw new ObjectDisposedException(nameof(UnixKeyInput)); }
            _cancelKeyProcessing = true;
            Activate();
        }

        internal void Resume() {
            if (_disposed) { throw new ObjectDisposedException(nameof(UnixKeyInput)); }
            _events.Clear();
            _decoder = new VtInputDecoder { IgnoreBackgroundReplies = true };
            _utf8.Reset();
            _quiet.Reset();
            Activate(true);
            _suspended = false;
        }

        /// <summary>Applies the leased mode before callbacks or rendering, preserving queued input unless resuming from work.</summary>
        internal void Activate(bool discardInput = false) {
            IntPtr raw = Marshal.AllocHGlobal(UnixInputNative.AttributesCapacity);
            try {
                byte[] attributes = new byte[UnixInputNative.AttributesCapacity];
                Marshal.Copy(_saved, attributes, 0, attributes.Length);
                Marshal.Copy(attributes, 0, raw, attributes.Length);
                UnixInputNative.MakeRaw(raw);
                if (_cancelKeyProcessing) {
                    int localOffset = RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? 24 : 12;
                    byte signalFlag = RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? (byte)0x80 : (byte)1;
                    Marshal.WriteByte(raw, localOffset, (byte)(Marshal.ReadByte(raw, localOffset) | signalFlag));
                }
                // cfmakeraw also disables output processing. Keep output exactly as the caller configured it.
                int outputOffset = RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? 8 : 4;
                int outputSize = outputOffset;
                for (int i = 0; i < outputSize; i++) { Marshal.WriteByte(raw, outputOffset + i, attributes[outputOffset + i]); }
                // TCSAFLUSH is 2 on both supported ABIs: resume discards input typed while work owned the console.
                lock (_modeGate) {
                    // The process is ending and the terminal is already restored; a prompt that is still waiting must not undo that.
                    if (_ending) { return; }
                    if (UnixInputNative.SetAttributes(_descriptor, discardInput ? 2 : 0, raw) != 0) { throw new InputClosedException(ClosedMessage()); }
                    if (!_active) { BracketPastes(true); }
                    _active = true;
                    // Ctrl+C raises a signal only as its plain control byte, so a run that relies on the signal keeps the basic keys.
                    if (_cancelKeyProcessing) { EnhancedKeyboard.Disable(); }
                    else { EnhancedKeyboard.Enable(_descriptor); }
                }
            } finally { Marshal.FreeHGlobal(raw); }
        }

        private static string ClosedMessage() => Localization.LabelText.Get("Input.Closed");

        private void RestoreMode() {
            lock (_modeGate) {
                if (!_active) { return; }
                try {
                    EnhancedKeyboard.Disable();
                    BracketPastes(false);
                    Restore();
                } finally { _active = false; }
            }
        }

        // With bracketed paste the terminal marks where a paste starts and ends, so a pasted line break is text and does not
        // answer the question. Written to the terminal that input comes from; one opened read-only simply keeps plain pastes.
        private void BracketPastes(bool enabled) {
            if (Environment.GetEnvironmentVariable("TERM") == "dumb") { return; }
            byte[] sequence = Encoding.ASCII.GetBytes(enabled ? "\u001b[?2004h" : "\u001b[?2004l");
            UnixInputNative.Write(_descriptor, sequence, new UIntPtr((uint)sequence.Length));
        }

        private void Restore() {
            int result;
            do { result = UnixInputNative.SetAttributes(_descriptor, 0, _saved); }
            while (result != 0 && Marshal.GetLastWin32Error() == 4);
            if (result != 0) { throw new InputClosedException(ClosedMessage()); }
        }

        public void Dispose() {
            if (_disposed) { return; }
            _disposed = true;
            try {
                RestoreMode();
            } finally {
                // Waits for a signal handler that is already restoring, before the saved mode is freed.
                _guard.Dispose();
                Marshal.FreeHGlobal(_saved);
                UnixInputNative.Close(_descriptor);
            }
        }
    }
}
