using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Highlighting;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive.Editing;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Interactive {
    /// <summary>
    /// A text editor for apps: coloured source, line numbers, undo and redo, find and replace, go to a line, selection with
    /// the keyboard or the mouse, and tabs kept as they are. Long lines wrap. The app's footer shows the caret's line and column.
    /// Tab indents, so Shift+Tab leaves the editor. The app decides when to save; <see cref="IsModified"/> says whether to.
    /// </summary>
    public sealed class TextEditor : InputControl {
        private readonly EditBuffer _buffer;
        private readonly CaretSlot _caret = new CaretSlot();
        private readonly EditTools _tools;
        private readonly EditSurface _surface;
        private string _saved;
        private string? _syntax;
        private string? _notice;
        private bool _failed;
        private int _height = 12;

        /// <summary>Creates a named editor.</summary>
        /// <param name="key">The application-state key; the state holds the text.</param>
        /// <param name="value">The initial text.</param>
        /// <exception cref="ArgumentException">The text has control characters or incomplete Unicode.</exception>
        public TextEditor(string key, string? value = null) : base(key) {
            _saved = EditBuffer.Lines(value ?? string.Empty);
            try { _buffer = new EditBuffer(_saved) { IndentSize = 4 }; }
            catch (EditException error) { throw Refused(error, nameof(value)); }
            _tools = new EditTools(_buffer);
            _surface = new EditSurface(_buffer, _caret, _tools.Find);
        }

        /// <summary>The text, with \n between lines. Setting other text starts a new, unmodified document without undo history.</summary>
        /// <exception cref="ArgumentException">The text has control characters or incomplete Unicode; the document stays as it was.</exception>
        public string Value {
            get => Read(() => _buffer.Text);
            set => Change(() => {
                string text = EditBuffer.Lines(value ?? string.Empty);
                if (text == _buffer.Text) { return; }
                try { _buffer.Load(text); }
                catch (EditException error) { throw Refused(error, nameof(value)); }
                _tools.Close();
                _saved = text;
            });
        }

        /// <summary>The language to colour, by the names <see cref="Highlighters"/> knows; null shows plain text.</summary>
        /// <exception cref="ArgumentException">No highlighter has this name.</exception>
        public string? Syntax {
            get => Read(() => _syntax);
            set {
                ITextHighlighter? highlighter = string.IsNullOrEmpty(value) ? null : Highlighters.Get(value)
                    ?? throw new ArgumentException("Unknown syntax '" + value + "'. Known names: " + string.Join(", ", Highlighters.Names) + ".", nameof(value));
                Change(() => { _syntax = value; _surface.Syntax = highlighter; });
            }
        }

        /// <summary>The highlighter that colours the text, for a language of your own.</summary>
        public ITextHighlighter? Highlighter {
            get => Read(() => _surface.Syntax);
            set => Change(() => { _syntax = value?.Name; _surface.Syntax = value; });
        }

        /// <summary>Whether line numbers are shown beside the text.</summary>
        public bool LineNumbers { get => Read(() => _surface.LineNumbers); set => Change(() => _surface.LineNumbers = value); }

        /// <summary>Whether the text can only be read, searched and selected.</summary>
        public bool ReadOnly { get => Read(() => _buffer.ReadOnly); set => Change(() => { _buffer.ReadOnly = value; _tools.Close(); }); }

        /// <summary>The rows the editor asks for (default 12). A layout that gives it more room shows more.</summary>
        public int Height {
            get => Read(() => _height);
            set { if (value < 1) { throw new ArgumentOutOfRangeException(nameof(value)); } Change(() => _height = value); }
        }

        /// <summary>Spaces Tab inserts, up to the next stop (default 4); zero inserts a tab character.</summary>
        public int IndentSize {
            get => Read(() => _buffer.IndentSize);
            set { if (value < 0) { throw new ArgumentOutOfRangeException(nameof(value)); } Change(() => _buffer.IndentSize = value); }
        }

        /// <summary>The maximum text length in UTF-16 units. An edit past it is refused, never cut.</summary>
        public int MaxLength {
            get => Read(() => _buffer.Limit);
            set { if (value < 0) { throw new ArgumentOutOfRangeException(nameof(value)); } Change(() => _buffer.Limit = value); }
        }

        /// <summary>The caret's line, counting from 1.</summary>
        public int Line => Read(() => { _buffer.Position(out int line, out _); return line; });

        /// <summary>The caret's column in its line, counting from 1.</summary>
        public int Column => Read(() => { _buffer.Position(out _, out int column); return column; });

        /// <summary>The selected text, or an empty string.</summary>
        public string SelectedText => Read(() => _buffer.SelectedText);

        /// <summary>Whether the text differs from the initial text or the one last marked saved.</summary>
        public bool IsModified => Read(() => _buffer.Text != _saved);

        /// <summary>Marks the current text as saved. The undo history stays.</summary>
        public void MarkSaved() => Change(() => _saved = _buffer.Text);

        /// <summary>Moves the caret to the start of a line.</summary>
        /// <param name="line">The line, counting from 1.</param>
        /// <returns>False when the text has no such line.</returns>
        public bool GoToLine(int line) { bool found = false; Change(() => found = _buffer.GoToLine(line)); return found; }

        /// <summary>Replaces the selection, or inserts at the caret, as one undo step.</summary>
        /// <param name="text">The text.</param>
        /// <exception cref="ArgumentException">The text has control characters or incomplete Unicode, or would exceed <see cref="MaxLength"/>.</exception>
        public void Insert(string text) => Change(() => {
            if (_buffer.ReadOnly) { return; }
            try { _buffer.Insert(EditBuffer.Lines(text ?? string.Empty)); }
            catch (EditException error) { throw Refused(error, nameof(text)); }
            // An open find or replace holds places in the text before this edit.
            _tools.Close();
        });

        private static ArgumentException Refused(EditException error, string parameter) => new ArgumentException(error.Describe(new PromptLabels()) + ".", parameter);

        /// <summary>Undoes the last edit.</summary>
        /// <returns>Whether there was one.</returns>
        public bool Undo() => Restore(false);

        /// <summary>Repeats the edit undone last.</summary>
        /// <returns>Whether there was one.</returns>
        public bool Redo() => Restore(true);

        private bool Restore(bool redo) {
            bool done = false;
            Change(() => {
                done = _buffer.Restore(redo);
                if (done) { _tools.Close(); }
            });
            return done;
        }

        internal Func<string, bool> Clipboard { set => _tools.Clipboard = value; }
        internal Func<string, bool> AppClipboard { set => _tools.AppClipboard = value; }
        internal override Caret? CurrentCaret => _tools.Open ? null : _caret.Caret;
        internal override bool TakesTab => Read(() => !_buffer.ReadOnly || _tools.Open);

        /// <inheritdoc />
        protected override object ReadValueCore() => _buffer.Text;

        /// <inheritdoc />
        protected override bool HandleInputCore(InputEvent input, RenderContext context) {
            if (input.Kind != InputEventKind.Key && input.Kind != InputEventKind.Paste) { return false; }
            PromptLabels labels = PromptLabels.For(context.Profile.Language, context.Profile.Glyphs);
            _notice = null;
            _tools.Refused = error => Say(error.Describe(labels), true);
            if (_tools.Open) {
                _tools.Handle(input, labels);
                if (_tools.Replaced > 0) { Say(PromptLabels.Format(labels.ReplacedCount, _tools.Replaced), false); _tools.Replaced = 0; }
                return true;
            }
            // Several keys can arrive between frames; rows are laid out for the text as it is now.
            if (_buffer.Editor.Rows.Count == 0) { _buffer.Editor.Layout(Math.Max(1, context.Profile.Width - 6), context.Glyphs.Tier); }
            foreach (KeyBinding binding in OwnBindings(labels)) {
                foreach (KeyChord chord in binding.Chords) { if (chord.Matches(input)) { binding.Action(); return true; } }
            }
            try { return _buffer.Handle(input); }
            catch (EditException error) { Say(error.Describe(labels), true); return true; }
        }

        private void Say(string text, bool failed) { _notice = text; _failed = failed; }

        private List<KeyBinding> OwnBindings(PromptLabels labels) {
            List<KeyBinding> keys = new List<KeyBinding>();
            _tools.AddBindings(keys, labels);
            return keys;
        }

        internal override void AddOwnKeys(List<KeyBinding> keys, RenderContext context) => Read(() => { keys.AddRange(OwnBindings(PromptLabels.For(context.Profile.Language, context.Profile.Glyphs))); return true; });

        internal override bool TakesEditingKey(KeyChord chord) => Read(() => _tools.Open && (FindBar.TakesEditingKey(chord) || _tools.Replaces(chord)));

        internal override bool Takes(KeyChord chord, RenderContext context) => Read(() => {
            if (_tools.Open) { return true; }
            foreach (KeyBinding binding in OwnBindings(PromptLabels.For(context.Profile.Language, context.Profile.Glyphs))) {
                foreach (KeyChord own in binding.Chords) { if (own.Equals(chord)) { return true; } }
            }
            return LineEditor.Takes(chord) || chord.Key == ConsoleKey.UpArrow || chord.Key == ConsoleKey.DownArrow || chord.Key == ConsoleKey.PageUp
                || chord.Key == ConsoleKey.PageDown || (chord.Key == ConsoleKey.Enter && chord.Modifiers != KeyModifiers.Control);
        });

        internal override StyledLine? FooterStatus(RenderContext context) => Read(() => {
            if (_notice != null) { return StyledLine.From(_notice, context.Style(_failed ? ThemeToken.Fail : ThemeToken.Muted)); }
            _buffer.Position(out int line, out int column);
            string position = PromptLabels.Format(PromptLabels.For(context.Profile.Language, context.Profile.Glyphs).EditorPosition, line, column);
            return StyledLine.From((_buffer.Text == _saved ? string.Empty : "* ") + position, context.Style(ThemeToken.Muted));
        });

        /// <inheritdoc />
        protected override bool HandlePointerCore(InputEvent input, RenderContext context) {
            if (input.MouseAction == MouseAction.Wheel) { _surface.Scroll(input.WheelDelta > 0 ? -3 : 3); return true; }
            return _surface.Input.Point(input, context);
        }

        internal override void CancelPointer() => _buffer.Editor.Dragging = false;
        internal override void ClosePopupCore() => _tools.Close();
        internal override void CloseFindCore() => _tools.Close();

        /// <inheritdoc />
        protected override Size MeasureContent(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(_height, constraints.MaxHeight));

        /// <inheritdoc />
        protected override void RenderContent(Region region, RenderContext context) {
            if (region.Width <= 0 || region.Height <= 0) { return; }
            int bar = Math.Min(_tools.Rows, Math.Max(0, region.Height - 1));
            _surface.Input.Focused = Focused;
            _surface.Draw(region.Sub(0, 0, region.Width, region.Height - bar), context);
            if (_tools.Open) { _tools.Draw(region.Sub(0, region.Height - Math.Max(1, bar), region.Width, Math.Max(1, bar)), context, PromptLabels.For(context.Profile.Language, context.Profile.Glyphs)); }
        }
    }
}
