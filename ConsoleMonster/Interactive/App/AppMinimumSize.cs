using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Input;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Interactive {
    /// <summary>Keeps a too-small app readable without unmounting or discarding its focused control.</summary>
    internal sealed class AppMinimumSize : IContainer {
        private readonly IWidget _content;
        private readonly int _width, _height;
        private readonly Action<bool> _small;
        private readonly string _message;
        internal AppMinimumSize(IWidget content, int width, int height, KeyChord? exit, Action<bool> small) {
            _content = content; _width = width; _height = height; _small = small;
            // The app's own keys rest while it is not shown; Ctrl+C always leaves.
            string leave = (exit ?? new KeyChord(ConsoleKey.C, KeyModifiers.Control)).ToString();
            _message = "Make the window larger (" + width + " columns, " + height + " rows). " + leave + " closes.";
        }
        public IReadOnlyList<IWidget> Children => new[] { _content };
        public Size Measure(Constraints constraints, RenderContext context) {
            return (Small(constraints.MaxWidth, constraints.MaxHeight, context) ? Message : _content).Measure(constraints, context);
        }
        public void Render(Region region, RenderContext context) {
            bool small = Small(region.Width, region.Height, context);
            _small(small);
            (small ? Message : _content).Render(region, context);
        }
        private IWidget Message => TextBlock.Plain(_message, ThemeToken.Muted);
        // The minimum is about the window; an inline app is drawn in only some of its rows.
        private bool Small(int width, int height, RenderContext context) {
            Size window = context.Window ?? new Size(width, height);
            return window.Width < _width || window.Height < _height;
        }
    }
}
