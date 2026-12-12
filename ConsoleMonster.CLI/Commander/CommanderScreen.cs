using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ConsoleMonster.CLI.Editing;
using ConsoleMonster.CLI.Reader;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Rendering;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Apps.Commander {
    internal sealed partial class CommanderScreen : IWidget, ICommanderHost, IDisposable {
        private readonly CommanderModel _model;
        private readonly CommanderCommands _commands;
        private readonly CommanderContext _context;
        private readonly AppDialogs _dialogs = new AppDialogs();
        private readonly CancellationToken _token;
        private AppState _state = new AppState();
        private Action? _handoff;
        private string _status = "Tab panels   Space marks   Ctrl+P preview   F2 tools   F1 help";
        private string _output = "No file operations yet.";

        internal CommanderScreen(CommanderModel model, CancellationToken token) {
            _model = model;
            _token = token;
            _context = new CommanderContext(model, this);
            _commands = new CommanderCommands(CommanderCommands.CreateDefault().Concat(ScreenCommands()));
        }

        internal void Run() {
            while (true) {
                _state = new AppState();
                ConsoleApp.Run(this, _state, Options(), _token);
                if (_handoff == null) { break; }
                // Release the live session and input lease before starting another full-screen app.
                Action open = _handoff;
                _handoff = null;
                Try(open);
                _previewEntry = null;
                _model.RefreshAll();
            }
        }

        internal ConsoleAppOptions Options() => new ConsoleAppOptions {
            Keys = new AppHostKeys { NextFocus = null, PreviousFocus = null, CancelAction = null, Actions = null, Palette = null },
            Mouse = true, TerminalHandoff = _terminal, MinimumWidth = 34, MinimumHeight = 9,
            Dialogs = _dialogs, HandleInput = Handle, ProcessEvents = Pump,
            Footer = new FooterBar { FixedSlots = true, HintsSource = Hints }
        };

        private IEnumerable<KeyHint> Hints() {
            if (_dialogs.Open) { return new[] { new KeyHint("Tab", "focus"), new KeyHint("Enter", "press button"), new KeyHint("Ctrl+Enter", "accept"), new KeyHint("Esc", "cancel") }; }
            if (_operation != null) { return new[] { new KeyHint("Esc", "stop"), new KeyHint("F5", "copy", KeyChord.Parse("F5")), new KeyHint("F6", "move", KeyChord.Parse("F6")), new KeyHint("Alt+Q", "queue " + _pending.Count, KeyChord.Parse("Alt+Q")) }; }
            return _commands.KeyBar(_context).Select(slot => new KeyHint(slot.KeyText, slot.Label, KeyChord.Parse(slot.KeyText), slot.IsEnabled));
        }

        private bool Handle(AppState state, InputEvent input) {
            _state = state;
            if (input.Kind == InputEventKind.Mouse) {
                Try(() => Pointer(input));
                return true;
            }
            _clicks.Reset();
            if (input.Is(ConsoleKey.Escape) && _operation != null) {
                _cancel?.Cancel();
                return true;
            }
            if (input.Is(ConsoleKey.Escape) && _model.Active.QuickSearch.Length == 0) { Quit(); return true; }
            if (input.Is(ConsoleKey.Enter) && _operation != null && _model.Active.Current?.IsFolder == false) { return true; }
            bool handled = true;
            Try(() => handled = _commands.Dispatch(input, _context));
            return handled;
        }

        private void Try(Action action) {
            try { action(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
                or FormatException or InvalidOperationException or InvalidDataException or System.Text.Json.JsonException or System.Xml.XmlException) {
                _status = _output = TextSanitizer.Clean(error.Message);
            }
        }

        public bool Supports(string commandKey) => (_operation == null && _pending.Count == 0) ||
            commandKey == "queue" || (_operation != null && _pending.Count < QueueLimit && commandKey is "copy" or "move");
        public void Open(PanelEntry file) {
            if (IsZip(file)) { Browse(file.FullPath); }
            else { View(file); }
        }
        public void View(PanelEntry file) => Handoff(() => ViewCommand.Open(file.FullPath, _token));
        public void Edit(PanelEntry file) => Handoff(() => EditCommand.Open(file.FullPath, _token));

        private void Handoff(Action action) {
            if (_operation != null || _pending.Count > 0) { return; }
            _handoff = action;
            _state.RequestExit();
        }

        public void Quit() {
            if (_operation != null || _pending.Count > 0) { return; }
            Try(() => _model.State.Save());
            _state.RequestExit();
        }

        public void Prompt(string title, string text, Action<string> accepted) {
            var input = new TextInput("value", text) { Label = title };
            var form = new FormDialog<string>(title, input, _ => input.Value) {
                InitialFocus = input.Key, AcceptText = "Continue",
                Validator = _ => string.IsNullOrWhiteSpace(input.Value) ? "Enter a value." : null
            };
            _dialogs.Show(form, answer => { if (answer.Accepted) { Try(() => accepted(answer.Value!)); } });
        }

        public void ShowHelp() {
            string keys = string.Join("\n", _commands.Select(command => string.Join(" / ", command.Keys) + "  " + command.Label));
            ShowText("Commander help", "Type to find a name. Ctrl+S finds the next match.\n" +
                "Enter reads files. Scripts never run.\nSpace marks a row. Marked rows take priority.\n" +
                "Ctrl+G opens a folder relative to the active panel or by full path.\nTab to a button and press Enter, or Ctrl+Enter to accept. Esc cancels it or stops a transfer after the current file.\n\n" + keys);
        }

        public void ShowOutput() => ShowText("Last operation", _output);

        private void ShowText(string title, string text) {
            var log = new LogViewport("details") { ShowElapsed = false, Height = 14 };
            foreach (string line in text.Split('\n')) { log.Write(line); }
            log.ScrollOffset = int.MaxValue;
            _dialogs.Show(new FormDialog<bool>(title, log, _ => true) { InitialFocus = log.Key, AcceptText = "Close" }, _ => { });
        }

        public void ShowMenu() => ChooseCommand("File menu", _commands.Where(c => c.Group is "Files" or "Panels" or "Tools"));
        public void ShowPalette() => ChooseCommand("Command palette", _commands.Where(c => c.Key != "palette"));

        private void ChooseCommand(string title, IEnumerable<CommanderCommand> commands) {
            var items = commands.Where(c => c.IsAvailable(_context)).ToArray();
            Choose(title, items.Select(c => c.Label + (c.Gesture == null ? "" : "   " + c.Gesture)).ToArray(),
                index => items[index].TryExecute(_context));
        }

        public void ChooseRoot(CommanderSide side) {
            string[] roots = DriveInfo.GetDrives().Where(drive => drive.IsReady).Select(drive => drive.Name).ToArray();
            Choose("Choose " + side + " root", roots, index => _model.Panel(side).Navigate(roots[index]));
        }

        private void Choose(string title, string[] items, Action<int> selected) {
            if (items.Length == 0) { _status = "No choices available."; return; }
            var choices = new Select("choices", items.Select((text, index) => new Choice(index, text))) {
                Label = "Arrows to move, / to find, Ctrl+Enter to use", Find = true, PageSize = Math.Min(12, items.Length)
            };
            var form = new FormDialog<int?>(title, choices, _ => ((ILinkedSelection)choices).LinkIndex) {
                InitialFocus = choices.Key, AcceptText = "Select"
            };
            _dialogs.Show(form, answer => {
                if (answer.Accepted && answer.Value is int index) { Try(() => selected(index)); }
            });
        }
    }
}
