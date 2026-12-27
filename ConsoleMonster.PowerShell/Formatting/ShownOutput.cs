using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management.Automation;
using System.Management.Automation.Host;
using System.Text;
using System.Text.RegularExpressions;
using ConsoleMonster.PowerShell.Display;
using ConsoleMonster.Widgets;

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
        // A View is drawn by ConsoleMonster; everything else is PowerShell's to draw.
        private readonly List<object> _parts = new List<object>();
        private int _lines;
        private int _objects;
        // Table and group starts that are kept and not yet closed, innermost last.
        private readonly Stack<string> _open = new Stack<string>();

        /// <summary>Whether something shown is missing, because of the object limit or <see cref="MaxLines"/>. Nothing is added after a gap.</summary>
        internal bool Cut { get; private set; }

        /// <summary>Adds a drawn view, or a block of one.</summary>
        /// <param name="view">Its text, which may still carry colour codes.</param>
        internal void Add(string view) {
            if (Cut || _lines >= MaxLines) { Cut = true; return; }
            _lines++;
            foreach (char character in view) { if (character == '\n') { _lines++; } }
            _parts.Add(new View(null) { Text = view });
        }

        internal void Add(PSObject value, int limit) {
            View? view = null;
            if (value.BaseObject is ConsoleRendering rendering) {
                // The same rendering can be shown again later, with another look; each showing keeps its own text.
                view = new View(rendering);
                rendering.Drawn = view.Keep;
            }
            Add(view ?? (object)value, limit);
        }

        private void Add(object part, int limit) {
            string? record = part is PSObject value ? Record(value) : null;
            // PowerShell refuses a table whose starts and ends do not match: an end stays exactly when its start did.
            if (record == "FormatEndData" || record == "GroupEndData") {
                if (_open.Count > 0 && _open.Peek() == record.Replace("End", "Start")) { _open.Pop(); _parts.Add(part); }
                return;
            }
            if (Cut || _objects >= limit) { Cut = true; return; }
            if (record == "FormatStartData" || record == "GroupStartData") { _open.Push(record); }
            else { _objects++; }
            _parts.Add(part);
        }

        internal void Trim(int limit) {
            if (_objects <= limit) { return; }
            object[] parts = _parts.ToArray();
            _parts.Clear();
            _open.Clear();
            _objects = 0;
            bool cut = Cut;
            Cut = false;
            foreach (object part in parts) {
                if (part is View view && view.Rendering == null) { if (!Cut) { _parts.Add(part); } }
                else { Add(part, limit); }
            }
            Cut |= cut;
        }

        // One showing of a view; its text is there once it was drawn.
        private sealed class View {
            internal View(ConsoleRendering? rendering) { Rendering = rendering; }
            internal ConsoleRendering? Rendering { get; }
            internal string? Text { get; set; }
            internal void Keep(string text) => Text ??= text;
        }

        // The name of a format record, or null for any other object.
        private static string? Record(PSObject value) {
            Type type = value.BaseObject.GetType();
            return type.FullName?.StartsWith(FormatRecords, StringComparison.Ordinal) == true ? type.Name : null;
        }

        /// <summary>The text without colours, trailing spaces and blank lines around it.</summary>
        /// <param name="host">The host whose width PowerShell's part takes.</param>
        /// <returns>The lines.</returns>
        internal string[] ToLines(PSHost? host) {
            // PowerShell formats everything in one go, as it did on the screen: a view between the rows of a table must not
            // end the table. A short mark holds the view's place, so the view's own text is not wrapped again.
            List<View> views = new List<View>();
            // Noncharacters around the view's number, chosen anew each time, so no text that was shown can be taken for a mark.
            string mark = string.Empty;
            foreach (byte value in Guid.NewGuid().ToByteArray()) { if (mark.Length < 4) { mark += (char)(0xFDD0 + value % 32); } }
            object[] parts = new object[_parts.Count];
            for (int i = 0; i < parts.Length; i++) {
                parts[i] = _parts[i];
                if (_parts[i] is View view) {
                    parts[i] = new ConsoleRendering(TextBlock.Plain(string.Empty)) { Fixed = mark + views.Count.ToString(CultureInfo.InvariantCulture) + mark };
                    views.Add(view);
                }
            }
            int width = HostWidth.Visible(host);
            StringBuilder native = new StringBuilder();
            foreach (PSObject text in ScriptBlock.Create("param($Objects, $Width) $Objects | Microsoft.PowerShell.Utility\\Out-String -Width $Width")
                .Invoke(parts, width > 1 ? width : Terminal.GetCurrentProfile().Width)) {
                native.Append(text);
            }
            string all = Regex.Replace(native.ToString(), mark + "([0-9]+)" + mark, place => {
                View view = views[int.Parse(place.Groups[1].Value, CultureInfo.InvariantCulture)];
                string text = view.Text ?? view.Rendering!.ToText(host);
                // The line of the mark already ends.
                return text.EndsWith("\n", StringComparison.Ordinal) ? text.Substring(0, text.Length - 1).TrimEnd('\r') : text;
            });
            List<string> lines = new List<string>();
            foreach (string line in Escapes.Replace(all, string.Empty).Replace("\r\n", "\n").Split('\n')) { lines.Add(line.TrimEnd()); }
            while (lines.Count > 0 && lines[lines.Count - 1].Length == 0) { lines.RemoveAt(lines.Count - 1); }
            lines.RemoveRange(0, Math.Max(0, lines.FindIndex(line => line.Length > 0)));
            return lines.ToArray();
        }
    }
}
