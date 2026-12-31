using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;

namespace ConsoleMonster.Input {
    /// <summary>
    /// Input from a script, for tests, demos and recordings: <c>Down Down Space "ad.evotec" Enter</c>.
    /// <list type="bullet">
    /// <item>key names as <see cref="KeyChord.Parse"/> accepts them (<c>Ctrl+K</c>, <c>Shift+Tab</c>, <c>F2</c>, <c>?</c>);</item>
    /// <item><c>Down*3</c> repeats a key (at most 10000 times);</item>
    /// <item>quoted text (<c>"text"</c> or <c>'text'</c>) types each character;</item>
    /// <item><c>paste:"text"</c> pastes; <c>resize:80x24</c> resizes; <c>wait:250</c> pauses (milliseconds);</item>
    /// <item>the mouse at zero-based cells: <c>click:12,5</c>, <c>rclick:12,5</c> (right button), <c>dclick:12,5</c>
    /// (double click), <c>move:12,5</c>, <c>wheel:12,5,-3</c> (three notches down; positive is up) and
    /// <c>drag:12,5,30,5</c> (press, move cell by cell, release).</item>
    /// </list>
    /// Reading past the end throws <see cref="InputClosedException"/>, so a test whose script is too short fails instead of hanging.
    /// </summary>
    public sealed class ScriptedInput : IInputSource {
        private const int MaxRepeat = 10000;
        private readonly Queue<Step> _steps = new Queue<Step>();
        private DateTime _waitUntil = DateTime.MinValue;

        /// <summary>Creates a scripted source.</summary>
        /// <param name="script">The script.</param>
        public ScriptedInput(string script) {
            foreach (Step step in Parse(script ?? throw new ArgumentNullException(nameof(script)))) {
                _steps.Enqueue(step);
            }
        }

        /// <summary>Creates a scripted source from events.</summary>
        /// <param name="events">The events.</param>
        public ScriptedInput(IEnumerable<InputEvent> events) {
            foreach (InputEvent e in events ?? throw new ArgumentNullException(nameof(events))) {
                _steps.Enqueue(new Step(e, 0));
            }
        }

        /// <inheritdoc />
        public string Name => "script";

        /// <summary>How many events remain.</summary>
        public int Remaining => _steps.Count;

        /// <summary>
        /// Whether pauses (<c>wait:</c>) really sleep. Off by default so tests run instantly; demos turn it on.
        /// </summary>
        public bool RealTime { get; set; }

        /// <summary>Called for each skipped wait step when <see cref="RealTime"/> is false, before the next input event.
        /// A recording host can use <see cref="Interactive.ScreenCapture.Hold"/> to retain reading pauses without sleeping.</summary>
        public Action<TimeSpan>? SkippedWait { get; set; }

        /// <summary>
        /// When true, a read that does not wait (zero timeout) returns null, so a reader that drains bursts draws a frame
        /// after every scripted event (golden tests of each step).
        /// </summary>
        public bool Paced { get; set; }

        /// <summary>When true, reading past the end returns null (a timeout) instead of throwing.</summary>
        public bool EndsQuietly { get; set; }

        /// <summary>Appends events to the script.</summary>
        /// <param name="script">More script.</param>
        public void Append(string script) {
            foreach (Step step in Parse(script)) {
                _steps.Enqueue(step);
            }
        }

        /// <summary>Queues a bounded wait for visible output before subsequently appended input. Reads return timeouts
        /// while waiting so the application can finish asynchronous work and repaint; this wait also applies when
        /// <see cref="RealTime"/> is false.</summary>
        /// <param name="capture">The application's real screen capture.</param>
        /// <param name="text">The ordinal, case-sensitive text expected in the current frame.</param>
        /// <param name="timeout">Maximum time from the first read of this step.</param>
        public void WaitForOutput(Interactive.ScreenCapture capture, string text, TimeSpan timeout) {
            if (capture == null) { throw new ArgumentNullException(nameof(capture)); }
            if (string.IsNullOrEmpty(text)) { throw new ArgumentException("Expected output cannot be empty.", nameof(text)); }
            if (timeout <= TimeSpan.Zero) { throw new ArgumentOutOfRangeException(nameof(timeout)); }
            _steps.Enqueue(new Step(() => capture.LastFrame?.ToPlainText().IndexOf(text, StringComparison.Ordinal) >= 0, timeout));
        }

        // Input after this waits until the condition is met.
        internal void WaitUntil(Func<bool> ready, TimeSpan timeout) => _steps.Enqueue(new Step(ready, timeout));

        /// <inheritdoc />
        public InputEvent? Read(TimeSpan timeout, CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();
            if (Paced && timeout == TimeSpan.Zero) {
                return null;
            }
            while (true) {
                if (RealTime && DateTime.UtcNow < _waitUntil) {
                    TimeSpan left = _waitUntil - DateTime.UtcNow;
                    if (left > timeout) {
                        Sleep(timeout, cancellationToken);
                        return null;
                    }
                    Sleep(left, cancellationToken);
                }
                if (_steps.Count == 0) {
                    if (EndsQuietly) {
                        Sleep(timeout, cancellationToken);
                        return null;
                    }
                    throw new InputClosedException("The input script ended before the prompt was answered.");
                }
                Step step = _steps.Peek();
                if (step.Ready != null) {
                    long now = Stopwatch.GetTimestamp();
                    if (step.Started.HasValue && (now - step.Started.Value) * 1000.0 / Stopwatch.Frequency >= step.ReadyTimeout.TotalMilliseconds) {
                        throw new TimeoutException("The scripted input did not observe its expected output before the deadline.");
                    }
                    if (step.Ready()) { _steps.Dequeue(); continue; }
                    if (!step.Started.HasValue) { step.Started = now; }
                    double remaining = step.ReadyTimeout.TotalMilliseconds - (now - step.Started.Value) * 1000.0 / Stopwatch.Frequency;
                    if (remaining <= 0) { throw new TimeoutException("The scripted input did not observe its expected output before the deadline."); }
                    double poll = timeout < TimeSpan.Zero ? 50 : Math.Min(50, timeout.TotalMilliseconds);
                    Sleep(TimeSpan.FromMilliseconds(Math.Min(remaining, poll)), cancellationToken);
                    return null;
                }
                _steps.Dequeue();
                if (step.Event == null) {
                    _waitUntil = DateTime.UtcNow + TimeSpan.FromMilliseconds(step.WaitMilliseconds);
                    if (!RealTime) {
                        SkippedWait?.Invoke(TimeSpan.FromMilliseconds(step.WaitMilliseconds));
                        continue;
                    }
                    continue;
                }
                return step.Event;
            }
        }

        private static void Sleep(TimeSpan span, CancellationToken token) {
            if (span <= TimeSpan.Zero) {
                return;
            }
            token.WaitHandle.WaitOne(span);
            token.ThrowIfCancellationRequested();
        }

        /// <summary>Parses a script into events (pauses are dropped).</summary>
        /// <param name="script">The script.</param>
        /// <returns>The events.</returns>
        public static IReadOnlyList<InputEvent> ParseEvents(string script) {
            List<InputEvent> events = new List<InputEvent>();
            foreach (Step step in Parse(script)) {
                if (step.Event != null) {
                    events.Add(step.Event);
                }
            }
            return events;
        }

        internal static List<Step> Parse(string script) {
            List<Step> steps = new List<Step>();
            int i = 0;
            while (i < script.Length) {
                char c = script[i];
                if (char.IsWhiteSpace(c)) {
                    i++;
                    continue;
                }
                if (c == '"' || c == '\'') {
                    string text = ReadQuoted(script, ref i);
                    foreach (char t in text) {
                        steps.Add(new Step(t == '\n' ? InputEvent.Press(ConsoleKey.Enter) : InputEvent.Character(t), 0));
                    }
                    continue;
                }
                int start = i;
                while (i < script.Length && !char.IsWhiteSpace(script[i])) {
                    if (script[i] == ':' && i + 1 < script.Length && (script[i + 1] == '"' || script[i + 1] == '\'')) {
                        break;
                    }
                    i++;
                }
                string token = script.Substring(start, i - start);
                if (token.Equals("paste:", StringComparison.OrdinalIgnoreCase) || (token.Equals("paste", StringComparison.OrdinalIgnoreCase) && i < script.Length && script[i] == ':')) {
                    if (i < script.Length && script[i] == ':') {
                        i++;
                    }
                    steps.Add(new Step(InputEvent.Paste(ReadQuoted(script, ref i)), 0));
                    continue;
                }
                if (token.StartsWith("wait:", StringComparison.OrdinalIgnoreCase)) {
                    steps.Add(new Step(null, int.Parse(token.Substring(5), CultureInfo.InvariantCulture)));
                    continue;
                }
                if (token.StartsWith("resize:", StringComparison.OrdinalIgnoreCase)) {
                    string[] size = token.Substring(7).Split('x');
                    steps.Add(new Step(InputEvent.Resized(int.Parse(size[0], CultureInfo.InvariantCulture), int.Parse(size[1], CultureInfo.InvariantCulture)), 0));
                    continue;
                }
                if (TryPointer(token, steps)) {
                    continue;
                }
                int repeat = 1;
                int star = token.LastIndexOf('*');
                if (star > 0 && star < token.Length - 1 && int.TryParse(token.Substring(star + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count)) {
                    // Scripts also arrive from the debug socket and the browser host; a repeat must not exhaust memory.
                    if (count > MaxRepeat) { throw new FormatException("A key repeats at most " + MaxRepeat.ToString(CultureInfo.InvariantCulture) + " times."); }
                    repeat = count;
                    token = token.Substring(0, star);
                }
                KeyChord chord = KeyChord.Parse(token);
                InputEvent e = chord.IsCharacter ? InputEvent.Character(chord.Char) : chord.Key == ConsoleKey.Spacebar && chord.Modifiers == KeyModifiers.None
                    ? InputEvent.Character(' ')
                    : InputEvent.Press(chord.Key, chord.Modifiers);
                for (int r = 0; r < repeat; r++) {
                    steps.Add(new Step(e, 0));
                }
            }
            return steps;
        }

        // click:C,R  rclick:C,R  dclick:C,R  move:C,R  wheel:C,R,N  drag:C1,R1,C2,R2 (zero-based cells).
        private static bool TryPointer(string token, List<Step> steps) {
            int colon = token.IndexOf(':');
            if (colon <= 0) { return false; }
            string verb = token.Substring(0, colon).ToLowerInvariant();
            int arity = verb == "wheel" ? 3 : verb == "drag" ? 4 : verb == "click" || verb == "rclick" || verb == "dclick" || verb == "move" ? 2 : 0;
            if (arity == 0) { return false; }
            string[] parts = token.Substring(colon + 1).Split(',');
            if (parts.Length != arity) { throw new FormatException("'" + token + "' needs " + arity.ToString(CultureInfo.InvariantCulture) + " comma-separated numbers."); }
            int[] n = new int[arity];
            for (int p = 0; p < arity; p++) {
                if (!int.TryParse(parts[p], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n[p]) || (p != 2 || verb != "wheel") && n[p] < 0) {
                    throw new FormatException("'" + token + "' has an invalid number.");
                }
            }
            void Add(InputEvent e) => steps.Add(new Step(e, 0));
            switch (verb) {
                case "click":
                case "rclick":
                    int button = verb == "click" ? 1 : 3;
                    Add(InputEvent.Mouse(n[0], n[1], button, true));
                    Add(InputEvent.Mouse(n[0], n[1], button, false));
                    break;
                case "dclick":
                    for (int r = 0; r < 2; r++) {
                        Add(InputEvent.Mouse(n[0], n[1], 1, true));
                        Add(InputEvent.Mouse(n[0], n[1], 1, false));
                    }
                    break;
                case "move":
                    Add(InputEvent.Pointer(n[0], n[1], MouseAction.Move));
                    break;
                case "wheel":
                    if (n[2] == 0 || n[2] < -100 || n[2] > 100) { throw new FormatException("'" + token + "' moves the wheel 1 to 100 notches."); }
                    for (int r = 0; r < Math.Abs(n[2]); r++) {
                        Add(InputEvent.Pointer(n[0], n[1], MouseAction.Wheel, wheelDelta: Math.Sign(n[2])));
                    }
                    break;
                default:
                    int distance = Math.Max(Math.Abs(n[2] - n[0]), Math.Abs(n[3] - n[1]));
                    if (distance > 1000) { throw new FormatException("'" + token + "' drags at most 1000 cells."); }
                    Add(InputEvent.Mouse(n[0], n[1], 1, true));
                    for (int s = 1; s <= distance; s++) {
                        int column = n[0] + (int)Math.Round((n[2] - n[0]) * (double)s / distance, MidpointRounding.AwayFromZero);
                        int row = n[1] + (int)Math.Round((n[3] - n[1]) * (double)s / distance, MidpointRounding.AwayFromZero);
                        Add(InputEvent.Pointer(column, row, MouseAction.Move, heldButtons: 1));
                    }
                    Add(InputEvent.Mouse(n[2], n[3], 1, false));
                    break;
            }
            return true;
        }

        private static string ReadQuoted(string script, ref int i) {
            if (i >= script.Length || (script[i] != '"' && script[i] != '\'')) {
                throw new FormatException("Expected quoted text at position " + i.ToString(CultureInfo.InvariantCulture) + ".");
            }
            char quote = script[i++];
            StringBuilder sb = new StringBuilder();
            while (i < script.Length && script[i] != quote) {
                if (script[i] == '\\' && i + 1 < script.Length) {
                    char next = script[i + 1];
                    sb.Append(next == 'n' ? '\n' : next == 't' ? '\t' : next);
                    i += 2;
                    continue;
                }
                sb.Append(script[i++]);
            }
            i++;
            return sb.ToString();
        }

        /// <inheritdoc />
        public void Dispose() {
        }

        internal sealed class Step {
            public Step(Func<bool> ready, TimeSpan timeout) { Ready = ready; ReadyTimeout = timeout; }
            public Step(InputEvent? e, int wait) {
                Event = e;
                WaitMilliseconds = wait;
            }

            public InputEvent? Event { get; }

            public int WaitMilliseconds { get; }
            public Func<bool>? Ready { get; }
            public TimeSpan ReadyTimeout { get; }
            public long? Started { get; set; }
        }
    }
}
