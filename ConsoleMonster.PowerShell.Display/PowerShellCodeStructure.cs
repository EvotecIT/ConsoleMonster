using System;
using System.Collections.Generic;
using System.Management.Automation.Language;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell.Display {
    /// <summary>Reads PowerShell block and scope positions without executing the source.</summary>
    public static class PowerShellCodeStructure {
        /// <summary>Analyzes source for a code view. Invalid syntax can use the view's indentation fallback.</summary>
        public static CodeStructure? Analyze(string source) {
            if (source == null) { throw new ArgumentNullException(nameof(source)); }
            ScriptBlockAst syntax = Parser.ParseInput(source, out _, out ParseError[] errors);
            return errors.Length == 0 ? Analyze(syntax, source) : null;
        }

        internal static CodeStructure Analyze(ScriptBlockAst syntax, string source) {
            var blocks = new List<CodeLineRange>();
            var scopes = new List<CodeScope>();
            List<int> starts = CodeView.LineStarts(source);
            foreach (Ast node in syntax.FindAll(node => node is StatementAst || IsScope(node), true)) {
                IScriptExtent extent = node.Extent;
                int start = extent.StartLineNumber;
                int end = extent.EndLineNumber;
                if (end > start && (node is FunctionDefinitionAst
                    || node is NamedBlockAst && ReferenceEquals(node.Parent, syntax)
                    || node is StatementAst && node.Parent is NamedBlockAst && ReferenceEquals(node.Parent.Parent, syntax))) {
                    blocks.Add(new CodeLineRange(start, end));
                }
                if (end - start < 2 || start < 1 || start > starts.Count || !IsScope(node)) { continue; }
                int depth = 0;
                int column = CodeView.LeadingIndent(source, starts[start - 1], out _);
                for (Ast? parent = node.Parent; parent != null; parent = parent.Parent) {
                    if (IsScope(parent) && parent.Extent.StartLineNumber < start) { depth++; }
                }
                scopes.Add(new CodeScope(new CodeLineRange(start + 1, end - 1), column, depth));
            }
            return new CodeStructure(blocks, scopes);
        }

        private static bool IsScope(Ast node) => node is StatementBlockAst || node is HashtableAst || node is NamedBlockAst named && !named.Unnamed
            || node is ScriptBlockAst && node.Parent != null;
    }
}
