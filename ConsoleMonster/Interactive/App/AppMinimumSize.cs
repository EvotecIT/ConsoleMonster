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
            // An inline app takes the rows it needs from the window, so only a window without them is too small.
            Size size = _content.Measure(constraints, context);
            return new Size(size.Width, Math.Min(constraints.MaxHeight, Math.Max(size.Height, _height)));
        }
        public void Render(Region region, RenderContext context) {
            bool small = region.Width < _width || region.Height < _height;
            _small(small);
            if (small) { TextBlock.Plain(_message, ThemeToken.Muted).Render(region, context); }
            else { _content.Render(region, context); }
        }
    }
}
