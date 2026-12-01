using System;
using System.Collections.Generic;

namespace ConsoleMonster.Widgets {
    public sealed partial class CodeView {
        private string? _originalText;

        internal string OriginalText => _originalText ?? Text;
        internal string AnalysisSource => _highlightSource?.OriginalText ?? OriginalText;
        internal int SourceFirstLine => _sourceOffset + 1;

        /// <summary>Creates an excerpt from an inclusive, one-based range of source lines.</summary>
        /// <param name="text">The original source.</param>
        /// <param name="first">First source line.</param>
        /// <param name="last">Last source line, or null for the rest of the source.</param>
        /// <param name="language">Language or Auto.</param>
        /// <param name="path">Source path for language detection.</param>
        public static CodeView FromLines(string text, int first, int? last = null, string? language = null, string? path = null) {
            if (first < 1) { throw new ArgumentOutOfRangeException(nameof(first)); }
            if (last < first) { throw new ArgumentOutOfRangeException(nameof(last)); }
            CodeView source = For(text ?? string.Empty, language, path);
            List<int> starts = LineStarts(source.Text);
            int end = last ?? starts.Count;
            if (first > end || end > starts.Count) {
                throw new ArgumentOutOfRangeException(nameof(first), "The range must be within the source.");
            }
            string original = Slice(source.Text, starts, first - 1, end - first + 1);
            return new CodeView(DisplaySlice(original), source.Highlighter) {
                FirstLine = first, LineNumbers = true, _highlightSource = source, _sourceOffset = first - 1, _originalText = original
            };
        }

        /// <summary>Splits the displayed source into slides, keeping the original line numbers and marked lines.</summary>
        /// <remarks>The returned pages share highlighting through the last displayed line of the source range.</remarks>
        /// <param name="linesPerPage">Maximum source lines per page. A wrapped line may occupy several display rows.</param>
        public IReadOnlyList<CodeView> Paginate(int linesPerPage) {
            if (linesPerPage < 1) { throw new ArgumentOutOfRangeException(nameof(linesPerPage)); }
            var pages = new List<CodeView>();
            string original = OriginalText;
            List<int> starts = LineStarts(original);
            if (starts.Count == 0) { return new[] { this }; }
            CodeView source = _highlightSource ?? this;
            int total = starts.Count;
            int limit = Math.Min(Math.Max(1, MaxLines), total);
            CodeStructure? structure = limit > linesPerPage ? Structure : null;
            for (int start = 0; start < limit;) {
                int end = start + Math.Min(linesPerPage, limit - start);
                if (end < limit) {
                    int minimum = linesPerPage / 2 + linesPerPage % 2;
                    end = structure == null ? IndentBreak(original, starts, start, end, minimum)
                        : structure.BreakBefore(_sourceOffset + start + 1, _sourceOffset + end + 1, minimum, linesPerPage) - _sourceOffset - 1;
                }
                string piece = Slice(original, starts, start, end - start);
                pages.Add(new CodeView(DisplaySlice(piece), Highlighter) {
                    FirstLine = FirstLine + start, LineNumbers = LineNumbers, Wrap = Wrap, MaxLines = end - start, Title = Title,
                    _structure = _structure, IndentationGuides = IndentationGuides, _originalText = piece,
                    _highlightSource = source, _sourceOffset = _sourceOffset + start, _sourceLimit = _sourceOffset + limit,
                    _omittedLines = end == limit ? total - limit + _omittedLines : 0
                }.CopyRanges(_ranges));
                start = end;
            }
            return pages.AsReadOnly();
        }

        private static int IndentBreak(string source, List<int> starts, int first, int next, int minimum) {
            int? nestedDedent = null;
            int? blankBoundary = null;
            for (int candidate = next; candidate >= first + minimum; candidate--) {
                int previous = starts[candidate - 1];
                int current = starts[candidate];
                int previousIndent = LeadingIndent(source, previous, out bool blank);
                int indent = LeadingIndent(source, current, out bool nextBlank, out int content);
                if (nextBlank || ")]}".IndexOf(source[content]) >= 0) { continue; }
                if (indent == 0 && (blank || previousIndent > 0)) { return candidate; }
                if (blank) { blankBoundary ??= candidate; }
                if (indent < previousIndent) { nestedDedent ??= candidate; }
            }
            return blankBoundary ?? nestedDedent ?? next;
        }

        internal static int LeadingIndent(string text, int start, out bool blank) => LeadingIndent(text, start, out blank, out _);

        private static int LeadingIndent(string text, int start, out bool blank, out int content) {
            int width = 0;
            while (start < text.Length && (text[start] == ' ' || text[start] == '\t')) {
                width += text[start++] == '\t' ? 4 - width % 4 : 1;
            }
            blank = start == text.Length || text[start] == '\r' || text[start] == '\n';
            content = start;
            return width;
        }

        internal static List<int> LineStarts(string source) {
            var starts = new List<int>();
            if (source.Length != 0) { starts.Add(0); }
            for (int index = 0; index < source.Length; index++) {
                if (NextLineBreak(source, ref index) && index + 1 < source.Length) { starts.Add(index + 1); }
            }
            return starts;
        }

        private static string Slice(string source, List<int> starts, int first, int count) {
            int last = first + count;
            return source.Substring(starts[first], (last < starts.Count ? starts[last] : source.Length) - starts[first]);
        }

        internal string VisibleSource(out int lines) {
            int limit = Math.Max(1, MaxLines);
            int end = Cut(OriginalText, limit);
            string source = end < OriginalText.Length ? OriginalText.Substring(0, end) : OriginalText;
            lines = TotalLines(source);
            return source;
        }

        private static bool NextLineBreak(string source, ref int index) {
            if (source[index] == '\n') { return true; }
            if (source[index] != '\r') { return false; }
            if (index + 1 < source.Length && source[index + 1] == '\n') { index++; }
            return true;
        }

        private static string DisplaySlice(string text) {
            string normalized = NormalizeSource(text);
            return normalized.EndsWith("\n", StringComparison.Ordinal) ? normalized : normalized + "\n";
        }
        private static string NormalizeSource(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
    }
}
