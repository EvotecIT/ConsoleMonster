using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Xml;
using ConsoleMonster.Data;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Values;

namespace ConsoleMonster.CLI.Reader {
    internal sealed partial class Document {
        private ObjectExplorer? _tree;

        private IWidget Structured(string text, bool interactive) {
            var inspection = new InspectorOptions { UseReflection = false, MaxDepth = 64, MaxItems = 1000 };
            if (_format == "xml") {
                XmlDocument xml = ReadXml(text);
                if (interactive) { _tree = new ObjectExplorer(xml, inspection) { Title = Title }; }
                else {
                    var formatted = new StringBuilder();
                    using (var writer = XmlWriter.Create(formatted, new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true })) {
                        xml.WriteTo(writer);
                    }
                    text = formatted.ToString();
                }
                return Code(text, "xml");
            }

            if (_format == "json") {
                using var json = JsonDocument.Parse(text);
                if (interactive) { _tree = new ObjectExplorer(json.RootElement.Clone(), inspection) { Title = Title }; }
                else if (text.Length < 256 * 1024 && ValueJson.TryReindent(text, out string formatted)) { text = formatted; }
            } else {
                using var lines = new StringReader(text);
                var records = new List<JsonElement>();
                int count = 0;
                int number = 0;
                while (lines.ReadLine() is string line) {
                    number++;
                    if (string.IsNullOrWhiteSpace(line)) { continue; }
                    if (++count > 10000) { throw new InvalidDataException("JSON Lines supports up to 10,000 records."); }
                    try {
                        using var json = JsonDocument.Parse(line);
                        if (interactive) { records.Add(json.RootElement.Clone()); }
                    } catch (JsonException error) {
                        throw new InvalidDataException(FormattableString.Invariant($"Line {number} is not valid JSON, near character {error.BytePositionInLine + 1}."), error);
                    }
                }
                if (interactive) { _tree = new ObjectExplorer(records, inspection) { Title = Title }; }
            }
            return Code(text, "json");
        }

        private static XmlDocument ReadXml(string text) {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            // Bound depth and node count before building the DOM or expanding indentation.
            using (var scan = XmlReader.Create(new StringReader(text), settings)) {
                int count = 0;
                while (scan.Read()) {
                    count += 1 + scan.AttributeCount;
                    if (scan.Depth > 64 || count > 50000) {
                        throw new InvalidDataException("XML supports 64 levels and 50,000 nodes, including attributes.");
                    }
                }
            }
            using var reader = XmlReader.Create(new StringReader(text), settings);
            var xml = new XmlDocument { XmlResolver = null };
            xml.Load(reader);
            return xml;
        }
    }
}
