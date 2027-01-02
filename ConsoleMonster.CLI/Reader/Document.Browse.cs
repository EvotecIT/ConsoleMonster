using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using ConsoleMonster.Canvas;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Rendering;
using ConsoleMonster.Sessions;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Reader {
    internal sealed partial class Document {
        private CastPreview? _playback;

        internal bool Browse(int? columns, CancellationToken token) {
            if (_grid == null && _tree == null && _playback == null) { return false; }
            using var grid = _grid == null ? null : new DataGrid("records", _grid) { Height = 1000, QuickSearch = false, Find = true };
            IWidget body = grid != null ? grid : _tree != null
                ? new TreeSelect("structure", _tree) { Height = 1000, Find = true }
                : _playback!;
            var state = new AppState();
            var options = new ConsoleAppOptions {
                Live = new LiveSessionOptions { HandleCancelKey = false },
                HandleInput = (app, input) => {
                    if (!input.IsText || input.Char != 'q' || body is InputControl control && control.TakesEditingKey(new KeyChord('q'))) { return false; }
                    app.RequestExit();
                    return true;
                }
            };
            string hint = grid != null ? "F3 sort  F4 reverse" : _tree != null ? "Left/Right fold  Enter open" : "Playback";
            var layout = new Rows()
                .Add(new HeaderBar(Markup.Escape(Title)) { HeaderRight = hint + "  q close" }, LayoutSize.Fixed(1))
                .Add(new ReaderViewport(body, columns, fill: true), LayoutSize.Fraction());
            ConsoleApp.Run(layout, state, options, token);
            return true;
        }

        // A live session always tracks the physical terminal. Only the document has a width cap.
        internal static IWidget Constrain(IWidget content, int? columns) =>
            columns.HasValue ? new ReaderViewport(content, columns) : content;

        private sealed class ReaderViewport : IContainer {
            private readonly int _maximum;
            private readonly bool _fill;
            public IReadOnlyList<IWidget> Children { get; }

            internal ReaderViewport(IWidget content, int? columns, bool fill = false) {
                _maximum = columns ?? int.MaxValue;
                _fill = fill;
                Children = new[] { content };
            }

            public Size Measure(Constraints constraints, RenderContext context) {
                int width = Math.Min(constraints.MaxWidth, _maximum);
                // A fractional application row takes the remaining height. Don't ask the outer app
                // to scroll a second time around a grid or tree with its own scrolling viewport.
                if (_fill) { return new Size(width, Math.Min(1, constraints.MaxHeight)); }
                Size size = Children[0].Measure(constraints.Width(width), context);
                if (constraints.IsHeightUnbounded && width != Constraints.Unbounded &&
                    (size.Height > 131072 || (long)size.Height * width > Terminal.MaxLineCells)) {
                    throw new InvalidDataException("This layout exceeds 131,072 rows or 4,194,304 cells.");
                }
                return size;
            }

            public void Render(Region region, RenderContext context) =>
                Children[0].Render(region.Sub(0, 0, Math.Min(_maximum, region.Width), region.Height), context);
        }

        private sealed class CastPreview : IWidget {
            private readonly SessionRecording.PlaybackCursor _cursor;
            internal CastPreview(SessionRecording recording) => _cursor = new SessionRecording.PlaybackCursor(recording);

            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(1, constraints.MaxHeight));

            public void Render(Region region, RenderContext context) {
                CellBuffer frame = _cursor.Advance(context.Elapsed);
                for (int y = 0; y < Math.Min(frame.Height, region.Height); y++) {
                    for (int x = 0; x < Math.Min(frame.Width, region.Width); x++) {
                        Cell cell = frame[x, y];
                        if (!cell.IsContinuation) {
                            region.Put(x, y, TextSanitizer.Clean(cell.Glyph), cell.Style.WithLink(null), cell.Width);
                        }
                    }
                }
            }
        }
    }
}
