using System;
using System.Collections.Generic;
using System.Management.Automation.Language;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    internal static class PowerShellFunctionHelp {
        internal static int FirstLine(string source, Token[] tokens, FunctionDefinitionAst function) {
            int functionLine = function.Extent.StartLineNumber;
            List<int> starts = CodeView.LineStarts(source);
            int before = Array.FindLastIndex(tokens, token => token.Extent.EndOffset <= function.Extent.StartOffset
                && token.Kind != TokenKind.NewLine && token.Kind != TokenKind.LineContinuation);
            if (before < 0 || !IsStandaloneComment(tokens[before], starts, source)
                || functionLine - tokens[before].Extent.EndLineNumber > 2
                || functionLine <= tokens[before].Extent.EndLineNumber) { return functionLine; }

            Token last = tokens[before];
            Token first = last;
            if (last.Text.StartsWith("#", StringComparison.Ordinal)) {
                for (int i = before - 1; i >= 0; i--) {
                    Token earlier = tokens[i];
                    if (earlier.Kind == TokenKind.NewLine) { continue; }
                    if (earlier.Extent.EndLineNumber + 1 != first.Extent.StartLineNumber
                        || !IsStandaloneComment(earlier, starts, source)
                        || !earlier.Text.StartsWith("#", StringComparison.Ordinal)) { break; }
                    first = earlier;
                }
            }

            // Ask PowerShell whether the original comment group is help. The stub isolates it from any in-body help.
            string comments = source.Substring(first.Extent.StartOffset, last.Extent.EndOffset - first.Extent.StartOffset);
            ScriptBlockAst help = Parser.ParseInput(comments + "\nfunction Invoke-HelpPlaceholder {}",
                out _, out _);
            var stub = (FunctionDefinitionAst?)help.Find(ast => ast is FunctionDefinitionAst, false);
            return stub?.GetHelpContent() == null ? functionLine : first.Extent.StartLineNumber;
        }

        private static bool IsStandaloneComment(Token token, List<int> starts, string source) {
            if (token.Kind != TokenKind.Comment) { return false; }
            int start = starts[token.Extent.StartLineNumber - 1];
            for (int i = start; i < token.Extent.StartOffset; i++) {
                if (!char.IsWhiteSpace(source[i])) { return false; }
            }
            return true;
        }
    }
}
