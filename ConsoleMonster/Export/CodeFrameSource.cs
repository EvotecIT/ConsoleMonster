using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Export {
    /// <summary>The original source embedded in a ConsoleMonster code SVG.</summary>
    public sealed class CodeFrameSource {
        private const string SvgNamespace = "http://www.w3.org/2000/svg";
        private const string SourceNamespace = "https://consolemonster.dev/schema/code-frame/1";
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        private CodeFrameSource(string source, string language, int firstLine, int lastLine) {
            Source = source;
            Language = language;
            FirstLine = firstLine;
            LastLine = lastLine;
        }

        /// <summary>The source text with its original indentation and line endings.</summary>
        public string Source { get; }
        /// <summary>The syntax highlighter name, or text.</summary>
        public string Language { get; }
        /// <summary>The first physical line in the original source.</summary>
        public int FirstLine { get; }
        /// <summary>The last physical line in the original source, inclusive.</summary>
        public int LastLine { get; }

        internal static CodeFrameSource FromCode(CodeView code) {
            string source = code.VisibleSource(out int lines);
            int first = code.SourceFirstLine;
            return new CodeFrameSource(source, code.Highlighter?.Name ?? "text",
                first, first + lines - 1);
        }

        internal void AppendMetadata(StringBuilder svg) {
            svg.Append("<metadata><source xmlns=\"").Append(SourceNamespace).Append("\" encoding=\"base64\" language=\"");
            ExportText.AppendEscaped(svg, Language);
            svg.Append("\" first-line=\"").Append(FirstLine.ToString(CultureInfo.InvariantCulture))
                .Append("\" last-line=\"").Append(LastLine.ToString(CultureInfo.InvariantCulture))
                .Append("\">").Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(Source))).Append("</source></metadata>\n");
        }

        /// <summary>Reads the source metadata of an SVG code frame without rendering the SVG or evaluating the source.</summary>
        /// <param name="input">A reader positioned at the start of the SVG document.</param>
        /// <returns>The source and its original line range.</returns>
        /// <exception cref="InvalidDataException">The document has no valid ConsoleMonster code source.</exception>
        public static CodeFrameSource ReadSvg(TextReader input) {
            if (input == null) { throw new ArgumentNullException(nameof(input)); }
            try {
                using var reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                reader.MoveToContent();
                if (reader.LocalName != "svg" || reader.NamespaceURI != SvgNamespace) {
                    throw new InvalidDataException("Expected an SVG document.");
                }
                CodeFrameSource? source = null;
                while (reader.Read()) {
                    if (reader.NodeType != XmlNodeType.Element || reader.Depth != 1
                        || reader.LocalName != "metadata" || reader.NamespaceURI != SvgNamespace) { continue; }
                    using XmlReader subtree = reader.ReadSubtree();
                    foreach (XElement element in XElement.Load(subtree).Elements(XName.Get("source", SourceNamespace))) {
                        if (source != null) { throw new InvalidDataException("The SVG has multiple ConsoleMonster code sources."); }
                        source = ReadSource(element);
                    }
                }
                return source ?? throw new InvalidDataException("The SVG has no ConsoleMonster code source.");
            } catch (Exception ex) when (ex is XmlException || ex is FormatException || ex is DecoderFallbackException) {
                throw new InvalidDataException("The SVG code source is invalid.", ex);
            }
        }

        private static CodeFrameSource ReadSource(XElement element) {
            string? language = (string?)element.Attribute("language");
            if (element.HasElements || (string?)element.Attribute("encoding") != "base64" || string.IsNullOrWhiteSpace(language)
                || !int.TryParse((string?)element.Attribute("first-line"), NumberStyles.None, CultureInfo.InvariantCulture, out int first) || first < 1
                || !int.TryParse((string?)element.Attribute("last-line"), NumberStyles.None, CultureInfo.InvariantCulture, out int last) || last < first) {
                throw new InvalidDataException("The SVG code source has invalid attributes.");
            }
            string source = StrictUtf8.GetString(Convert.FromBase64String(element.Value));
            if (Math.Max(1, CodeView.LineStarts(source).Count) != last - first + 1) {
                throw new InvalidDataException("The SVG code source does not match its line range.");
            }
            return new CodeFrameSource(source, language!, first, last);
        }
    }
}
