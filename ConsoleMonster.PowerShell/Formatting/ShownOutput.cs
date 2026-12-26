using System;
using System.Collections.Generic;
using System.Management.Automation;
using System.Management.Automation.Host;
using System.Text;
using System.Text.RegularExpressions;
using ConsoleMonster.PowerShell.Display;

namespace ConsoleMonster.PowerShell {
    /// <summary>
    /// What one command showed, in order: the text of the views ConsoleMonster drew, and the objects, errors and format
    /// records PowerShell drew, which become text only when it is asked for.
    /// </summary>
    internal sealed class ShownOutput {
        // About 20 screens of a very long listing per megabyte; more is of no use on a clipboard.
        internal const int MaxLines = 20000;
        private const string FormatRecords = "Microsoft.PowerShell.Commands.Internal.Format.";
        private static readonly Regex Escapes = new Regex("\u001b(?:\\[[0-?]*[ -/]*[@-~]|\\][^\u0007\u001b]*(?:\u0007|\u001b\\\\))", RegexOptions.CultureInvariant);
        // A string is a drawn view; everything else is PowerShell's to draw.
        private readonly List<object> _parts = new List<object>();
        private int _lines;
        private int _objects;
        // Table and group starts that are kept and not yet closed, innermost last.
        private readonly Stack<string> _open = new Stack<string>();

        /// <summary>Whether something shown is missing, because of the object limit or <see cref="MaxLines"/>.</summary>
        internal bool Cut { get; private set; }

        /// <summary>Adds a drawn view, or a block of one.</summary>
        /// <param name="view">Its text, which may still carry colour codes.</param>
        internal void Add(string view) {
            if (_lines >= MaxLines) { Cut = true; return; }
            _lines++;
            foreach (char character in view) { if (character == '\n') { _lines++; } }
            _parts.Add(view);
        }

        internal void Add(PSObject value, int limit) {
            string? record = Record(value);
            // PowerShell refuses a table whose starts and ends do not match: an end stays exactly when its start did.
            if (record == "FormatEndData" || record == "GroupEndData") {
                string start = record.Replace("End", "Start");
                if (_open.Count > 0 && _open.Peek() == start) { _open.Pop(); _parts.Add(value); }
                return;
            }
            if (_objects >= limit) { Cut = true; return; }
            if (record == "FormatStartData" || record == "GroupStartData") { _open.Push(record); }
            else { _objects++; }
            if (value.BaseObject is ConsoleRendering rendering) { rendering.KeepsText = true; }
            _parts.Add(value);
        }

        internal void Trim(int limit) {
            if (_objects <= limit) { return; }
            object[] parts = _parts.ToArray();
            _parts.Clear();
            _open.Clear();
            _objects = 0;
            foreach (object part in parts) {
                if (part is PSObject value) { Add(value, limit); } else { _parts.Add(part); }
            }
        }

        // The name of a format record, or null for any other object.
        private static string? Record(PSObject value) {
            Type type = value.BaseObject.GetType();
            return type.FullName?.StartsWith(FormatRecords, StringComparison.Ordinal) == true ? type.Name : null;
        }

        private static string Text(ConsoleRendering rendering, PSHost? host) => rendering.Drawn ?? rendering.ToText(host);

        /// <summary>The text without colours, trailing spaces and blank lines around it.</summary>
        /// <param name="host">The host whose width PowerShell's part takes.</param>
        /// <returns>The lines.</returns>
        internal string[] ToLines(PSHost? host) {
            StringBuilder text = new StringBuilder();
            List<PSObject> native = new List<PSObject>();
            void Flush() {
                if (native.Count == 0) { return; }
                int width = HostWidth.Visible(host);
                foreach (PSObject part in ScriptBlock.Create("param($Objects, $Width) $Objects | Microsoft.PowerShell.Utility\\Out-String -Width $Width")
                    .Invoke(native.ToArray(), width > 1 ? width : Terminal.GetCurrentProfile().Width)) {
                    text.Append(part);
                }
                native.Clear();
                Line();
            }
            void Line() { if (text.Length > 0 && text[text.Length - 1] != '\n') { text.Append('\n'); } }
            foreach (object part in _parts) {
                if (part is PSObject value && !(value.BaseObject is ConsoleRendering)) { native.Add(value); continue; }
                Flush();
                text.Append(part is string view ? view : Text((ConsoleRendering)((PSObject)part).BaseObject, host));
                Line();
            }
            Flush();
            List<string> lines = new List<string>();
            foreach (string line in Escapes.Replace(text.ToString(), string.Empty).Replace("\r\n", "\n").Split('\n')) { lines.Add(line.TrimEnd()); }
            while (lines.Count > 0 && lines[lines.Count - 1].Length == 0) { lines.RemoveAt(lines.Count - 1); }
            lines.RemoveRange(0, Math.Max(0, lines.FindIndex(line => line.Length > 0)));
            return lines.ToArray();
        }
    }
}
