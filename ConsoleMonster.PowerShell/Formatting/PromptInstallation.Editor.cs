using System;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Prompts;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    internal sealed partial class PromptInstallation {
        private PromptEditorLease? _editor;
        private volatile PromptContext? _lastSnapshot;
        private volatile bool _awaitingInput;
        private bool _finishedCommand;
        private int _repaints;
        private int _hintRepaints;
        private PromptContext? _requested;
        private string? _requestedHint;
        private int _redraw;
        private volatile string? _hint;
        private (string Segment, WildcardPattern Pattern)[] _hintPatterns = Array.Empty<(string, WildcardPattern)>();
        private int _rightStart;
        private int _leftEnd;
        private int _paintedWidth;

        private void ConfigureInput(PSCmdlet cmdlet, TerminalProfile profile) {
            if (Console.IsInputRedirected || Console.IsOutputRedirected || profile.Mode != OutputMode.Interactive
                || profile.IsAccessible || !DirectHost(cmdlet.Host)) { return; }
            _editor = PromptEditorLease.TryCreate(_snapshot.ReadLine);
            if (_editor == null) { return; }
            _editor.EnableDispatch(ApplyRepaint);
            _editor.Bind("Enter", "AcceptLine", Accept);
            if (_configuration.Hints && _editor.CanRewrite) {
                _hintPatterns = PromptEngine.SegmentNames
                    .Where(segment => !_configuration.Left.Contains(segment) && !_configuration.Right.Contains(segment))
                    .SelectMany(segment => PromptSettings.CommandPatterns(segment, _configuration.Options(segment).Get("Commands", DefaultCommands(segment)))
                        .Select(pattern => (segment, pattern)))
                    .ToArray();
                _editor.Bind("Spacebar", "SelfInsert", Hint);
            }
        }

        private void ReleaseInput() {
            _awaitingInput = false;
            _lastSnapshot = null;
            _hintPatterns = Array.Empty<(string, WildcardPattern)>();
            Interlocked.Exchange(ref _requested, null);
            Interlocked.Exchange(ref _requestedHint, null);
            _editor?.Dispose();
            _editor = null;
        }

        private void OnSegmentChanged(string segment) {
            PromptContext? observed = _lastSnapshot;
            PromptEditorLease? editor = _editor;
            if (!_awaitingInput || editor == null || observed == null) { return; }
            string? hint = _hint;
            if (hint == segment && Interlocked.Exchange(ref _hintRepaints, 1) == 0) {
                Interlocked.Exchange(ref _requestedHint, hint);
                Interlocked.Exchange(ref _requested, observed);
                editor.Schedule();
                return;
            }
            // Give concurrent probes a short window before requesting the one ordinary repaint.
            if (Interlocked.Exchange(ref _repaints, 1) == 0) { _ = ScheduleRepaint(editor, observed); }
        }

        private async Task ScheduleRepaint(PromptEditorLease editor, PromptContext observed) {
            await Task.Delay(75).ConfigureAwait(false);
            if (!_awaitingInput || !ReferenceEquals(observed, _lastSnapshot) || !ReferenceEquals(editor, _editor)) { return; }
            Interlocked.Exchange(ref _requested, observed);
            editor.Schedule();
        }

        private void ApplyRepaint() {
            PromptContext? observed = Interlocked.Exchange(ref _requested, null);
            string? hint = Interlocked.Exchange(ref _requestedHint, null);
            PromptEditorLease? editor = _editor;
            if (editor == null || observed == null || !ReferenceEquals(observed, _lastSnapshot) || !_awaitingInput
                || editor.Accepted || !OwnsPrompt()) { return; }
            string buffer = editor.Buffer();
            if (buffer.Length == 0 && editor.HasUneditedBuffer) { Draw(editor, transient: false); }
            else if (hint != null && hint == _hint && HintFor(CommandWord(buffer)) == hint) { DrawHint(editor, observed, buffer); }
        }

        private void Accept(string buffer, Action original) {
            PromptEditorLease? editor = _editor;
            PromptContext? context = _lastSnapshot;
            _awaitingInput = false;
            if (editor == null || context == null || !OwnsPrompt()) { original(); return; }
            bool hasCommand = !string.IsNullOrWhiteSpace(buffer);
            bool rewritten = false;
            if (hasCommand && editor.CanRewrite && _configuration.Transient != null) {
                Parser.ParseInput(buffer, out _, out ParseError[] errors);
                if (!errors.Any(error => error.IncompleteInput)) {
                    Draw(editor, transient: true);
                    rewritten = true;
                }
            }
            try { original(); }
            finally {
                if (editor.Accepted) {
                    if (hasCommand) {
                        if (UsesShellIntegration(context)) { Console.Write(PromptShellIntegration.Output); }
                        _finishedCommand = true;
                    }
                } else {
                    if (rewritten) { Draw(editor, transient: false); }
                    _awaitingInput = true;
                }
            }
        }

        private void Hint(string _, Action original) {
            original();
            PromptEditorLease? editor = _editor;
            if (editor == null || _lastSnapshot == null || !_awaitingInput || !OwnsPrompt()) { return; }
            string current = editor.Buffer();
            string? hint = HintFor(CommandWord(current));
            if (hint == _hint) { return; }
            _hint = hint;
            Interlocked.Exchange(ref _hintRepaints, 0);
            if (hint != null) { _segmentsEngine.RefreshSegment(hint, _lastSnapshot, _configuration.Options(hint)); }
            DrawHint(editor, _lastSnapshot, current);
        }

        private void DrawHint(PromptEditorLease editor, PromptContext context, string buffer) {
            int width = Math.Max(1, context.Terminal.Width - 1);
            string right = ShellPrompt.RenderRightAnsi(context, _configuration, _segmentsEngine,
                new RenderContext(context.Terminal, context.Theme), width, _hint, out int start);
            int first = Math.Min(start, _rightStart);
            int promptLines = _extraPromptLines ?? 0;
            if (first == width || promptLines > 0 && first <= _leftEnd) { return; }
            int occupied = 0;
            if (promptLines == 0) {
                int newline = buffer.IndexOf('\n');
                string firstLine = newline < 0 ? buffer : buffer.Substring(0, newline);
                if (firstLine.IndexOf('\t') >= 0) { return; }
                occupied = DisplayWidth.Measure(firstLine, context.Terminal.WidthProfile);
            }
            if (editor.PaintRight(first, start - first, right, promptLines, occupied, width, _paintedWidth)) { _rightStart = start; }
        }

        private static string? CommandWord(string buffer) {
            Parser.ParseInput(buffer, out Token[] tokens, out _);
            return tokens.FirstOrDefault(token => token.Kind != TokenKind.NewLine && token.Kind != TokenKind.EndOfInput)?.Text;
        }

        private string? HintFor(string? word) {
            if (string.IsNullOrWhiteSpace(word)) { return null; }
            foreach (var hint in _hintPatterns) {
                if (hint.Pattern.IsMatch(word)) { return hint.Segment; }
            }
            return null;
        }

        private static string DefaultCommands(string segment) {
            switch (segment) {
                case "git": case "dotnet": case "aws": return segment;
                case "azure": return "az,Connect-AzAccount";
                case "kubectl": return "kubectl,helm";
                default: return string.Empty;
            }
        }

        private void Draw(PromptEditorLease editor, bool transient) {
            if (Interlocked.CompareExchange(ref _redraw, transient ? 2 : 1, 0) != 0) { return; }
            try { editor.Draw(); }
            catch (Exception error) when (error is TargetInvocationException || error is InvalidOperationException || error is System.IO.IOException) {
                // Older console hosts can decline a redraw. The new value remains available at the next prompt.
            } finally { Volatile.Write(ref _redraw, 0); }
        }

        private bool UsesShellIntegration(PromptContext context) => _editor != null && _configuration.ShellIntegration
            && PromptShellIntegration.Supports(context.Terminal);

        private string RenderPrompt(PromptContext context, bool reprint, bool transient) {
            string text = ShellPrompt.RenderAnsi(context, _configuration, _segmentsEngine,
                new RenderContext(context.Terminal, context.Theme), Math.Max(1, context.Terminal.Width - 1), out int rightStart, out int leftEnd, transient, _hint);
            if (!transient) { _rightStart = rightStart; _leftEnd = leftEnd; _paintedWidth = context.Terminal.Width; }
            if (_configuration.Layout == PromptLayout.TwoLine) { SetEditorPrompt(text.IndexOf('\n') >= 0 ? 1 : 0); }
            if (!reprint && UsesShellIntegration(context)) {
                text = PromptShellIntegration.Start(context, _finishedCommand) + text + PromptShellIntegration.Input;
            }
            if (!reprint) { _finishedCommand = false; }
            return text;
        }
    }
}
