using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;

namespace ConsoleMonster.PowerShell {
    /// <summary>
    /// What a debugger runs: a script file, or a script block together with the text it was written in. PowerShell matches line
    /// breakpoints by file, so a block is parsed again as part of its own file; one typed at the prompt gets an empty
    /// temporary file to set breakpoints on.
    /// </summary>
    internal sealed class DebugTarget : IDisposable {
        private readonly string? _temporary;

        private DebugTarget(string title, string path, string text, ScriptBlock? block, int firstLine, string? temporary) {
            Title = title; Path = path; Text = text; Block = block; FirstLine = firstLine; _temporary = temporary;
        }

        /// <summary>The name in the heading.</summary>
        internal string Title { get; }
        /// <summary>The file breakpoints are set on.</summary>
        internal string Path { get; }
        /// <summary>The whole source, as PowerShell parsed it.</summary>
        internal string Text { get; }
        /// <summary>The block to run, or null to run <see cref="Path"/>.</summary>
        internal ScriptBlock? Block { get; }
        /// <summary>Where the code to run starts in <see cref="Text"/>.</summary>
        internal int FirstLine { get; }

        /// <summary>What to call a file; the temporary one of a typed block has no name worth showing.</summary>
        internal string NameOf(string path) => _temporary != null && string.Equals(path, _temporary, StringComparison.OrdinalIgnoreCase) ? Title : System.IO.Path.GetFileName(path);

        internal static DebugTarget File(string path) {
            // The parser reads the file the way PowerShell does, including its encoding rules.
            ScriptBlockAst ast = Parser.ParseFile(path, out _, out ParseError[] errors);
            ThrowIfInvalid(errors, path);
            string text = ast.Extent.StartScriptPosition.GetFullScript() ?? string.Empty;
            return new DebugTarget(System.IO.Path.GetFileName(path), path, text, null, 1, null);
        }

        /// <summary>The script file's text as it is now and whether it parses, or null for a block and for a file that cannot be read.</summary>
        internal (string Text, bool Valid)? ReadAgain() {
            if (Block != null) { return null; }
            ScriptBlockAst ast = Parser.ParseFile(Path, out _, out ParseError[] errors);
            // A missing or locked file is reported as an error of an empty script.
            if (errors.Any(error => error.ErrorId == "FileReadError")) { return null; }
            return (ast.Extent.StartScriptPosition.GetFullScript() ?? string.Empty, errors.Length == 0);
        }

        internal static DebugTarget ForBlock(ScriptBlock block) {
            if (!(block.Ast is ScriptBlockAst body)) { throw new PSArgumentException("Only a script block can be debugged, not a function definition.", "ScriptBlock"); }
            // Inside a nested block, $using: belongs to the command that takes the block, such as ForEach-Object -Parallel.
            if (body.Find(ast => ast is UsingExpressionAst, false) is Ast use) {
                throw new PSArgumentException(use.Extent.Text + " is not available while debugging. Pass the value with ArgumentList or Parameters and a param() block.", "ScriptBlock");
            }
            Ast root = body;
            while (root.Parent != null) { root = root.Parent; }
            string text = root.Extent.StartScriptPosition.GetFullScript() ?? root.Extent.Text;
            string? file = block.File;
            string? temporary = null;
            if (string.IsNullOrEmpty(file) || !System.IO.File.Exists(file)) {
                file = temporary = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ConsoleMonster-" + Guid.NewGuid().ToString("N") + ".ps1");
            }
            try {
                // Empty: PowerShell only checks that the file exists, and the source may hold a password others could read there.
                if (temporary != null) { new FileStream(temporary, FileMode.CreateNew).Dispose(); }
                ScriptBlockAst parsed = Parser.ParseInput(text, file!, out _, out ParseError[] errors);
                ThrowIfInvalid(errors, "ScriptBlock");
                int start = body.Extent.StartOffset;
                int end = body.Extent.EndOffset;
                ScriptBlockAst copy = (ScriptBlockAst?)parsed.Find(ast => ast is ScriptBlockAst && ast.Extent.StartOffset == start && ast.Extent.EndOffset == end, true) ?? parsed;
                string title = temporary == null ? System.IO.Path.GetFileName(file!) : "Script block";
                return new DebugTarget(title, file!, text, copy.GetScriptBlock(), body.Extent.StartLineNumber, temporary);
            } catch {
                if (temporary != null) { System.IO.File.Delete(temporary); }
                throw;
            }
        }

        private static void ThrowIfInvalid(ParseError[] errors, string name) {
            if (errors.Length > 0) { throw new ParseException(errors); }
        }

        /// <summary>
        /// The lines PowerShell can stop on. Blank lines, comments, function headings and lone braces never run, so a breakpoint
        /// there would silently do nothing.
        /// </summary>
        internal static SortedSet<int> StatementLines(string text) {
            SortedSet<int> lines = new SortedSet<int>();
            ScriptBlockAst ast = Parser.ParseInput(text, out _, out _);
            foreach (Ast statement in ast.FindAll(node => node is StatementAst, true)) {
                // The condition of a loop or an if is a statement of its own, on the line PowerShell stops at.
                bool container = statement is LabeledStatementAst || statement is IfStatementAst || statement is TryStatementAst || statement is TrapStatementAst
                    || statement is BlockStatementAst || statement is DataStatementAst || statement is FunctionDefinitionAst || statement is TypeDefinitionAst || statement is UsingStatementAst;
                if (!container && !InParameters(statement)) { lines.Add(statement.Extent.StartLineNumber); }
            }
            return lines;
        }

        private static bool InParameters(Ast node) {
            for (Ast? at = node.Parent; at != null && !(at is ScriptBlockAst); at = at.Parent) { if (at is ParamBlockAst) { return true; } }
            return false;
        }

        /// <summary>The line a breakpoint asked for on <paramref name="line"/> goes to: that line, else the next one that runs, or zero.</summary>
        internal static int Snap(SortedSet<int> lines, int line) => lines.Contains(line) ? line : lines.FirstOrDefault(candidate => candidate > line);

        public void Dispose() {
            if (_temporary == null) { return; }
            try { System.IO.File.Delete(_temporary); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
        }
    }

    /// <summary>A line to stop at. Instances do not change; the screen replaces them.</summary>
    internal sealed class DebugBreakpoint {
        internal DebugBreakpoint(string path, int line, string? condition = null, bool enabled = true) {
            Path = path; Line = line; Condition = string.IsNullOrWhiteSpace(condition) ? null : condition!.Trim(); Enabled = enabled;
        }
        internal string Path { get; }
        internal int Line { get; }
        /// <summary>A PowerShell expression that must be true to stop, or null.</summary>
        internal string? Condition { get; }
        internal bool Enabled { get; }
        internal string Key => Path + "\n" + Line.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" + Condition;
    }
}
