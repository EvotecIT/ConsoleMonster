using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Rendering;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Reader {
    internal sealed partial class Document {
        private Grid? _grid;

        private IWidget TableView(string text, char delimiter, bool interactive) {
            var table = new Table { WrapHeaders = true };
            if (interactive) { _grid = new Grid(Title) { OutputMode = GridSelection.None }; }
            int columns = 0;
            int number = 0;
            string first = string.Empty;
            foreach (string[] row in Records(text, delimiter)) {
                number++;
                if (columns == 0) {
                    columns = row.Length;
                    first = row[0];
                    for (int i = 0; i < columns; i++) {
                        string heading = string.IsNullOrWhiteSpace(row[i]) ? FormattableString.Invariant($"Column {i + 1}") : Markup.Escape(row[i]);
                        table.Column(heading);
                        _grid?.Column(heading);
                    }
                } else {
                    if (row.Length != columns) { throw new InvalidDataException(Mismatch(number, row.Length, columns, first, delimiter)); }
                    if (_grid != null) { _grid.Row(row, row); }
                    else { table.PlainRow(row); }
                }
            }
            if (columns == 0) { throw new InvalidDataException("A table needs a header row."); }
            return new ReaderViewport(table, null);
        }

        private static string Mismatch(int row, int fields, int columns, string header, char delimiter) {
            string message = FormattableString.Invariant($"Row {row} has {fields} fields and the header has {columns}.");
            return columns == 1 && delimiter == ',' && header.Contains(';')
                ? message + " The file seems to separate its fields with semicolons, and a .csv file here needs commas." : message;
        }

        // Newlines inside quotes belong to the same field. Enforce each limit as we scan so an
        // input consisting entirely of delimiters can't allocate an unbounded array of cells.
        private static IEnumerable<string[]> Records(string text, char delimiter) {
            var fields = new List<string>();
            var value = new StringBuilder();
            bool quoted = false, closed = false;
            int rows = 0, cells = 0;
            for (int i = 0; i <= text.Length; i++) {
                bool end = i == text.Length;
                char c = end ? '\n' : text[i];
                if (quoted) {
                    if (end) { throw new InvalidDataException("Unclosed quoted field."); }
                    if (c != '"') { value.Append(c); }
                    else if (i + 1 < text.Length && text[i + 1] == '"') { value.Append('"'); i++; }
                    else { quoted = false; closed = true; }
                } else if (c == delimiter || c is '\n' or '\r') {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') { i++; }
                    if (c != delimiter && fields.Count == 0 && value.Length == 0 && !closed) { continue; }
                    if (fields.Count >= 128 || ++cells > 100000) { throw new InvalidDataException("Tables support up to 128 columns and 100,000 cells."); }
                    fields.Add(TextSanitizer.Clean(value.ToString(), preserveLineBreaks: true));
                    value.Clear();
                    closed = false;
                    if (c != delimiter) {
                        if (++rows > 10001) { throw new InvalidDataException("Tables support up to 10,000 data rows."); }
                        yield return fields.ToArray();
                        fields.Clear();
                    }
                } else if (closed) {
                    throw new InvalidDataException("Expected a delimiter after a closing quote.");
                } else if (c == '"' && value.Length == 0) {
                    quoted = true;
                } else {
                    value.Append(c);
                }
                if (value.Length > 16384) { throw new InvalidDataException("Table fields support up to 16,384 characters."); }
            }
        }
    }
}
