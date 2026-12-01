using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ConsoleMonster.Widgets {
    public sealed partial class CodeView {
        /// <summary>Creates an excerpt from an inclusive, one-based range of source lines.</summary>
        /// <param name="text">The original source.</param>
        /// <param name="first">First source line.</param>
        /// <param name="last">Last source line, or null for the rest of the source.</param>
        /// <param name="language">Language or Auto.</param>
        /// <param name="path">Source path for language detection.</param>
        public static CodeView FromLines(string text, int first, int? last = null, string? language = null, string? path = null) {
            if (first < 1) { throw new ArgumentOutOfRangeException(nameof(first)); }
            if (last < first) { throw new ArgumentOutOfRangeException(nameof(last)); }
            CodeView source = For(NormalizeSource(text ?? string.Empty), language, path);
            using (StringReader reader = new StringReader(source.Text)) {
                StringBuilder lines = new StringBuilder();
                int count = 0;
                for (int n = 1; n <= (last ?? int.MaxValue); n++) {
                    string? line = reader.ReadLine();
                    if (line == null) { break; }
                    if (n < first) { continue; }
                    lines.Append(line).Append('\n');
                    count++;
                }
                if (count == 0 || (last.HasValue && count != last.Value - first + 1)) {
                    throw new ArgumentOutOfRangeException(nameof(first), "The range must be within the source.");
                }
                return new CodeView(lines.ToString(), source.Highlighter) {
                    FirstLine = first, LineNumbers = true, _highlightSource = source, _sourceOffset = first - 1
                };
            }
        }

        /// <summary>Splits the displayed source into slides, keeping the original line numbers and marked lines.</summary>
        /// <remarks>The returned pages share highlighting through the last displayed line of the source range.</remarks>
        /// <param name="linesPerPage">Maximum source lines per page. A wrapped line may occupy several display rows.</param>
        public IReadOnlyList<CodeView> Paginate(int linesPerPage) {
            if (linesPerPage < 1) { throw new ArgumentOutOfRangeException(nameof(linesPerPage)); }
            List<CodeView> pages = new List<CodeView>();
            int seen = 0;
            string sourceText = NormalizeSource(Text);
            CodeView source = _highlightSource ?? (ReferenceEquals(sourceText, Text) ? this : new CodeView(sourceText, Highlighter));
            int total = TotalLines(sourceText);
            int limit = Math.Min(Math.Max(1, MaxLines), total);
            using (StringReader reader = new StringReader(sourceText)) {
                while (seen < limit) {
                    StringBuilder text = new StringBuilder();
                    int count = 0;
                    while (count < linesPerPage && seen + count < limit) {
                        string? line = reader.ReadLine();
                        if (line == null) { break; }
                        text.Append(line).Append('\n');
                        count++;
                    }
                    if (count == 0) { break; }
                    pages.Add(new CodeView(text.ToString(), Highlighter) {
                        FirstLine = FirstLine + seen, LineNumbers = LineNumbers, Wrap = Wrap, MaxLines = count, Title = Title,
                        _highlightSource = source, _sourceOffset = _sourceOffset + seen, _sourceLimit = _sourceOffset + limit,
                        _omittedLines = seen + count == limit ? total - limit + _omittedLines : 0
                    }.CopyRanges(_ranges));
                    seen += count;
                }
            }
            if (pages.Count == 0) { pages.Add(this); }
            return pages.AsReadOnly();
        }

        private static string NormalizeSource(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
    }
}
