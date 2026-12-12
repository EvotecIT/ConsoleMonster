using System;
using System.Linq;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Editing {
    internal sealed partial class EditView {
        // Many terminals send the same byte for Ctrl+H and Backspace.
        private static readonly KeyChord[] ReplaceKeys = {
            Ctrl(ConsoleKey.H), new KeyChord(ConsoleKey.F6), new KeyChord(ConsoleKey.R, KeyModifiers.Alt)
        };
        private LineEditor? _replacement;
        private string? _replaceError;
        private string? _attemptError;

        private void StartReplace() {
            _replacement = new LineEditor();
            if (_find.Current >= 0) { _find.Close(keep: true); }
            else { _find.Start(); }
        }

        private void CloseSearch() {
            _find.Clear();
            _replacement = null;
            _attemptError = null;
            _replaceError = null;
        }

        private void DrawReplacement(Rows rows, LineEditor replacement) {
            rows.Add(_find.Widget(Labels), LayoutSize.Fixed(1));
            rows.Add(new Columns()
                .Add(TextBlock.Plain("With", _find.Open ? ThemeToken.Muted : ThemeToken.Focus), LayoutSize.Fixed(5))
                .Add(new TextInput(replacement, Caret) { Focused = !_find.Open, Placeholder = "Empty deletes the match" }),
                LayoutSize.Fixed(1));
            string hints = _find.Open ? "Enter to edit replacement   F3 next   Esc cancel"
                : "Enter replace   F4 all   F3 next   Tab find   Esc cancel";
            rows.Add(TextBlock.Plain(_replaceError ?? _attemptError ?? hints, _replaceError == null && _attemptError == null ? ThemeToken.Muted : ThemeToken.Warn),
                LayoutSize.Fixed(1));
        }

        private void HandleReplace(InputEvent input, LineEditor replacement) {
            _attemptError = null;
            if (input.Is(ConsoleKey.Escape)) { CloseSearch(); return; }
            if (input.Is(ConsoleKey.F3) || input.Is(ConsoleKey.F3, KeyModifiers.Shift)) {
                if (_find.Step(input.Is(ConsoleKey.F3) ? 1 : -1)) { Reveal(); }
                return;
            }
            if (input.Is(ConsoleKey.Tab) || (_find.Open && input.Is(ConsoleKey.Enter))) {
                if (!_find.Open) { _find.Start(); }
                else if (_find.Current >= 0) { _find.Close(keep: true); }
                return;
            }

            if (!_find.Open) {
                bool all = input.Is(ConsoleKey.F4) || input.Is(ConsoleKey.A, KeyModifiers.Alt)
                    || input.Is(ConsoleKey.Enter, KeyModifiers.Control);
                if (all || input.Is(ConsoleKey.Enter)) {
                    if (_replaceError != null) { return; }
                    try {
                        int count = all ? _find.Matches.Count : 1;
                        _buffer.Replace(_find, replacement.Text, all);
                        CloseSearch();
                        ShowToast(new Toast(count == 1 ? "Replaced one match" : $"Replaced {count} matches"));
                    } catch (ArgumentException error) { _attemptError = error.Message; }
                    return;
                }
            }

            // A line editor normally flattens pasted lines and trims whitespace.
            // Never silently change what a user is about to replace throughout a file.
            if (input.Kind == InputEventKind.Paste) {
                string text = input.Text ?? "";
                if (text.Length == 0) { return; }
                if (text.Any(char.IsControl)) {
                    _replaceError = "Use one line without tabs or controls.";
                    return;
                }
                if (_find.Open && text.Length > EditFile.Limit) {
                    _replaceError = "Search term is too long.";
                    return;
                }
                if (_find.Open && char.IsWhiteSpace(text[^1])) {
                    _replaceError = "Type trailing spaces in the search term.";
                    return;
                }
                if (!_find.Open) {
                    if (text.Length > EditFile.Limit - replacement.Length + replacement.SelectionEnd - replacement.SelectionStart) {
                        _replaceError = "Replacement would exceed the editor limit.";
                        return;
                    }
                    if (replacement.HasSelection) { replacement.Handle(InputEvent.Press(ConsoleKey.Delete)); }
                    replacement.Insert(text);
                    _replaceError = null;
                    return;
                }
            }
            if (_find.Open) {
                if (_find.Handle(input) == FindKey.Edited) { _replaceError = null; Search(); }
            } else if (replacement.Handle(input)) { _replaceError = null; }
        }
    }
}
