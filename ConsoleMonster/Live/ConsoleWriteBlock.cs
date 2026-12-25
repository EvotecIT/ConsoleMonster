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
        /// <param name="record">Whether to remember the parts that were written, so that a write after a failed one continues there.</param>
        internal void Write(ITerminalOutput output, bool record = false) {
            int count = _blocks?.Count ?? _lines?.Count ?? 0;
            VtOutput? terminal = output as VtOutput;
            for (int i = _written; i < count; i++) {
                long accepted = terminal?.Accepted ?? 0;
                try { WritePart(output, i); }
                catch when (record && terminal != null && terminal.Accepted != accepted) {
                    // The writer has this part, and only flushing it failed.
                    _written = i + 1;
                    throw;
                }
                if (record) { _written = i + 1; }
            }
        }

        private void WritePart(ITerminalOutput output, int index) {
            if (_blocks != null) { output.WriteBlock(_blocks[index]); }
            else if (index < _lines!.Count - 1 || _newLine) { output.WriteLine(_lines[index]); }
            else { output.WriteInline(_lines[index]); }
        }
    }
}
