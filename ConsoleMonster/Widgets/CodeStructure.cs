using System;
using System.Collections.Generic;
using System.Linq;

namespace ConsoleMonster.Widgets {
    /// <summary>A one-based inclusive range in the original code source.</summary>
    public readonly struct CodeLineRange {
        /// <summary>Defines the original boundaries of a source block.</summary>
        public CodeLineRange(int firstLine, int lastLine) {
            if (firstLine < 1) { throw new ArgumentOutOfRangeException(nameof(firstLine)); }
            if (lastLine < firstLine) { throw new ArgumentOutOfRangeException(nameof(lastLine)); }
            FirstLine = firstLine;
            LastLine = lastLine;
        }

        /// <summary>The first source line.</summary>
        public int FirstLine { get; }
        /// <summary>The last source line.</summary>
        public int LastLine { get; }
    }

    /// <summary>A vertical scope guide in the original code source.</summary>
    public readonly struct CodeScope {
        /// <summary>Defines a scope body, its zero-based display column and nesting depth.</summary>
        public CodeScope(CodeLineRange lines, int column, int depth) {
            if (column < 0) { throw new ArgumentOutOfRangeException(nameof(column)); }
            if (depth < 0) { throw new ArgumentOutOfRangeException(nameof(depth)); }
            Lines = lines;
            Column = column;
            Depth = depth;
        }

        /// <summary>The lines inside the scope.</summary>
        public CodeLineRange Lines { get; }
        /// <summary>The display column inside the code area.</summary>
        public int Column { get; }
        /// <summary>The zero-based nesting depth.</summary>
        public int Depth { get; }
    }

    /// <summary>Optional syntax information from a source parser, using positions in the original input.</summary>
    public sealed class CodeStructure {
        /// <summary>Creates a reusable structure for excerpts and pages of one source document.</summary>
        public CodeStructure(IEnumerable<CodeLineRange> blocks, IEnumerable<CodeScope> scopes) {
            if (blocks == null) { throw new ArgumentNullException(nameof(blocks)); }
            if (scopes == null) { throw new ArgumentNullException(nameof(scopes)); }
            Blocks = Array.AsReadOnly(blocks.OrderBy(block => block.FirstLine).ToArray());
            Scopes = Array.AsReadOnly(scopes.OrderBy(scope => scope.Column).ThenBy(scope => scope.Depth).ToArray());
        }

        /// <summary>Blocks kept together on a page when possible.</summary>
        public IReadOnlyList<CodeLineRange> Blocks { get; }
        /// <summary>Scope guides supplied by the parser.</summary>
        public IReadOnlyList<CodeScope> Scopes { get; }

        internal int BreakBefore(int first, int next, int minimum, int pageSize) {
            foreach (CodeLineRange block in Blocks) {
                if (block.FirstLine >= next) { break; }
                if (block.FirstLine >= first + minimum && block.LastLine >= next
                    && block.LastLine - block.FirstLine < pageSize) { return block.FirstLine; }
            }
            return next;
        }
    }
}
