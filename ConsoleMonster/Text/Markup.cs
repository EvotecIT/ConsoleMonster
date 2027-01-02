using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Text {

    /// <summary>
    /// Parses the Spectre.Console markup dialect: nested style tags (<c>[bold red on blue]</c>, <c>[cadetblue]</c>,
    /// <c>[#ff8800]</c>, <c>[link=https://…]</c>), theme tokens (<c>[pass]</c>, <c>[muted]</c>), <c>[/]</c> to close the
    /// innermost tag, and <c>[[</c> / <c>]]</c> for literal brackets.
    /// </summary>
    /// <remarks>
    /// Lenient parsing (the default) never throws. A tag that is not a known style is removed and its text kept when a later
    /// <c>[/]</c> closes it (so <c>[unknowncolour]text[/]</c> shows <c>text</c>); an unknown tag that is never closed stays
    /// literal, because it is most likely text such as <c>[x]</c>. A bare number is a palette colour (<c>[208]text[/]</c>) only
    /// when it is closed; otherwise it is an index or a value, so <c>items[0]</c> keeps its brackets. Set <see cref="Strict"/> (or pass <c>strict: true</c>) to
    /// throw a <see cref="FormatException"/> for anything <see cref="Validate(string, out string?)"/> rejects instead.
    /// </remarks>
    public static class Markup {

        /// <summary>
        /// When true, <see cref="Parse(string?, ITheme?, ColorDepth)"/> and everything built on it (for example
        /// <see cref="Terminal.WriteMarkupLine(string)"/>) throw a <see cref="FormatException"/> for invalid markup: unknown
        /// tags, unbalanced tags and unescaped brackets. Useful in tests and migration checks. Default false.
        /// </summary>
        public static bool Strict { get; set; }

        /// <summary>
        /// When true, <c>:name:</c> shortcodes in the text of markup become emoji (<c>:white_check_mark:</c> is ✅; see
        /// <see cref="Glyphs.Shortcodes"/>). Off by default, so colons in data are never touched. The emoji are written as
        /// they are on the Full glyph tier and as their Basic or ASCII equivalents on the others.
        /// </summary>
        public static bool Shortcodes { get; set; }

        /// <summary>Parses markup; lenient unless <see cref="Strict"/> is set (see the remarks on <see cref="Markup"/>).</summary>
        /// <param name="markup">Markup, or null for empty text.</param>
        /// <param name="theme">Theme token resolver; defaults to the built-in dark theme.</param>
        /// <param name="depth">Target colour depth.</param>
        /// <returns>Styled lines, with tabs expanded to four spaces.</returns>
        /// <exception cref="FormatException">The markup is invalid and <see cref="Strict"/> is set.</exception>
        public static StyledText Parse(string? markup, ITheme? theme = null, ColorDepth depth = ColorDepth.TrueColor) => Parse(markup, theme, depth, Strict);

        /// <summary>Parses markup, leniently or strictly.</summary>
        /// <param name="markup">Markup, or null for empty text.</param>
        /// <param name="theme">Theme token resolver; defaults to the built-in dark theme.</param>
        /// <param name="depth">Target colour depth.</param>
        /// <param name="strict">Whether invalid markup throws instead of being rendered leniently.</param>
        /// <returns>Styled lines, with tabs expanded to four spaces.</returns>
        /// <exception cref="FormatException">The markup is invalid and <paramref name="strict"/> is true.</exception>
        public static StyledText Parse(string? markup, ITheme? theme, ColorDepth depth, bool strict) => Parse(markup, theme, depth, strict, GlyphTier.Full);

        internal static StyledText Parse(string? markup, ITheme? theme, ColorDepth depth, bool strict, GlyphTier tier) {
            string text = markup ?? string.Empty;
            if (strict && !Process(text, theme, depth, true, out List<TextSpan> _, out string? error)) {
                throw new FormatException("Invalid markup: " + error);
            }
            Process(text, theme, depth, false, out List<TextSpan> spans, out string? _);
            if (Shortcodes) {
                for (int i = 0; i < spans.Count; i++) {
                    string replaced = Glyphs.Shortcodes.Replace(spans[i].Text, tier);
                    if (!ReferenceEquals(replaced, spans[i].Text)) {
                        spans[i] = new TextSpan(replaced, spans[i].Style);
                    }
                }
            }
            return StyledText.FromSpans(spans);
        }

        /// <summary>Removes tags and resolves escapes (lenient: an unknown tag that is never closed stays literal).</summary>
        /// <param name="markup">Markup, or null.</param>
        /// <returns>Plain text with normalized newlines and expanded tabs.</returns>
        public static string Strip(string? markup) {
            StyledText parsed = Parse(markup, null, ColorDepth.TrueColor, false);
            StringBuilder result = new StringBuilder();
            for (int i = 0; i < parsed.Lines.Count; i++) {
                if (i > 0) {
                    result.Append('\n');
                }
                result.Append(parsed.Lines[i].PlainText);
            }
            return result.ToString();
        }

        /// <summary>Escapes brackets so text is shown literally inside markup (Spectre's <c>Markup.Escape</c>).</summary>
        /// <param name="text">Plain text, or null.</param>
        /// <returns>Escaped text.</returns>
        public static string Escape(string? text) => (text ?? string.Empty).Replace("[", "[[").Replace("]", "]]");

        /// <summary>
        /// Builds markup from an interpolated string, escaping every argument (alignment and format specifiers apply first), so values never
        /// become tags: <c>Markup.Interpolate($"[pass]{name}[/] took {elapsed:N1}s")</c>.
        /// </summary>
        /// <param name="value">The interpolated string.</param>
        /// <returns>Markup with escaped arguments.</returns>
        public static string Interpolate(FormattableString value) => Interpolate(CultureInfo.CurrentCulture, value);

        /// <summary>Builds markup from an interpolated string with an explicit culture, escaping every argument.</summary>
        /// <param name="provider">The culture for formatting the arguments.</param>
        /// <param name="value">The interpolated string.</param>
        /// <returns>Markup with escaped arguments.</returns>
        public static string Interpolate(IFormatProvider? provider, FormattableString value) {
            if (value == null) {
                throw new ArgumentNullException(nameof(value));
            }
            string format = value.Format;
            object?[] arguments = value.GetArguments();
            StringBuilder result = new StringBuilder(format.Length);
            int start = 0;
            for (int i = 0; i < format.Length; i++) {
                if (format[i] != '{') { continue; }
                if (i + 1 < format.Length && format[i + 1] == '{') { i++; continue; }
                int end = format.IndexOf('}', i);
                if (end < 0) { break; }
                // An item is padded to its alignment before it is escaped, so the width counts the text that is shown.
                result.Append(string.Format(provider, format.Substring(start, i - start), arguments));
                result.Append(Escape(string.Format(provider, format.Substring(i, end - i + 1), arguments)));
                start = end + 1;
                i = end;
            }
            return result.Append(string.Format(provider, format.Substring(start), arguments)).ToString();
        }

        /// <summary>Parses a style, including decorations, foreground/background colours, links and theme tokens.</summary>
        /// <param name="specification">Style words.</param>
        /// <param name="theme">Token resolver; defaults to the built-in dark theme.</param>
        /// <param name="depth">Target colour depth.</param>
        /// <param name="style">Parsed style, or plain when invalid.</param>
        /// <returns>Whether the entire specification is valid.</returns>
        public static bool TryParseStyle(string? specification, ITheme? theme, ColorDepth depth, out Style style) {
            bool valid = MarkupStyle.TryParse(specification, theme, depth, out MarkupStyle parsed);
            style = valid ? parsed.Style : Style.Plain;
            return valid;
        }

        /// <summary>Strictly checks tags, escapes and nesting using built-in theme tokens.</summary>
        /// <param name="markup">Markup to validate.</param>
        /// <param name="error">First error, or null when valid.</param>
        /// <returns>Whether all tags are recognized and balanced.</returns>
        public static bool Validate(string markup, out string? error) => Validate(markup, null, out error);

        /// <summary>Strictly checks markup with a custom theme token resolver.</summary>
        /// <param name="markup">Markup to validate.</param>
        /// <param name="theme">Token resolver; defaults to the built-in dark theme.</param>
        /// <param name="error">First error, or null when valid.</param>
        /// <returns>Whether all tags are recognized and balanced.</returns>
        public static bool Validate(string markup, ITheme? theme, out string? error) {
            return Process(markup ?? string.Empty, theme, ColorDepth.TrueColor, true, out List<TextSpan> _, out error);
        }

        private static bool Process(string text, ITheme? theme, ColorDepth depth, bool strict,
            out List<TextSpan> spans, out string? error) {
            spans = new List<TextSpan>();
            error = null;
            Stack<Frame> frames = new Stack<Frame>();
            HashSet<int>? literalNumbers = strict ? null : LiteralNumbers(text, theme, depth);
            List<int> dropped = new List<int>();
            Style current = Style.Plain;
            StringBuilder literal = new StringBuilder();
            for (int i = 0; i < text.Length; i++) {
                char c = text[i];
                if ((c == '[' || c == ']') && i + 1 < text.Length && text[i + 1] == c) {
                    literal.Append(c);
                    i++;
                } else if (c == '[') {
                    int close = text.IndexOf(']', i + 1);
                    if (close < 0) {
                        if (strict) {
                            error = "Unterminated tag at position " + i + ". For a literal bracket write [[.";
                            return false;
                        }
                        literal.Append(text, i, text.Length - i);
                        break;
                    }
                    string tag = text.Substring(i + 1, close - i - 1);
                    if (tag == "/") {
                        Flush(literal, spans, current);
                        if (frames.Count > 0) {
                            Frame frame = frames.Pop();
                            if (frame.Placeholder >= 0) {
                                dropped.Add(frame.Placeholder);
                            }
                            if (frame.LinkFromText) {
                                LinkText(spans, frame.SpanStart, dropped);
                            }
                            current = frame.Parent;
                        } else if (strict) {
                            error = "Closing tag without an opening tag at position " + i + ". For literal text write [[/]].";
                            return false;
                        }
                    } else if (literalNumbers != null && literalNumbers.Contains(i)) {
                        literal.Append(text, i, close - i + 1);
                    } else if (MarkupStyle.TryParse(tag, theme, depth, out MarkupStyle style)) {
                        Flush(literal, spans, current);
                        frames.Push(new Frame(current, -1, style.LinkFromText, spans.Count, i));
                        current = style.Apply(current);
                    } else {
                        if (strict) {
                            string? unknown = MarkupStyle.UnknownWord(tag, theme, depth);
                            error = "Invalid style tag at position " + i + ": [" + tag + "]."
                                + (unknown == null ? string.Empty : " '" + unknown + "' is not a colour, a theme role or a text style.")
                                + " For literal text write [[" + tag + "]].";
                            return false;
                        }
                        if (tag.Trim().Length == 0 || tag.IndexOf('[') >= 0) {
                            literal.Append(text, i, close - i + 1);
                        } else {
                            // An unknown tag: kept as a placeholder that is dropped if a [/] closes it, literal otherwise.
                            Flush(literal, spans, current);
                            spans.Add(new TextSpan(text.Substring(i, close - i + 1), current));
                            frames.Push(new Frame(current, spans.Count - 1, false, spans.Count, i));
                        }
                    }
                    i = close;
                } else if (c == ']' && strict) {
                    error = "Unescaped closing bracket at position " + i + ". For a literal bracket write ]].";
                    return false;
                } else {
                    literal.Append(c);
                }
            }
            if (strict && frames.Count > 0) {
                int open = frames.Peek().Position;
                string unclosed = text.Substring(open + 1, text.IndexOf(']', open) - open - 1);
                error = "Unclosed style tag at position " + open + ": [" + unclosed + "]. Close it with [/], or write [[" + unclosed + "]] for literal text.";
                return false;
            }
            Flush(literal, spans, current);
            if (dropped.Count > 0) {
                dropped.Sort();
                for (int d = dropped.Count - 1; d >= 0; d--) {
                    spans.RemoveAt(dropped[d]);
                }
            }
            return true;
        }

        // The positions of bare-number tags that are text, or null when there are none: numbers no [/] closes, and numbers that
        // would take the [/] of a style around them ([red]items[0] failed[/] closes the red).
        private static HashSet<int>? LiteralNumbers(string text, ITheme? theme, ColorDepth depth) {
            List<KeyValuePair<int, char>> tags = new List<KeyValuePair<int, char>>();
            bool numbers = false;
            for (int i = 0; i < text.Length; i++) {
                if (text[i] != '[' && text[i] != ']') { continue; }
                if (i + 1 < text.Length && text[i + 1] == text[i]) { i++; continue; }
                if (text[i] == ']') { continue; }
                int close = text.IndexOf(']', i + 1);
                if (close < 0) { break; }
                string tag = text.Substring(i + 1, close - i - 1);
                if (tag == "/") {
                    tags.Add(new KeyValuePair<int, char>(i, '/'));
                } else if (IsNumber(tag)) {
                    tags.Add(new KeyValuePair<int, char>(i, '0'));
                    numbers = true;
                } else if (tag.Trim().Length > 0 && tag.IndexOf('[') < 0) {
                    tags.Add(new KeyValuePair<int, char>(i, 's'));
                }
                i = close;
            }
            if (!numbers) { return null; }
            // The open tags, innermost last. A style also remembers the numbers closed inside it, outermost last.
            HashSet<int> literal = new HashSet<int>();
            Stack<OpenTag> open = new Stack<OpenTag>();
            foreach (KeyValuePair<int, char> tag in tags) {
                if (tag.Value != '/') {
                    open.Push(new OpenTag(tag.Key, tag.Value));
                    continue;
                }
                if (open.Count == 0) { continue; }
                OpenTag closed = open.Pop();
                if (open.Count > 0) {
                    open.Peek().Closed.Append(closed.Closed);
                    if (closed.Number) { open.Peek().Closed.Append(closed.Position); }
                }
            }
            // Each style left open takes one [/] back from the last number inside it; an outer style may use what is left.
            Positions candidates = new Positions();
            foreach (OpenTag tag in open) {
                if (!tag.Number && !IsStyle(text, tag.Position, theme, depth)) {
                    // Unclosed unknown text such as [x] stays literal; giving it a [/] would remove it.
                    candidates = new Positions();
                    continue;
                }
                tag.Closed.Append(candidates);
                candidates = tag.Closed;
                if (tag.Number) { literal.Add(tag.Position); } else if (candidates.TryTakeLast(out int position)) { literal.Add(position); }
            }
            return literal;
        }

        private static bool IsStyle(string text, int position, ITheme? theme, ColorDepth depth) =>
            MarkupStyle.TryParse(text.Substring(position + 1, text.IndexOf(']', position) - position - 1), theme, depth, out _);

        private static bool IsNumber(string tag) {
            foreach (char c in tag) {
                if (c < '0' || c > '9') { return false; }
            }
            return tag.Length > 0;
        }

        private sealed class OpenTag {
            internal OpenTag(int position, char kind) {
                Position = position;
                Number = kind == '0';
            }

            internal int Position { get; }

            internal bool Number { get; }

            internal Positions Closed { get; } = new Positions();
        }

        // Positions in text order, joined without copying so deeply nested markup stays linear.
        private sealed class Positions {
            private Node? _first;
            private Node? _last;

            internal void Append(int position) {
                Node node = new Node(position);
                Link(node, node);
            }

            /// <summary>Moves the other list's positions behind these; the other list must not be used afterwards.</summary>
            internal void Append(Positions other) {
                if (other._first != null) { Link(other._first, other._last!); }
            }

            internal bool TryTakeLast(out int position) {
                position = _last?.Position ?? 0;
                if (_last == null) { return false; }
                _last = _last.Previous;
                if (_last == null) { _first = null; }
                return true;
            }

            private void Link(Node first, Node last) {
                first.Previous = _last;
                _first ??= first;
                _last = last;
            }

            private sealed class Node {
                internal Node(int position) { Position = position; }
                internal int Position { get; }
                internal Node? Previous { get; set; }
            }
        }

        // [link]https://…[/]: the text inside becomes the target of spans that have no link of their own.
        private static void LinkText(List<TextSpan> spans, int start, List<int> dropped) {
            StringBuilder target = new StringBuilder();
            for (int s = start; s < spans.Count; s++) {
                if (!dropped.Contains(s)) {
                    target.Append(spans[s].Text);
                }
            }
            string url = target.ToString().Trim();
            if (url.Length == 0) {
                return;
            }
            for (int s = start; s < spans.Count; s++) {
                if (spans[s].Style.Link == null) {
                    spans[s] = new TextSpan(spans[s].Text, spans[s].Style.WithLink(url));
                }
            }
        }

        private static void Flush(StringBuilder literal, List<TextSpan> spans, Style style) {
            if (literal.Length == 0) {
                return;
            }
            spans.Add(new TextSpan(literal.ToString(), style));
            literal.Clear();
        }

        private readonly struct Frame {
            internal Frame(Style parent, int placeholder, bool linkFromText, int spanStart, int position) {
                Parent = parent;
                Placeholder = placeholder;
                LinkFromText = linkFromText;
                SpanStart = spanStart;
                Position = position;
            }

            internal Style Parent { get; }

            // The index of an unknown tag's literal span, or -1 for a known style.
            internal int Placeholder { get; }

            internal bool LinkFromText { get; }

            internal int SpanStart { get; }

            internal int Position { get; }
        }
    }
}
