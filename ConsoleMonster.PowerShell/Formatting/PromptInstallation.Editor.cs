using System;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;
using System.Reflection;
using System.Threading;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Prompts;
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

        private void ConfigureInput(PSCmdlet cmdlet, TerminalProfile profile) {
            if (Console.IsInputRedirected || Console.IsOutputRedirected || profile.Mode != OutputMode.Interactive
                || profile.IsAccessible || !DirectHost(cmdlet.Host)) { return; }
            _editor = PromptEditorLease.Loaded(cmdlet);
            if (_editor == null) { return; }
            _editor.EnableDispatch(ApplyRepaint);
            _editor.Bind("Enter", "AcceptLine", Accept);
            if (_configuration.Hints && _editor.CanRewrite) { _editor.Bind("Spacebar", "SelfInsert", Hint); }
        }

        private void ReleaseInput() {
            _awaitingInput = false;
            _lastSnapshot = null;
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
            } else if (Interlocked.Exchange(ref _repaints, 1) != 0) { return; }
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
            if (buffer.Length == 0 || hint != null && hint == _hint && HintFor(CommandWord(buffer)) == hint) {
                Draw(editor, transient: false);
            }
        }

        private void Accept(string buffer, bool native, Action original) {
            PromptEditorLease? editor = _editor;
            PromptContext? context = _lastSnapshot;
            _awaitingInput = false;
            if (editor == null || context == null || !OwnsPrompt() || string.IsNullOrWhiteSpace(buffer)) { original(); return; }
            if (native && editor.CanRewrite && _configuration.Transient != null) {
                Parser.ParseInput(buffer, out _, out ParseError[] errors);
                if (!errors.Any(error => error.IncompleteInput)) { Draw(editor, transient: true); }
            }
            original();
            if (editor.Accepted) {
                if (UsesShellIntegration(context)) { Console.Write(PromptShellIntegration.Output); }
                _finishedCommand = true;
            } else {
                _awaitingInput = true;
            }
        }

        private void Hint(string buffer, bool native, Action original) {
            original();
            PromptEditorLease? editor = _editor;
            if (editor == null || !_awaitingInput || !OwnsPrompt()) { return; }
            string? hint = HintFor(CommandWord(editor.Buffer()));
            if (hint == _hint) { return; }
            _hint = hint;
            Interlocked.Exchange(ref _hintRepaints, 0);
            Draw(editor, transient: false);
        }

        private static string? CommandWord(string buffer) {
            Parser.ParseInput(buffer, out Token[] tokens, out _);
            return tokens.FirstOrDefault(token => token.Kind != TokenKind.NewLine && token.Kind != TokenKind.EndOfInput)?.Text;
        }

        private string? HintFor(string? word) {
            if (string.IsNullOrWhiteSpace(word)) { return null; }
            foreach (string segment in PromptEngine.SegmentNames) {
                string patterns = _configuration.Options(segment).Get("Commands", DefaultCommands(segment));
                foreach (string pattern in patterns.Split(',')) {
                    string value = pattern.Trim();
                    if (value.Length > 0 && new WildcardPattern(value, WildcardOptions.IgnoreCase).IsMatch(word)) { return segment; }
                }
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
                new RenderContext(context.Terminal, context.Theme), Math.Max(1, context.Terminal.Width - 1), transient, _hint);
            if (_configuration.Layout == PromptLayout.TwoLine) { SetEditorPrompt(text.IndexOf('\n') >= 0 ? 1 : 0); }
            if (!reprint && UsesShellIntegration(context)) {
                text = PromptShellIntegration.Start(context, _finishedCommand) + text + PromptShellIntegration.Input;
            }
            if (!reprint) { _finishedCommand = false; }
            return text;
        }
    }
}
