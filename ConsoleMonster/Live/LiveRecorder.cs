using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace ConsoleMonster.Live {
    /// <summary>Writes dependency-free JSON-lines recordings. Calls must be serialized by the owner.</summary>
    public sealed class LiveRecorder : IDisposable {
        private const string Header = "{\"consolemonster\":\"recording\",\"version\":1}";
        private readonly TextWriter _writer;
        private readonly bool _leaveOpen;
        private bool _disposed;
        private long _written;

        // Retain only failures at the physical writer boundary, not invalid event/serialization diagnostics.
        internal Exception? WriteFailure { get; private set; }

        /// <summary>The most bytes (as UTF-8, header and line ends included) written before further events are dropped (0: no limit). Used by automatic recording.</summary>
        internal long Limit { get; set; }

        /// <summary>Whether events were dropped because <see cref="Limit"/> was reached.</summary>
        internal bool Truncated { get; private set; }

        /// <summary>Creates a recorder and writes its version header.</summary>
        /// <param name="writer">Destination.</param>
        /// <param name="leaveOpen">Whether disposal leaves the destination open.</param>
        public LiveRecorder(TextWriter writer, bool leaveOpen = true) {
            _writer = writer ?? throw new ArgumentNullException(nameof(writer));
            _leaveOpen = leaveOpen;
            _writer.WriteLine(Header);
            _written = Header.Length + _writer.NewLine.Length;
        }

        /// <summary>Records an applied event with invariant, round-trip numeric values.</summary>
        /// <param name="liveEvent">The event.</param>
        public void Write(LiveEvent liveEvent) {
            if (_disposed) { throw new ObjectDisposedException(nameof(LiveRecorder)); }
            if (liveEvent == null) { throw new ArgumentNullException(nameof(liveEvent)); }
            if (!Finite(liveEvent.Value) || !Finite(liveEvent.Total)) {
                throw new ArgumentException("JSON numbers must be finite.", nameof(liveEvent));
            }
            string? text = liveEvent.Text;
            object?[]? values = liveEvent.Payload as object?[];
            if (text == null && values?.Length > 0 && (liveEvent.Operation == "add" || liveEvent.Operation == "update")) { text = Widgets.LiveTable.TextOf(values); }
            // Typed cells complete the text cells one by one. Text a custom target wrote in another shape is recorded alone.
            if (values != null && (text ?? string.Empty).Split('\t').Length != values.Length) { values = null; }
            StringBuilder json = new StringBuilder("{");
            if (liveEvent.Time != 0) { json.Append("\"t\":").Append(liveEvent.Time.ToString(CultureInfo.InvariantCulture)).Append(','); }
            Field(json, "target", liveEvent.WidgetId);
            Field(json, "op", liveEvent.Operation);
            Field(json, "key", liveEvent.Key);
            Field(json, "text", text);
            if (values != null) { Field(json, "values", RecordedValues.Write(values)); }
            if (liveEvent.Operation == "group") { Field(json, "heading", liveEvent.Payload as string); }
            Field(json, "state", liveEvent.Status);
            if (liveEvent.Value != 0) { json.Append("\"value\":").Append(RecordedValues.Exact(liveEvent.Value)).Append(','); }
            if (liveEvent.Total != 0) { json.Append("\"total\":").Append(RecordedValues.Exact(liveEvent.Total)).Append(','); }
            if (liveEvent.IsMarkup) { json.Append("\"markup\":1,"); }
            json.Length--;
            json.Append('}');
            string line = json.ToString();
            if (Limit > 0) {
                int size = Encoding.UTF8.GetByteCount(line) + _writer.NewLine.Length;
                if (Truncated || _written + size > Limit) {
                    Truncated = true;
                    return;
                }
                _written += size;
            }
            try { _writer.WriteLine(line); }
            catch (Exception ex) { WriteFailure ??= ex; throw; }
        }

        /// <summary>Flushes the recording.</summary>
        public void Flush() => _writer.Flush();

        /// <inheritdoc />
        public void Dispose() {
            if (_disposed) { return; }
            _disposed = true;
            try { _writer.Flush(); }
            finally { if (!_leaveOpen) { _writer.Dispose(); } }
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static void Field(StringBuilder json, string name, string? value) {
            if (value == null) { return; }
            json.Append('"').Append(name).Append("\":\"");
            foreach (char c in value) {
                if (c == '"' || c == '\\') { json.Append('\\').Append(c); }
                else if (c < ' ' || char.IsSurrogate(c)) { json.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); }
                else { json.Append(c); }
            }
            json.Append("\",");
        }
    }
}
