using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    public sealed partial class CodeView {
        private static readonly ThemeToken[] GuideTones = {
            ThemeToken.Series1, ThemeToken.Series2, ThemeToken.Series3, ThemeToken.Series4
        };
        private Lazy<IReadOnlyList<CodeScope>> _indentationScopes;

        private static IReadOnlyList<CodeScope> InferIndentation(string text) {
            List<int> starts = LineStarts(text);
            var scopes = new List<CodeScope>();
            var open = new Stack<(int Indent, int Column, int FirstLine, int Depth)>();
            for (int i = 0; i < starts.Count; i++) {
                int indent = LeadingIndent(text, starts[i], out bool blank);
                if (blank) { continue; }
                while (open.Count > 0 && open.Peek().Indent > indent) {
                    var scope = open.Pop();
                    scopes.Add(new CodeScope(new CodeLineRange(scope.FirstLine, i), scope.Column, scope.Depth));
                }
                int parentIndent = open.Count == 0 ? 0 : open.Peek().Indent;
                if (indent > parentIndent) { open.Push((indent, parentIndent, i + 1, open.Count)); }
            }
            foreach (var scope in open) {
                scopes.Add(new CodeScope(new CodeLineRange(scope.FirstLine, starts.Count), scope.Column, scope.Depth));
            }
            return scopes.OrderBy(scope => scope.Column).ThenBy(scope => scope.Depth).ToArray();
        }

        private static IEnumerable<TextSpan> AddGuides(StyledLine line, int sourceLine, int width, IReadOnlyList<CodeScope> scopes, RenderContext context) {
            string text = line.PlainText;
            int indentation = Math.Min(LeadingIndent(text, 0, out bool blank), width);
            var guides = new SortedDictionary<int, int>();
            foreach (CodeScope scope in scopes) {
                if (scope.Column >= width || (!blank && scope.Column >= indentation)) { break; }
                if (scope.Lines.FirstLine <= sourceLine && scope.Lines.LastLine >= sourceLine) {
                    guides[scope.Column] = scope.Depth;
                }
            }
            if (guides.Count == 0) { return line; }

            var result = new List<TextSpan>();
            int offset = 0;
            foreach (KeyValuePair<int, int> guide in guides) {
                if (offset < guide.Key) { result.Add(new TextSpan(new string(' ', guide.Key - offset))); }
                Style style = context.Style(GuideTones[guide.Value % GuideTones.Length]);
                result.Add(new TextSpan(context.Glyphs.Get(Glyph.Separator), style));
                offset = guide.Key + 1;
            }
            foreach (TextSpan span in line) {
                if (offset >= span.Text.Length) { offset -= span.Text.Length; continue; }
                result.Add(new TextSpan(span.Text.Substring(offset), span.Style));
                offset = 0;
            }
            return result;
        }
    }
}
