using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Rendering;
using ConsoleMonster.Text;

namespace ConsoleMonster.Live {
    /// <summary>A single one-shot write, prepared before admission so a stop either accepts all of it or none of it.</summary>
    internal sealed class ConsoleWriteBlock {
        private readonly IReadOnlyList<CellBuffer>? _blocks;
        private readonly IReadOnlyList<StyledLine>? _lines;
        private readonly bool _newLine;
        private int _written;

        internal ConsoleWriteBlock(IEnumerable<CellBuffer> blocks) { _blocks = new List<CellBuffer>(blocks); }

        internal ConsoleWriteBlock(IEnumerable<StyledLine> lines, bool newLine) {
            _lines = new List<StyledLine>(lines);
            _newLine = newLine;
        }

        /// <param name="output">The output.</param>
        /// <param name="resume">Whether a write after a failed one continues with the part that failed.</param>
        internal void Write(ITerminalOutput output, bool resume = false) {
            int first = resume ? _written : 0;
            if (_blocks != null) {
                for (int i = first; i < _blocks.Count; i++) {
                    output.WriteBlock(_blocks[i]);
                    if (resume) { _written = i + 1; }
                }
            } else if (_lines != null) {
                for (int i = first; i < _lines.Count; i++) {
                    if (i < _lines.Count - 1 || _newLine) { output.WriteLine(_lines[i]); }
                    else { output.WriteInline(_lines[i]); }
                    if (resume) { _written = i + 1; }
                }
            }
        }
    }
}
