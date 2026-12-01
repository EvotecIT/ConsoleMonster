using System;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    /// <summary>A compact completion line with a status, literal item and target, and a fixed right-aligned duration column.</summary>
    public sealed class RunCompletion : IWidget {
        private readonly RunItemSnapshot _item;
        internal string GroupTitle => _item.Item.Label;
        /// <summary>Creates a line over an immutable completed item.</summary>
        /// <param name="item">The completion to display. Full detail remains in the run snapshot and summary.</param>
        public RunCompletion(RunItemSnapshot item) { _item = item ?? throw new ArgumentNullException(nameof(item)); }
        // The word after the symbol in output without colour, so a log line keeps its outcome: the plain markers' words.
        internal static string PlainWord(StatusKind status) {
            switch (status) {
                case StatusKind.Pass: return "OK";
                case StatusKind.Fail: return "ERR";
                case StatusKind.Warn: return "WARN";
                case StatusKind.Error: return "ERROR";
                case StatusKind.Investigate: return "REVIEW";
                case StatusKind.NotRun: return "NOTRUN";
                default: return "SKIP";
            }
        }

        /// <inheritdoc />
        public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(1, constraints.MaxHeight));
        /// <inheritdoc />
        public void Render(Region region, RenderContext context) {
            if (region.Width == 0 || region.Height == 0) { return; }
            Style muted = context.Style(ThemeToken.Muted);
            Style state = context.Style(_item.Status.ToToken());
            string tag = context.Glyphs.StatusSymbol(_item.Status);
            bool plain = context.Depth == ColorDepth.None || context.Profile.Mode == OutputMode.Plain;
            if (plain) {
                tag += " " + PlainWord(_item.Status);
            }
            string duration = NumberFormat.Duration(_item.Duration);
            int durationWidth = Math.Min(region.Width, Math.Max(7, DisplayWidth.Measure(duration)));
            int bodyWidth = Math.Max(0, region.Width - durationWidth - 2);
            // The widest plain tag ("? REVIEW") and a space.
            int prefixWidth = plain ? 9 : 2;
            region.Write(0, 0, TextWrapper.Truncate(tag + " ", Math.Min(prefixWidth, bodyWidth), context.Ellipsis), state);
            int x = prefixWidth;
            int available = Math.Max(0, bodyWidth - x);
            int nameWidth = Math.Min(40, Math.Max(0, available * 11 / 20));
            int targetWidth = Math.Min(18, Math.Max(0, available / 5));
            string target = OneLine(_item.Item.Target);
            region.Write(x, 0, TextWrapper.Truncate(OneLine(_item.Item.Label), nameWidth, context.Ellipsis), _item.Status == StatusKind.Fail || _item.Status == StatusKind.Warn ? state : context.Style(ThemeToken.Text));
            x += nameWidth + 3;
            if (target.Length > 0) {
                region.Write(x, 0, TextWrapper.Truncate(target, targetWidth, context.Ellipsis), muted);
                x += targetWidth + 3;
            }
            if (_item.Detail.Length > 0) {
                region.Write(x, 0, TextWrapper.Truncate(OneLine(_item.Detail), Math.Max(0, bodyWidth - x), context.Ellipsis), muted);
            }
            duration = TextWrapper.Truncate(duration, durationWidth, context.Ellipsis);
            region.Write(region.Width - DisplayWidth.Measure(duration), 0, TextWrapper.Truncate(duration, durationWidth, context.Ellipsis), muted);
        }
        private static string OneLine(string value) => value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
    }
}
