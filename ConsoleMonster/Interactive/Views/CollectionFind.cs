using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Input;

namespace ConsoleMonster.Interactive {
    // Shared FindBar interaction for controls where one match means one selectable row.
    internal sealed class CollectionFind {
        private static readonly KeyChord Slash = new KeyChord('/');
        private static readonly KeyChord ControlF = new KeyChord(ConsoleKey.F, KeyModifiers.Control);
        private static readonly KeyChord Next = new KeyChord('n');
        private static readonly KeyChord Previous = new KeyChord('N');
        private static readonly KeyChord Escape = new KeyChord(ConsoleKey.Escape);
        private readonly FindBar _bar = new FindBar();
        private int _scannedCursor = -1;
        private int _scannedCount;

        internal bool Enabled { get; set; }
        internal bool Open => Enabled && _bar.Open;

        internal static bool IsOpenKey(InputEvent input) => Slash.Matches(input) || ControlF.Matches(input);

        internal static bool IsOpenKey(KeyChord chord) => chord.Equals(Slash) || chord.Equals(ControlF);

        internal bool Handle(InputEvent input, int count, int cursor, Func<int, string, bool> matches, Action<int> select, bool typeAhead) {
            if (!Enabled) { return false; }
            int direction = 0;
            if (_bar.Open) {
                if (ControlF.Matches(input)) { return true; }
                switch (_bar.Handle(input)) {
                    case FindKey.Closed: Close(); return true;
                    case FindKey.Kept: return true;
                    case FindKey.Next: direction = 1; break;
                    case FindKey.Previous: direction = -1; break;
                    case FindKey.Unhandled: return false;
                }
            } else if (IsOpenKey(input)) {
                _bar.Start();
            } else if (_bar.Active && Escape.Matches(input)) {
                _bar.Clear();
                return true;
            } else if (_bar.Active && typeAhead && (input.IsText || input.Kind == InputEventKind.Paste)) {
                // The first keystroke of a new filter belongs to the control, even if it is n or N.
                _bar.Clear();
                return false;
            } else if (_bar.Active && Next.Matches(input)) {
                direction = 1;
            } else if (_bar.Active && Previous.Matches(input)) {
                direction = -1;
            } else {
                return false;
            }
            int row = _bar.SearchRows(count, matches, cursor, direction);
            _scannedCursor = row >= 0 ? row : cursor;
            _scannedCount = count;
            if (row >= 0) { select(row); }
            return true;
        }

        internal bool TakesEditingKey(KeyChord chord) => Open && (FindBar.TakesEditingKey(chord) || chord.Equals(ControlF));

        internal bool Takes(KeyChord chord, bool typeAhead) => Enabled && (Open ? TakesEditingKey(chord)
            : IsOpenKey(chord) || (_bar.Active && (chord.Equals(Escape) || !typeAhead && (chord.Equals(Next) || chord.Equals(Previous)))));

        // Returns whether the find editor owns the footer.
        internal bool AddKeys(List<KeyBinding> keys, PromptLabels labels, bool typeAhead) {
            if (!Enabled) { return false; }
            if (_bar.Open) { FindBar.AddKeys(keys, labels); return true; }
            keys.Add(new KeyBinding(labels.KeySearch, () => { }, Slash, ControlF) { KeyText = "/", Order = 30 });
            if (!typeAhead && _bar.Active) {
                keys.Add(new KeyBinding(labels.KeyNext, () => { }, Next) { Order = 31 });
                keys.Add(new KeyBinding(labels.KeyPrevious, () => { }, Previous) { Order = 32 });
            }
            return false;
        }

        internal void Refresh(int count, int cursor, Func<int, string, bool> matches, bool contentChanged = false) {
            if (!Open) { return; }
            if (contentChanged || count != _scannedCount) { _bar.SearchRows(count, matches, cursor, 0); }
            else if (cursor != _scannedCursor) { _bar.AnchorRow(cursor); }
            _scannedCursor = cursor;
            _scannedCount = count;
        }

        internal void Draw(Region row, RenderContext context) => _bar.Draw(row, context, PromptLabels.For(context.Profile.Language, context.Profile.Glyphs));

        internal void Close() { if (_bar.Open) { _bar.Close(true); } }

        // Closes the bar and forgets the query, for a dropdown that closes and has no n or N to repeat it.
        internal void Discard() => _bar.Clear();

        internal Region ReserveRow(Region region, RenderContext context, bool focused) {
            if (!Open || !focused || region.Height < 1) { return region; }
            int height = region.Height - 1;
            Draw(region.Sub(0, height, region.Width, 1), context);
            return region.Sub(0, 0, region.Width, height);
        }
    }
}
