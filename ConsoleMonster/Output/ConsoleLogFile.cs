using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PowerForge.Fluent;

namespace ConsoleMonster.Output {
    /// <summary>The layout of a <see cref="ConsoleLogFile"/>.</summary>
    public enum ConsoleLogFormat {
        /// <summary><c>[time] [Level] [Category] message</c>, following lines indented under the first (the Write-Color layout).</summary>
        Text,

        /// <summary>A header row, then Time, Level, Category, Message with a configurable separator.</summary>
        Csv,

        /// <summary>One JSON object per line (time, level, category, message).</summary>
        JsonLines
    }

    /// <summary>One record of a <see cref="ConsoleLogFile"/>.</summary>
    public sealed class ConsoleLogRecord {
        /// <summary>Creates a record.</summary>
        /// <param name="time">The time.</param>
        /// <param name="message">The message (may contain line breaks).</param>
        /// <param name="level">A level (Info, Warning, Error...), or null.</param>
        /// <param name="category">A category, or null.</param>
        public ConsoleLogRecord(DateTime time, string message, string? level = null, string? category = null) {
            Time = time;
            Message = message ?? string.Empty;
            Level = level;
            Category = category;
        }

        /// <summary>The time.</summary>
        public DateTime Time { get; }

        /// <summary>The message.</summary>
        public string Message { get; }

        /// <summary>The level, or null.</summary>
        public string? Level { get; }

        /// <summary>The category, or null.</summary>
        public string? Category { get; }
    }

    /// <summary>
    /// Appends console text to a log file, as Write-Color's log option does: Text, Csv or JsonLines; appends under a file
    /// lock and retries with a growing pause, reporting each failed attempt to a warning callback.
    /// </summary>
    [Fluent]
    public sealed class ConsoleLogFile {
        /// <summary>Creates a log file writer.</summary>
        /// <param name="path">The file path.</param>
        public ConsoleLogFile(string path) {
            Path = path ?? throw new ArgumentNullException(nameof(path));
        }

        /// <summary>The file path.</summary>
        public string Path { get; }

        /// <summary>The layout (default Text).</summary>
        public ConsoleLogFormat Format { get; set; } = ConsoleLogFormat.Text;

        /// <summary>The CSV separator (default a comma).</summary>
        public string Separator { get; set; } = ",";

        /// <summary>
        /// The encoding for a new file (default UTF-8 without a byte order mark; Write-Color defaults to UTF-16 "Unicode");
        /// see <see cref="ResolveEncoding"/>. An existing file keeps its own encoding (see <see cref="KeepExistingEncoding"/>).
        /// </summary>
        public Encoding Encoding { get; set; } = new UTF8Encoding(false);

        /// <summary>
        /// Whether appending to an existing file keeps that file's encoding (default true), detected by
        /// <see cref="DetectEncoding"/>, so a UTF-16 log written by Write-Color is never continued in UTF-8. A file whose
        /// encoding cannot be told (no byte order mark, not UTF-16 text) is appended to in <see cref="Encoding"/>.
        /// </summary>
        public bool KeepExistingEncoding { get; set; } = true;

        /// <summary>
        /// Whether <see cref="Encoding"/> was chosen by the caller (for example PowerShell's -Encoding). When it differs from
        /// an existing file's encoding, the file's encoding is kept and <see cref="Warning"/> is told once.
        /// </summary>
        public bool EncodingSpecified { get; set; }

        /// <summary>Attempts before giving up (default 2).</summary>
        public int Retries { get; set; } = 2;

        /// <summary>Whether records start with the time (default true).</summary>
        public bool IncludeTime { get; set; } = true;

        /// <summary>
        /// The time format (default yyyy-MM-dd HH:mm:ss). With the default, Csv and JsonLines write ISO 8601 with the offset
        /// (<c>2026-07-04T10:15:00+02:00</c>), so other programs read the same moment in every time zone.
        /// </summary>
        public string TimeFormat { get; set; } = DefaultTimeFormat;

        private const string DefaultTimeFormat = "yyyy-MM-dd HH:mm:ss";

        /// <summary>Receives a message for each failed attempt (for example a PowerShell warning), or null.</summary>
        [Fluent("WarnTo")]
        public Action<string>? Warning { get; set; }

        /// <summary>Appends a record; returns false (after warnings) when every attempt failed.</summary>
        /// <param name="record">The record.</param>
        /// <returns>Whether the record was written.</returns>
        public bool Append(ConsoleLogRecord record) {
            if (record == null) {
                throw new ArgumentNullException(nameof(record));
            }
            int attempts = Math.Max(1, Retries);
            for (int attempt = 1; attempt <= attempts; attempt++) {
                string? mismatch;
                try {
                    // Writers in this process take turns instead of failing on each other's open file.
                    lock (Gates[(StringComparer.OrdinalIgnoreCase.GetHashCode(System.IO.Path.GetFullPath(Path)) & int.MaxValue) % Gates.Length]) { mismatch = Write(record); }
                } catch (Exception ex) when (IsFileFailure(ex)) {
                    string tried = attempt.ToString(CultureInfo.InvariantCulture) + "/" + attempts.ToString(CultureInfo.InvariantCulture);
                    if (attempt == attempts) {
                        Warning?.Invoke("Couldn't write to log file " + ex.Message + ". Tried (" + tried + ")");
                        return false;
                    }
                    Warning?.Invoke("Couldn't write to log file " + ex.Message + ". Retrying... (" + tried + ")");
                    Thread.Sleep(100 * attempt);
                    continue;
                }
                try {
                    if (mismatch != null) { Warning?.Invoke(mismatch); }
                } catch (Exception ex) when (IsFileFailure(ex)) {
                    // The record is in the file; a warning that cannot be written must not repeat it.
                }
                return true;
            }
            return false;
        }

        private static bool IsFileFailure(Exception ex) => ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is System.Security.SecurityException;

        // A fixed set shared by all paths, so a program that writes a new file every hour does not collect locks.
        private static readonly object[] Gates = Enumerable.Range(0, 64).Select(_ => new object()).ToArray();
        private bool _mismatchReported;

        // Whether the file is new, and its encoding, are decided with the file already open for writing. Returns a warning
        // when the file's encoding is not the chosen one.
        private string? Write(ConsoleLogRecord record) {
            using (FileStream stream = OpenForAppend(Path)) {
                bool isNew = stream.Length == 0;
                string? mismatch = null;
                Encoding encoding = Encoding;
                Encoding? present = !isNew && stream.CanRead ? EncodingOf(stream) : null;
                if (KeepExistingEncoding && present is Encoding existing) {
                    encoding = existing;
                    if (EncodingSpecified && existing.CodePage != Encoding.CodePage && !_mismatchReported) {
                        _mismatchReported = true;
                        mismatch = "Log file " + Path + " is " + existing.WebName + "; appending in that encoding instead of " + Encoding.WebName + ".";
                    }
                }
                byte[] preamble = isNew ? encoding.GetPreamble() : new byte[0];
                byte[] bytes = encoding.GetBytes(FormatRecord(record, isNew));
                // A file that another program ended without a line break would take the record onto its last line.
                byte[] lineBreak = !isNew && stream.CanRead && !EndsWithLineBreak(stream, present ?? encoding) ? encoding.GetBytes(Environment.NewLine) : new byte[0];
                stream.Seek(0, SeekOrigin.End);
                stream.Write(lineBreak, 0, lineBreak.Length);
                stream.Write(preamble, 0, preamble.Length);
                stream.Write(bytes, 0, bytes.Length);
                return mismatch;
            }
        }

        private static bool EndsWithLineBreak(Stream stream, Encoding encoding) {
            // Nothing but a byte order mark is an empty last line too.
            byte[] mark = encoding.GetPreamble();
            if (stream.Length == mark.Length && Last(stream, mark.Length).SequenceEqual(mark)) { return true; }
            byte[] last = Last(stream, encoding.GetByteCount("\n"));
            return last.SequenceEqual(encoding.GetBytes("\n")) || last.SequenceEqual(encoding.GetBytes("\r"));
        }

        // The last bytes of a file, or all of a shorter one.
        private static byte[] Last(Stream stream, int length) {
            byte[] last = new byte[Math.Min(length, stream.Length)];
            stream.Seek(-last.Length, SeekOrigin.End);
            int read = 0;
            while (read < last.Length) {
                int count = stream.Read(last, read, last.Length - read);
                if (count == 0) { break; }
                read += count;
            }
            return last;
        }

        private static FileStream OpenForAppend(string path) {
            try {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            } catch (UnauthorizedAccessException) {
                // A log that may be written but not read.
                return new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            }
        }

        /// <summary>
        /// The encoding of an existing file, from its byte order mark (UTF-8, UTF-16 LE/BE, UTF-32 LE/BE), or UTF-16 text
        /// without one (every other byte zero); null when the file is missing, empty or cannot be told (plain ASCII or
        /// UTF-8 without a mark, which <see cref="Encoding"/> handles).
        /// </summary>
        /// <param name="path">The file path.</param>
        /// <returns>The detected encoding (writing no byte order mark of its own when appended), or null.</returns>
        public static Encoding? DetectEncoding(string path) {
            try {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                    return EncodingOf(stream);
                }
            } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is System.Security.SecurityException || ex is ArgumentException) {
                return null;
            }
        }

        private static Encoding? EncodingOf(Stream stream) {
            byte[] head = new byte[512];
            int read = stream.Read(head, 0, head.Length);
            LogEncodingPreamble.TrySelect(head, read, true, out Encoding? detected, out _);
            if (detected != null) { return detected; }
            // UTF-16 text without a byte order mark: zero high bytes at odd (LE) or even (BE) positions, none at the other.
            if (read >= 4) {
                int pairs = read / 2;
                int zeroOdd = 0;
                int zeroEven = 0;
                for (int i = 0; i + 1 < read; i += 2) {
                    if (head[i] == 0) {
                        zeroEven++;
                    }
                    if (head[i + 1] == 0) {
                        zeroOdd++;
                    }
                }
                if (zeroOdd * 2 >= pairs && zeroEven == 0) {
                    return new UnicodeEncoding(false, true);
                }
                if (zeroEven * 2 >= pairs && zeroOdd == 0) {
                    return new UnicodeEncoding(true, true);
                }
            }
            return null;
        }

        /// <summary>The text appended for a record (including the CSV header for a new file).</summary>
        /// <param name="record">The record.</param>
        /// <param name="isNewFile">Whether the file is new or empty (CSV writes its header then).</param>
        /// <returns>The text.</returns>
        public string FormatRecord(ConsoleLogRecord record, bool isNewFile) {
            string time = Format != ConsoleLogFormat.Text && TimeFormat == DefaultTimeFormat
                ? (record.Time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(record.Time, DateTimeKind.Local) : record.Time).ToString("yyyy-MM-ddTHH:mm:ssK", CultureInfo.InvariantCulture)
                : record.Time.ToString(TimeFormat, CultureInfo.InvariantCulture) + Presenters.DatePresenter.Mark(record.Time, TimeFormat);
            switch (Format) {
                case ConsoleLogFormat.Csv:
                    string sep = string.IsNullOrEmpty(Separator) ? "," : Separator;
                    StringBuilder csv = new StringBuilder();
                    if (isNewFile) {
                        csv.Append(string.Join(sep, new[] { "Time", "Level", "Category", "Message" })).Append(Environment.NewLine);
                    }
                    csv.Append(Csv(IncludeTime ? time : string.Empty, sep)).Append(sep)
                        .Append(Csv(record.Level ?? string.Empty, sep)).Append(sep)
                        .Append(Csv(record.Category ?? string.Empty, sep)).Append(sep)
                        .Append(Csv(record.Message, sep)).Append(Environment.NewLine);
                    return csv.ToString();
                case ConsoleLogFormat.JsonLines:
                    StringBuilder json = new StringBuilder("{");
                    if (IncludeTime) {
                        json.Append("\"time\":").Append(Json(time)).Append(',');
                    }
                    if (record.Level != null) {
                        json.Append("\"level\":").Append(Json(record.Level)).Append(',');
                    }
                    if (record.Category != null) {
                        json.Append("\"category\":").Append(Json(record.Category)).Append(',');
                    }
                    json.Append("\"message\":").Append(Json(record.Message)).Append('}').Append(Environment.NewLine);
                    return json.ToString();
                default:
                    StringBuilder line = new StringBuilder();
                    if (IncludeTime) {
                        line.Append('[').Append(time).Append("] ");
                    }
                    if (record.Level != null) {
                        line.Append('[').Append(record.Level).Append("] ");
                    }
                    if (record.Category != null) {
                        line.Append('[').Append(record.Category).Append("] ");
                    }
                    // Following lines of a split message align under its first line (the Write-Color issue #7 layout).
                    string indent = new string(' ', line.Length);
                    string[] messageLines = record.Message.Replace("\r\n", "\n").Split('\n');
                    line.Append(messageLines[0]);
                    for (int i = 1; i < messageLines.Length; i++) {
                        line.Append(Environment.NewLine).Append(indent).Append(messageLines[i]);
                    }
                    return line.Append(Environment.NewLine).ToString();
            }
        }

        /// <summary>
        /// An encoding by name. Write-Color's names are accepted; utf8 (the default) writes no byte order mark, utf8BOM does;
        /// unicode, string and unknown are UTF-16 LE (Out-File's "Unicode"); utf7 (obsolete) writes UTF-8.
        /// </summary>
        /// <param name="name">The name, or null for utf8.</param>
        /// <returns>The encoding.</returns>
        public static Encoding ResolveEncoding(string? name) {
            switch ((name ?? "utf8").ToLowerInvariant()) {
                case "unicode":
                case "string":
                case "unknown":
                    return new UnicodeEncoding(false, true);
                case "bigendianunicode":
                    return new UnicodeEncoding(true, true);
                case "utf32":
                    return new UTF32Encoding(false, true);
                case "ascii":
                    return new ASCIIEncoding();
                case "utf8bom":
                    return new UTF8Encoding(true);
                case "default":
                    return Encoding.Default;
                case "oem":
                    try {
                        return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                    } catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException) {
                        return new UTF8Encoding(false);
                    }
                default:
                    return new UTF8Encoding(false);
            }
        }

        private static string Csv(string value, string separator) {
            bool quote = value.Contains(separator) || value.IndexOf('"') >= 0 || value.IndexOf('\n') >= 0 || value.IndexOf('\r') >= 0
                || (value.Length > 0 && (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[value.Length - 1])));
            return quote ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
        }

        private static string Json(string value) {
            StringBuilder sb = new StringBuilder("\"");
            foreach (char c in value) {
                switch (c) {
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '\n':
                        sb.Append("\\n");
                        break;
                    case '\r':
                        sb.Append("\\r");
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    default:
                        if (c < 0x20) {
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        } else {
                            sb.Append(c);
                        }
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
