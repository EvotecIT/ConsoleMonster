using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Host;
using System.Management.Automation.Language;
using System.Threading;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Highlighting;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;
using Size = ConsoleMonster.Layout.Size;

namespace ConsoleMonster.PowerShell {
    /// <summary>The debugger's screen: source, variables, call stack, breakpoints, output and an expression line over one session.</summary>
    internal sealed class DebuggerScreen {
        // A step normally ends within this time, so the screen goes straight to the next line instead of flashing "running".
        private static readonly TimeSpan StepWait = TimeSpan.FromMilliseconds(250);
        private readonly DebugTarget _target;
        private readonly DebugSessionOptions _options;
        private readonly PSHost _host;
        private readonly ITextHighlighter _highlighter = new PowerShellHighlighter();
        private readonly SourceView _source = new SourceView("Source");
        private readonly TreeSelect _variables = new TreeSelect("Variables", new ObjectExplorer(new Dictionary<string, object>())) { TypeToFilter = false, Find = true, Border = BoxStyle.None, EmptyText = "None in this scope", MarksFocus = false };
        private readonly Outline _stack = new Outline("CallStack");
        private readonly Outline _points = new Outline("BreakpointList");
        private readonly LogViewport _output = new LogViewport("Output") { ShowElapsed = false, Border = BoxStyle.None };
        private readonly TextInput _expression = new TextInput("Expression") { Border = BoxStyle.None, Placeholder = "Run an expression while the script is stopped" };
        private readonly AppDialogs _dialogs = new AppDialogs();
        private readonly AppState _state = new AppState();
        private readonly List<DebugBreakpoint> _breakpoints;
        private readonly Dictionary<string, string> _texts = new Dictionary<string, string>(PathComparer);
        private readonly Dictionary<string, SortedSet<int>> _statements = new Dictionary<string, SortedSet<int>>(PathComparer);
        // By call, so revealing a value in one call of a function does not show the same variable of another.
        private readonly Dictionary<InvocationInfo, HashSet<string>> _revealed = new Dictionary<InvocationInfo, HashSet<string>>();
        private readonly List<string> _history = new List<string>();
        private readonly Queue<DebugQuestion> _questions = new Queue<DebugQuestion>();
        private readonly List<KeyBinding> _letterKeys = new List<KeyBinding>();
        private DebugSession _session;
        private DebugStop? _stop;
        private DebugFrame? _frame;
        // The call whose variables are on the screen. It follows _frame once they have been read.
        private DebugFrame? _variablesFrame;
        private volatile bool _shown;
        private string? _shownPath;
        private int _historyAt;
        private bool _stopOnError;
        private bool _readingVariables;
        private bool _abandoned;
        private bool _started;
        // Nodes open at the last stop, kept while nothing is shown.
        private string[]? _open;

        internal DebuggerScreen(DebugTarget target, DebugSessionOptions options, IEnumerable<DebugBreakpoint> breakpoints, bool stopOnError, PSHost host) {
            _target = target;
            _options = options;
            _host = host;
            _stopOnError = stopOnError;
            _breakpoints = breakpoints.ToList();
            _texts[target.Path] = target.Text;
            _session = NewSession();
            _source.MarginClicked += line => Later(() => ToggleBreakpoint(line));
            _stack.Opened += (_, item) => Later(() => OpenFrame(_stack.SelectedIndex));
            _points.Opened += (_, item) => Later(() => OpenBreakpoint(_points.SelectedIndex));
            _variables.Loader = (node, open) => { _session.ReadMembers(node, RevealedIn(_variablesFrame), open); WaitFor(() => false, onlyOnce: true); };
            _variables.Bindings.Add(new KeyBinding("open/close", _variables.Toggle, new KeyChord(ConsoleKey.Enter)) { Order = 20 });
            _variables.Bindings.Add(new KeyBinding("reveal", Reveal, new KeyChord('r')) { Available = () => ReferenceEquals(_variablesFrame, _frame) && (_variables.Selected.IsMasked || _variables.Selected.Revealed), Order = 21 });
            _points.Bindings.Add(new KeyBinding("on/off", () => ChangeSelected(point => new DebugBreakpoint(point.Path, point.Line, point.Condition, !point.Enabled)), new KeyChord(ConsoleKey.Spacebar)) { Order = 20 });
            _points.Bindings.Add(new KeyBinding("remove", () => ChangeSelected(_ => null), new KeyChord(ConsoleKey.Delete), new KeyChord('x')) { Order = 21 });
            _expression.Bindings.Add(new KeyBinding("run", Evaluate, new KeyChord(ConsoleKey.Enter)) { Order = 1 });
            _expression.Bindings.Add(new KeyBinding("earlier", () => Recall(-1), new KeyChord(ConsoleKey.UpArrow)) { Order = 20 });
            _expression.Bindings.Add(new KeyBinding("later", () => Recall(1), new KeyChord(ConsoleKey.DownArrow)) { InFooter = false });
            _expression.Bindings.Add(new KeyBinding("source", () => { if (_expression.Value.Length > 0) { _expression.Value = string.Empty; } else { _source.Focus(); } }, new KeyChord(ConsoleKey.Escape)) { Order = 21 });
        }

        private static StringComparer PathComparer => Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        internal DebugSession Session => _session;
        /// <summary>Whether a call that could not be interrupted was left behind.</summary>
        internal bool Abandoned => _abandoned;

        /// <summary>The source with its breakpoints, for output that nobody can interact with.</summary>
        internal static IWidget Listing(DebugTarget target, IEnumerable<DebugBreakpoint> breakpoints) {
            CodeView code = new CodeView(target.Text, new PowerShellHighlighter()) { Title = target.Title, LineNumbers = true };
            foreach (DebugBreakpoint breakpoint in breakpoints) { code.HighlightLines(breakpoint.Line); }
            return code;
        }

        internal void Run(InteractiveOptions interactive, bool mouse, CancellationToken cancellationToken) {
            ConsoleAppOptions options = new ConsoleAppOptions {
                Interactive = interactive, Mouse = mouse, Dialogs = _dialogs, ProcessEvents = _ => Tick(),
                MinimumWidth = 50, MinimumHeight = 14, ReflowBelow = 1,
                Keys = new AppHostKeys { Exit = null, CancelAction = null, Palette = null, Actions = null }
            };
            AddKeys(options.KeyBindings);
            int width = interactive.ResolveProfile().Width;
            _session.OutputWidth = Math.Max(20, width - 9);
            ShowSource(_target.Path, 0);
            _source.SelectedLine = _target.FirstLine;
            ShowBreakpoints();
            try { ConsoleApp.Run(Layout(), _state, options, cancellationToken); }
            finally { if (!_session.Close(TimeSpan.FromSeconds(2))) { _abandoned = true; } }
            _session.Pump();
        }

        private DebugSession NewSession() {
            DebugSession session = new DebugSession(_target, _options, _host) { Output = (text, level) => _output.Write(text, level) };
            session.Paused += OnPaused;
            // An expression such as c or v ran the script on, so wait for the next stop as the keys do.
            session.Resumed += () => Later(Wait);
            session.Ended += ClearStop;
            session.Asked += _questions.Enqueue;
            session.VariablesRead += read => {
                // A slow read can end after its stop, or after another frame was opened.
                if (!ReferenceEquals(read.Frame, _frame)) { return; }
                // Something may have been revealed or hidden while it ran.
                string[] revealed = RevealedIn(read.Frame);
                foreach (ExplorerNode node in read.Root.Children.Concat(read.Expanded.SelectMany(parent => parent.Children))) { node.Revealed = revealed.Contains(node.Path); }
                _variables.SetRoot(read.Root, read.Expanded);
                _variablesFrame = read.Frame;
                _readingVariables = false;
                Changed();
            };
            return session;
        }

        private IWidget Layout() {
            Tabs lists = new Tabs("Lists").Add("Call stack", _stack).Add("Breakpoints", _points);
            Splitter side = new Splitter(Pane("Variables", _variables), lists) { Vertical = true, Ratio = 0.55, Key = "SideSplit" };
            Splitter top = new Splitter(Pane(() => _shownPath == null ? "Source" : _target.NameOf(_shownPath), _source), side) { Ratio = 0.6, Key = "SourceSplit" };
            Rows bottom = new Rows().Add(new PaneTitle(() => "Output", _output), LayoutSize.Fixed(1)).Add(_output, LayoutSize.Fraction()).Add(_expression, LayoutSize.Fixed(1));
            return new Window(new Rows().Add(new AppBinding(_ => Header()), LayoutSize.Fixed(1))
                .Add(new Splitter(top, bottom) { Vertical = true, Ratio = 0.68, Key = "OutputSplit" }, LayoutSize.Fraction()), () => _shown = true);
        }

        private static IWidget Pane(string title, InputControl content) => Pane(() => title, content);
        private static IWidget Pane(Func<string> title, InputControl content) => new Rows().Add(new PaneTitle(title, content), LayoutSize.Fixed(1)).Add(content, LayoutSize.Fraction());

        private HeaderBar Header() {
            string detail;
            StatusKind status;
            switch (_session.State) {
                case DebugState.Running:
                    status = StatusKind.Running;
                    detail = _session.Progress ?? "Running";
                    break;
                case DebugState.Paused when _session.Evaluating:
                    status = StatusKind.Running;
                    detail = "Running the expression";
                    break;
                case DebugState.Paused:
                    status = _stop?.Reason == DebugStopReason.Error ? StatusKind.Fail : StatusKind.Warn;
                    detail = "Stopped at line " + Number(_stop?.Frames[0].Line ?? 0) + Because();
                    break;
                case DebugState.Finished:
                    status = StatusKind.Pass;
                    detail = "Finished" + (_session.ExitCode is int code ? " with exit code " + Number(code) : "");
                    break;
                case DebugState.Failed: status = StatusKind.Fail; detail = "Failed: " + FirstLine(_session.Failure?.ToString()); break;
                default: status = StatusKind.Skip; detail = "Stopped before the end"; break;
            }
            return new HeaderBar("Debugger") { Subtitle = Markup.Escape(_target.Title), Status = status, Detail = Markup.Escape(detail) };
        }

        private string Because() {
            switch (_stop?.Reason) {
                case DebugStopReason.Breakpoint: return ": breakpoint";
                case DebugStopReason.Error: return ": " + FirstLine(_stop.Message);
                case DebugStopReason.Pause: return ": paused";
                default: return "";
            }
        }

        private static string FirstLine(string? text) => (text ?? "error").Trim().Split('\n')[0].TrimEnd('\r');
        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        // The letters are the ones PowerShell's own debugger prompt uses.
        private void AddKeys(IList<KeyBinding> keys) {
            void Add(string label, Action action, int order, string shown, Func<bool>? available, params KeyChord[] chords) {
                KeyBinding binding = new KeyBinding(label, action, chords) { Order = order, KeyText = shown, Available = available, InFooter = false };
                _letterKeys.Add(binding);
                _letterNames[binding] = shown;
                keys.Add(binding);
            }
            bool Paused() => _session.State == DebugState.Paused && !_session.Evaluating;
            Add("continue", () => Resume(DebuggerResumeAction.Continue), 2, "f5/c", () => Paused() || !_session.IsActive, new KeyChord(ConsoleKey.F5), new KeyChord('c'));
            Add("over", () => Resume(DebuggerResumeAction.StepOver), 3, "f10/v", Paused, new KeyChord(ConsoleKey.F10), new KeyChord('v'));
            Add("into", () => Resume(DebuggerResumeAction.StepInto), 4, "f11/s", Paused, new KeyChord(ConsoleKey.F11), new KeyChord('s'));
            Add("out", () => Resume(DebuggerResumeAction.StepOut), 5, "shift+f11/o", Paused, new KeyChord(ConsoleKey.F11, KeyModifiers.Shift), new KeyChord('o'));
            Add("breakpoint", () => ToggleBreakpoint(_source.SelectedLine), 6, "f9/b", null, new KeyChord(ConsoleKey.F9), new KeyChord('b'));
            Add("condition", EditCondition, 7, "shift+f9/B", null, new KeyChord(ConsoleKey.F9, KeyModifiers.Shift), new KeyChord('B'));
            Add("pause", () => { if (_session.Evaluating) { _session.StopEvaluating(); } else { _session.Pause(); } Wait(); }, 8, "f6/p", () => _session.State == DebugState.Running || _session.Evaluating, new KeyChord(ConsoleKey.F6), new KeyChord('p'));
            Add("stop", () => { _session.Stop(); Wait(); }, 9, "shift+f5/q", () => _session.IsActive, new KeyChord(ConsoleKey.F5, KeyModifiers.Shift), new KeyChord('q'));
            Add("stop on errors", ToggleErrors, 10, "f7/e", null, new KeyChord(ConsoleKey.F7), new KeyChord('e'));
            keys.Add(new KeyBinding("expression", _expression.Focus, new KeyChord(':'), new KeyChord(ConsoleKey.E, KeyModifiers.Control)) { Order = 11, KeyText = ":" });
            keys.Add(new KeyBinding("leave", Leave, new KeyChord(ConsoleKey.Escape)) { Order = 40 });
        }

        private readonly Dictionary<KeyBinding, string> _letterNames = new Dictionary<KeyBinding, string>();

        private void Changed() => _state["Revision"] = _state.Get("Revision", 0) + 1;

        // Outline and source events arrive while the control handles its input; act on them once it is done.
        private readonly Queue<Action> _later = new Queue<Action>();
        private void Later(Action action) => _later.Enqueue(action);

        private void Tick() {
            // The script starts once the app has the keyboard and shows its panes. A window too small for them takes no keys either.
            if (!_started && _shown) { _started = true; ReadAgain(); _session.Start(_breakpoints, _stopOnError); }
            while (_later.Count > 0) { _later.Dequeue()(); }
            if (_session.Pump()) { Changed(); }
            string? progress = _session.Progress;
            if (progress != _state.Get<string?>("Progress")) { _state["Progress"] = progress; }
            // Letters type text on the expression line, so its footer names the function keys alone.
            foreach (KeyBinding binding in _letterKeys) {
                string shown = _letterNames[binding];
                binding.KeyText = _expression.Focused ? shown.Substring(0, shown.LastIndexOf('/')) : shown;
                // Every key is in the key map; the footer keeps to the ones that lead on from here.
                binding.InFooter = binding.IsAvailable && binding.Order <= (_session.State == DebugState.Running || _session.Evaluating ? 9 : 6);
            }
            _letterKeys[0].Label = _session.IsActive ? "continue" : "run again";
            if (_questions.Count > 0 && !_dialogs.Open) { AnswerNext(_questions.Dequeue()); }
        }

        private void WaitFor(Func<bool> done, bool onlyOnce = false) {
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            while (!done() && clock.Elapsed < StepWait) {
                _session.Settle(StepWait - clock.Elapsed);
                bool any = _session.Pump();
                if (onlyOnce && any) { break; }
            }
            Changed();
        }

        private void Wait() {
            WaitFor(() => _session.State != DebugState.Running && !_readingVariables);
            // What was true at the last stop is not true of a script that runs on.
            if (_session.State == DebugState.Running && _stop != null) { ClearStop(); }
        }

        private void ClearStop() {
            if (_stop != null) { _open = _variables.ExpandedPaths.ToArray(); }
            _stop = null;
            _frame = null;
            _variablesFrame = null;
            _readingVariables = false;
            _source.SetCurrent(0);
            _stack.SetItems(Array.Empty<OutlineItem>());
            _variables.SetRoot(new ObjectExplorer(new Dictionary<string, object>()).Root, Array.Empty<ExplorerNode>());
            Changed();
        }

        private void Resume(DebuggerResumeAction action) {
            if (_session.State == DebugState.Paused) {
                _session.Resume(action);
                Wait();
            } else if (!_session.IsActive && action == DebuggerResumeAction.Continue) { Restart(); }
        }

        private void Restart() {
            if (!_session.Close(TimeSpan.FromSeconds(2))) { _dialogs.Show(new Toast("The previous run has not ended yet", StatusKind.Warn)); return; }
            if (!ReadAgain()) {
                _output.Write(_target.Title + " cannot be read, so it was not run again", "err");
                Changed();
                return;
            }
            int width = _session.OutputWidth;
            _session = NewSession();
            _session.OutputWidth = width;
            _revealed.Clear();
            _output.Write("── Started again ──", "info");
            _session.Start(_breakpoints, _stopOnError);
            Wait();
        }

        // The lines that run belong to the text they were read from.
        private bool SetText(string path, string text) {
            if (_texts.TryGetValue(path, out string? known) && known == text) { return false; }
            _texts[path] = text;
            _statements.Remove(path);
            return true;
        }

        // A script edited since it was last read is shown as it is now, with its breakpoints on lines that still run.
        // False when the file cannot be read: nobody knows then where the breakpoints belong.
        private bool ReadAgain() {
            if (_target.Block != null) { return true; }
            if (!(_target.ReadAgain() is (string text, bool valid))) { return false; }
            if (!SetText(_target.Path, text)) { return true; }
            // A half-finished edit fails to run and says nothing about where the breakpoints belong.
            if (valid) { MoveBreakpoints(DebugTarget.StatementLines(text)); }
            ShowSource(_target.Path, 0);
            ShowBreakpoints();
            return true;
        }

        private void MoveBreakpoints(SortedSet<int> lines) {
            DebugBreakpoint[] before = _breakpoints.ToArray();
            _breakpoints.Clear();
            foreach (DebugBreakpoint point in before) {
                if (!PathComparer.Equals(point.Path, _target.Path)) { _breakpoints.Add(point); continue; }
                int line = DebugTarget.Snap(lines, point.Line);
                if (line == 0) { _output.Write("Removed the breakpoint at line " + Number(point.Line) + ": nothing runs there any more", "warn"); continue; }
                DebugBreakpoint moved = new DebugBreakpoint(point.Path, line, point.Condition, point.Enabled);
                int same = _breakpoints.FindIndex(kept => PathComparer.Equals(kept.Path, moved.Path) && kept.Line == line);
                if (same < 0) { _breakpoints.Add(moved); } else { _breakpoints[same] = Merge(_breakpoints[same], moved); }
            }
        }

        // Two breakpoints that end up on one line stop whenever either of them would have.
        private static DebugBreakpoint Merge(DebugBreakpoint first, DebugBreakpoint second) {
            if (first.Enabled != second.Enabled) { return first.Enabled ? first : second; }
            string? condition = first.Condition == null || second.Condition == null ? null
                : first.Condition == second.Condition ? first.Condition : "(" + WithoutComment(first.Condition) + ") -or (" + WithoutComment(second.Condition) + ")";
            return new DebugBreakpoint(first.Path, first.Line, condition, first.Enabled);
        }

        // A condition is one line, so a comment runs to its end and would take what follows with it.
        private static string WithoutComment(string condition) {
            Parser.ParseInput(condition, out Token[] tokens, out _);
            Token? comment = tokens.FirstOrDefault(token => token.Kind == TokenKind.Comment && token.Text.StartsWith("#", StringComparison.Ordinal));
            return comment == null ? condition : condition.Substring(0, comment.Extent.StartOffset).TrimEnd();
        }

        private void OnPaused(DebugStop stop) {
            _stop = stop;
            _stack.SetItems(stop.Frames.Select(frame => new OutlineItem(frame.Command + ":" + Number(frame.Line))));
            foreach (DebugFrame frame in stop.Frames) { if (frame.Path != null) { SetText(frame.Path, frame.Text); } }
            if (stop.Reason == DebugStopReason.Error) { _output.Write("Stopped on an error: " + stop.Message, "err"); }
            _source.CurrentRole = stop.Reason == DebugStopReason.Error ? ThemeToken.Fail : ThemeToken.Warn;
            OpenFrame(0);
        }

        private void OpenFrame(int index) {
            if (_stop == null || index < 0 || index >= _stop.Frames.Count) { return; }
            _frame = _stop.Frames[index];
            _stack.SelectedIndex = index;
            _source.SetSource(_frame.Text, _highlighter);
            _source.SetCurrent(_frame.Line);
            _shownPath = _frame.Path;
            ShowMarks();
            ReadVariables();
        }

        private void ReadVariables() {
            if (_frame == null || _session.State != DebugState.Paused) { return; }
            _readingVariables = true;
            _session.ReadVariables(_frame, _open ?? _variables.ExpandedPaths.ToArray(), RevealedIn(_frame));
            _open = null;
        }

        private void ShowSource(string path, int line) {
            if (!_texts.TryGetValue(path, out string? text)) { return; }
            _source.SetSource(text, _highlighter);
            _shownPath = path;
            DebugFrame? frame = _stop?.Frames.FirstOrDefault(candidate => candidate.Path != null && PathComparer.Equals(candidate.Path, path));
            _source.SetCurrent(frame?.Line ?? 0);
            if (line > 0) { _source.SelectedLine = line; }
            ShowMarks();
            Changed();
        }

        private void ShowMarks() => _source.SetMarks(_breakpoints.Where(point => _shownPath != null && PathComparer.Equals(point.Path, _shownPath))
            .Select(point => new KeyValuePair<int, SourceMark>(point.Line, MarkOf(point))));

        private static SourceMark MarkOf(DebugBreakpoint point) => !point.Enabled ? SourceMark.Disabled : point.Condition != null ? SourceMark.Conditional : SourceMark.Breakpoint;

        private void ShowBreakpoints() {
            int highlighted = _points.HighlightedIndex;
            _breakpoints.Sort((a, b) => { int path = PathComparer.Compare(a.Path, b.Path); return path != 0 ? path : a.Line.CompareTo(b.Line); });
            List<OutlineItem> items = _breakpoints.Select(point => new OutlineItem(SourceView.MarkGlyph(MarkOf(point), Capabilities.GlyphTier.Basic) + " " + _target.NameOf(point.Path) + ":" + Number(point.Line)
                + (point.Condition == null ? "" : " if " + point.Condition) + (point.Enabled ? "" : " (off)"))).ToList();
            _points.SetItems(items);
            _points.HighlightedIndex = Math.Min(Math.Max(0, highlighted), items.Count - 1);
            ShowMarks();
            Changed();
        }

        private void CommitBreakpoints() {
            ShowBreakpoints();
            _session.SetBreakpoints(_breakpoints, _stopOnError);
        }

        private int StatementAt(int line) {
            if (_shownPath == null) {
                _dialogs.Show(new Toast("This code has no file, so PowerShell cannot stop at its lines", StatusKind.Warn));
                return 0;
            }
            if (!_statements.TryGetValue(_shownPath, out SortedSet<int>? lines)) { _statements[_shownPath] = lines = DebugTarget.StatementLines(_texts[_shownPath]); }
            int found = DebugTarget.Snap(lines, line);
            if (found == 0) { _dialogs.Show(new Toast("Nothing runs on or after this line", StatusKind.Warn)); }
            return found;
        }

        private int IndexAt(int line) => _breakpoints.FindIndex(point => PathComparer.Equals(point.Path, _shownPath) && point.Line == line);

        private void ToggleBreakpoint(int line) {
            int statement = StatementAt(line);
            if (statement == 0) { return; }
            int existing = IndexAt(statement);
            if (existing >= 0) { _breakpoints.RemoveAt(existing); } else { _breakpoints.Add(new DebugBreakpoint(_shownPath!, statement)); }
            _source.SelectedLine = statement;
            CommitBreakpoints();
        }

        private void EditCondition() {
            int line = StatementAt(_source.SelectedLine);
            if (line == 0) { return; }
            string path = _shownPath!;
            int existing = IndexAt(line);
            TextInput condition = new TextInput("Condition", existing >= 0 ? _breakpoints[existing].Condition : null) { Placeholder = "$count -gt 10" };
            _dialogs.Show(new FormDialog<string>("Stop at line " + Number(line) + " when", condition, values => values.Get("Condition", string.Empty)) {
                InitialFocus = "Condition", AcceptText = "Set", EnterAccepts = true, Validator = values => Problem(values.Get("Condition", string.Empty))
            }, result => {
                if (!result.Accepted) { return; }
                _breakpoints.RemoveAll(point => PathComparer.Equals(point.Path, path) && point.Line == line);
                _breakpoints.Add(new DebugBreakpoint(path, line, result.Value));
                CommitBreakpoints();
            });
        }

        private static string? Problem(string condition) {
            if (string.IsNullOrWhiteSpace(condition)) { return null; }
            Parser.ParseInput("if (" + condition + "\n) { break }", out _, out ParseError[] errors);
            return errors.Length == 0 ? null : errors[0].Message;
        }

        private void ChangeSelected(Func<DebugBreakpoint, DebugBreakpoint?> change) {
            int index = _points.HighlightedIndex;
            if (index < 0 || index >= _breakpoints.Count) { return; }
            DebugBreakpoint? changed = change(_breakpoints[index]);
            if (changed == null) { _breakpoints.RemoveAt(index); } else { _breakpoints[index] = changed; }
            CommitBreakpoints();
        }

        private void OpenBreakpoint(int index) {
            if (index < 0 || index >= _breakpoints.Count) { return; }
            DebugBreakpoint point = _breakpoints[index];
            ShowSource(point.Path, point.Line);
            _source.Focus();
        }

        private void ToggleErrors() {
            _stopOnError = !_stopOnError;
            _session.SetBreakpoints(_breakpoints, _stopOnError);
            _dialogs.Show(new Toast(_stopOnError ? "Stops where an error is thrown" : "Runs past errors", StatusKind.Info));
        }

        private void Reveal() {
            ExplorerNode node = _variables.Selected;
            node.Revealed = !node.Revealed;
            if (_frame != null) {
                if (!_revealed.TryGetValue(_frame.Native.InvocationInfo, out HashSet<string>? paths)) { _revealed[_frame.Native.InvocationInfo] = paths = new HashSet<string>(StringComparer.Ordinal); }
                if (node.Revealed) { paths.Add(node.Path); } else { paths.Remove(node.Path); }
            }
            Changed();
        }

        // A copy: the script's thread reads it while more can be revealed here.
        private string[] RevealedIn(DebugFrame? frame) => frame != null && _revealed.TryGetValue(frame.Native.InvocationInfo, out HashSet<string>? paths) ? paths.ToArray() : Array.Empty<string>();

        private void Evaluate() {
            string text = _expression.Value.Trim();
            if (text.Length == 0) { return; }
            if (_session.State != DebugState.Paused || _session.Evaluating) {
                _dialogs.Show(new Toast(_session.Evaluating ? "The last expression is still running" : _session.IsActive ? "Pause the script to run an expression" : "The script has ended", StatusKind.Warn));
                return;
            }
            if (_history.Count == 0 || _history[_history.Count - 1] != text) { _history.Add(text); }
            _historyAt = _history.Count;
            _expression.Value = string.Empty;
            _output.Write("> " + text, "info");
            bool done = false;
            _session.Evaluate(text, () => { done = true; ReadVariables(); });
            WaitFor(() => done && !_readingVariables);
        }

        private void Recall(int step) {
            if (_history.Count == 0) { return; }
            _historyAt = Math.Max(0, Math.Min(_history.Count, _historyAt + step));
            _expression.Value = _historyAt < _history.Count ? _history[_historyAt] : string.Empty;
        }

        private void AnswerNext(DebugQuestion question) {
            Rows content = new Rows();
            if (!string.IsNullOrWhiteSpace(question.Message)) { content.Add(TextBlock.Plain(question.Message!.Trim(), ThemeToken.Text)); }
            for (int i = 0; i < question.Fields.Count; i++) {
                DebugQuestionField field = question.Fields[i];
                string key = "Answer" + Number(i);
                if (field.Choices != null) {
                    content.Add(new Select(key, field.Choices.Select((choice, index) => new Choice(index, choice))) { Label = field.Label, Value = field.Choice });
                } else { content.Add(new TextInput(key, field.Value) { Label = field.Label, Mask = field.Secret ? "•" : null }); }
            }
            FormDialog<string[]> dialog = new FormDialog<string[]>(question.Title, content,
                values => question.Fields.Select((_, i) => Convert.ToString(values["Answer" + Number(i)], CultureInfo.InvariantCulture) ?? string.Empty).ToArray()) {
                InitialFocus = "Answer0", AcceptText = "Answer", CancelText = "Stop", EnterAccepts = true
            };
            _dialogs.Show(dialog, result => {
                if (!result.Accepted) { _session.Stop(); }
                question.Answer.TrySetResult(result.Accepted ? result.Value : null);
                Wait();
            });
        }

        private void Leave() {
            if (!_session.IsActive) { _state.RequestExit(); return; }
            _dialogs.Show(new FormDialog<bool>("Leave the debugger?", TextBlock.Plain("The script has not ended. Leaving stops it.", ThemeToken.Text), _ => true) { AcceptText = "Leave", CancelText = "Stay", DefaultAccept = true },
                result => { if (result.Accepted) { _state.RequestExit(); } });
        }

        /// <summary>Gives the panes the window's height. Asked for their natural one, they would scroll out of a small window together.</summary>
        private sealed class Window : IContainer {
            private readonly IWidget _content;
            private readonly Action _shown;
            internal Window(IWidget content, Action shown) { _content = content; _shown = shown; }
            public IReadOnlyList<IWidget> Children => new[] { _content };
            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, 1);
            public void Render(Region region, RenderContext context) {
                _content.Render(region, context);
                _shown();
            }
        }

        /// <summary>A pane's heading, marked while its control has the keyboard.</summary>
        private sealed class PaneTitle : IWidget {
            private readonly Func<string> _title;
            private readonly InputControl _content;
            internal PaneTitle(Func<string> title, InputControl content) { _title = title; _content = content; }
            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(1, constraints.MaxHeight));
            public void Render(Region region, RenderContext context) {
                if (region.Width <= 0 || region.Height <= 0) { return; }
                Style style = context.Style(_content.Focused ? ThemeToken.Accent : ThemeToken.Muted).With(TextDecoration.Bold);
                region.Write(1, 0, TextWrapper.Truncate(StyledLine.From(SymbolFallback.Constrain(_title(), context.Glyphs.Tier), style), Math.Max(0, region.Width - 1), context.Ellipsis));
            }
        }
    }
}
