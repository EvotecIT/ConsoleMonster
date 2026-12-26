using System;
using System.Collections.Generic;
using System.Management.Automation;
using System.Management.Automation.Host;
using System.Text;
using System.Text.RegularExpressions;
using ConsoleMonster.Canvas;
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

        /// <summary>Whether something shown is missing, because of the object limit or <see cref="MaxLines"/>.</summary>
        internal bool Cut { get; private set; }

        internal void Add(CellBuffer view) {
            if (_lines >= MaxLines) { Cut = true; return; }
            _lines += view.Height;
            _parts.Add(view.ToPlainText());
        }

        internal void Add(PSObject value, int limit) {
            if (_objects >= limit) {
                Cut = true;
                // Without its closing records PowerShell refuses a table that was cut.
                if (!Closes(value)) { return; }
            } else { _objects++; }
            _parts.Add(value);
        }

        internal void Trim(int limit) {
            if (_objects <= limit) { return; }
            int kept = 0;
            Cut = _parts.RemoveAll(part => part is PSObject value && !Closes(value) && ++kept > limit) > 0 || Cut;
            _objects = limit;
        }

        private static bool Closes(PSObject value) {
            string? name = value.BaseObject.GetType().FullName;
            return name == FormatRecords + "FormatEndData" || name == FormatRecords + "GroupEndData";
        }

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
                text.Append(part is string view ? view : ((ConsoleRendering)((PSObject)part).BaseObject).ToText(host));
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
