using System.Collections.Generic;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Text {
    // One segmentation of the whole line, independent of its style boundaries.
    internal sealed class StyledLineMap {
        private StyledLine _line;
        // Where each span starts, so a cut deep in a long line does not walk every span before it.
        private int[] _starts;
        internal StyledLineMap(StyledLine line, TerminalWidthProfile? profile = null) {
            _line = line;
            _starts = Starts(line);
            Text = line.PlainText;
            Clusters = new List<TextCluster>(DisplayWidth.Clusters(Text, profile ?? DisplayWidth.Profile));
            foreach (TextCluster cluster in Clusters) Width += cluster.Width;
        }
        internal string Text { get; }

        // Called before a line is cut: each piece keeps the whole address it was cut from.
        internal void AttachLinks() {
            _line = Rendering.HyperlinkText.Attach(_line, Text);
            _starts = Starts(_line);
        }

        private static int[] Starts(StyledLine line) {
            int[] starts = new int[line.Count];
            int offset = 0;
            for (int i = 0; i < starts.Length; i++) {
                starts[i] = offset;
                offset += line[i].Text.Length;
            }
            return starts;
        }

        // The span that holds a text position, or the number of spans when it is past the end.
        private int SpanAt(int position) {
            int low = 0, high = _starts.Length;
            while (low < high) {
                int middle = (low + high) / 2;
                if (_starts[middle] + _line[middle].Text.Length <= position) { low = middle + 1; } else { high = middle; }
            }
            return low;
        }

        internal List<TextCluster> Clusters { get; }
        internal int Width { get; }

        internal bool IsSpace(int index) {
            TextCluster cluster = Clusters[index];
            return cluster.Length == 1 && (Text[cluster.Start] == ' ' || Text[cluster.Start] == '\t');
        }

        internal StyledLine Slice(int start, int end) {
            if (start >= end) {
                return StyledLine.Empty;
            }
            int first = Clusters[start].Start;
            TextCluster last = Clusters[end - 1];
            int limit = last.Start + last.Length;
            List<TextSpan> spans = new List<TextSpan>();
            for (int i = SpanAt(first); i < _starts.Length && _starts[i] < limit; i++) {
                TextSpan span = _line[i];
                int offset = _starts[i];
                int left = System.Math.Max(first, offset);
                int right = System.Math.Min(limit, offset + span.Text.Length);
                if (right > left) {
                    spans.Add(new TextSpan(span.Text.Substring(left - offset, right - left), span.Style));
                }
            }
            return new StyledLine(spans);
        }

        internal Style StyleAt(int index) {
            int span = SpanAt(Clusters[index].Start);
            return span < _starts.Length ? _line[span].Style : Style.Plain;
        }

        internal int PrefixEnd(int start, int budget) {
            int end = start;
            while (end < Clusters.Count && Clusters[end].Width <= budget) {
                budget -= Clusters[end].Width;
                end++;
            }
            return end;
        }
    }
}
