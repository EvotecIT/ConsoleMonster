using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    public partial class Table {
        private bool IsBoxed => Border == TableBorder.Rounded || Border == TableBorder.Square || Border == TableBorder.Double;

        private static BoxStyle BoxStyleFor(TableBorder border) {
            switch (border) {
                case TableBorder.Square:
                    return BoxStyle.Single;
                case TableBorder.Double:
                    return BoxStyle.Double;
                default:
                    return BoxStyle.Rounded;
            }
        }

        private void Draw(Region region, TableLayout layout, RenderContext context) {
            int y = DrawHead(region, 0, layout, context, layout.MergeFirstGroup);
            y = DrawRows(region, y, layout, 0, layout.Rows.Count, context, layout.MergeFirstGroup && !ShowHeader);
            DrawTail(region, y, layout, context);
        }

        /// <summary>
        /// Renders a long table in blocks of about <paramref name="chunkLines"/> rows: the head (title, top rule, header),
        /// then the body rows a block at a time, then the tail (total, bottom rule, footers). Column widths are computed once,
        /// so every block lines up, and only one block of cells exists at a time. An indivisible row may exceed the target.
        /// </summary>
        internal IEnumerable<CellBuffer> RenderChunks(int width, RenderContext context, int chunkLines) {
            TableLayout layout = ComputeLayout(width, context, true);
            if (layout.Bands != null) {
                foreach (Table band in layout.Bands) {
                    foreach (CellBuffer chunk in band.RenderChunks(width, context, chunkLines)) yield return chunk;
                }
                yield break;
            }
            if (layout.Record != null) {
                Size size = layout.Record.Measure(new Constraints(width), context);
                CellBuffer record = new CellBuffer(width, size.Height) { GlyphTier = context.Glyphs.Tier };
                layout.Record.Render(new Region(record), context);
                yield return record;
                yield break;
            }
            int head = HeadHeight(layout, layout.MergeFirstGroup);
            if (head > 0) {
                CellBuffer buffer = new CellBuffer(width, head) { GlyphTier = context.Glyphs.Tier };
                DrawHead(new Region(buffer), 0, layout, context, layout.MergeFirstGroup);
                yield return buffer;
            }
            PresenterContext[] contexts = ColumnContexts(Presentation.CreateContext(context));
            int index = 0;
            while (index < layout.Rows.Count) {
                int end = index;
                int lines = 0;
                while (end < layout.Rows.Count && lines < chunkLines) {
                    TableLayoutRow row = layout.Rows[end];
                    if (row.Cells == null && row.Source >= 0) {
                        row.Cells = PresentDataRow(row.Source, contexts);
                    }
                    FitRow(row, layout, context);
                    // Do not let a following group or wrapped row push an existing block past its target.
                    if (end > index && lines + row.Height > chunkLines) break;
                    lines += layout.Rows[end].Height;
                    end++;
                }
                CellBuffer buffer = new CellBuffer(width, lines) { GlyphTier = context.Glyphs.Tier };
                DrawRows(new Region(buffer), 0, layout, index, end, context, index == 0 && layout.MergeFirstGroup && !ShowHeader);
                for (int i = index; i < end; i++) {
                    // Drawn: release the row's text so memory stays at one block.
                    layout.Rows[i].Lines = null;
                    layout.Rows[i].Cells = null;
                }
                yield return buffer;
                index = end;
            }
            int tail = TailHeight(layout);
            if (tail > 0) {
                CellBuffer buffer = new CellBuffer(width, tail) { GlyphTier = context.Glyphs.Tier };
                DrawTail(new Region(buffer), 0, layout, context);
                yield return buffer;
            }
        }

        private TableLayout? _window;
        private int _windowWidth;
        private Styling.ITheme? _windowTheme;
        private Capabilities.ColorDepth _windowDepth;
        private Capabilities.GlyphTier _windowTier;

        /// <summary>
        /// Renders the head and a window of body rows (an interactive grid's visible page). Column widths come from every
        /// row and are computed once per width and theme, so scrolling keeps the columns still; only the window's cells are
        /// presented. Returns the head height and, per drawn row, its first line.
        /// </summary>
        internal CellBuffer RenderWindow(int width, int start, int count, RenderContext context, out int headHeight, out List<int> rowLines, out string? hiddenNote) {
            if (_window == null || _windowWidth != width || !ReferenceEquals(_windowTheme, context.Theme) || _windowDepth != context.Depth || _windowTier != context.Glyphs.Tier) {
                _window = ComputeLayout(width, context, true);
                _windowWidth = width;
                _windowTheme = context.Theme;
                _windowDepth = context.Depth;
                _windowTier = context.Glyphs.Tier;
            }
            TableLayout layout = _window;
            hiddenNote = layout.HiddenMarker?.PlainText;
            int first = Math.Max(0, Math.Min(start, layout.Rows.Count));
            // A page that starts on a group heading draws it in place of the header separator (or of the top rule without
            // a header), as the whole table does for its first group, so two rules never stack.
            bool merge = !GroupHeadersAsRows && count > 0 && first < layout.Rows.Count && layout.Rows[first].Kind == TableRowKind.Group
                && (ShowHeader ? HeaderSeparator && (IsBoxed || (Border == TableBorder.Minimal || Border == TableBorder.Rule)) : IsBoxed);
            headHeight = HeadHeight(layout, merge);
            rowLines = new List<int>();
            int end = Math.Min(layout.Rows.Count, first + Math.Max(0, count));
            PresenterContext[] contexts = ColumnContexts(Presentation.CreateContext(context));
            int lines = 0;
            for (int i = first; i < end; i++) {
                TableLayoutRow row = layout.Rows[i];
                if (row.Cells == null && row.Source >= 0) {
                    row.Cells = PresentDataRow(row.Source, contexts);
                }
                FitRow(row, layout, context);
                rowLines.Add(headHeight + lines);
                lines += row.Height;
            }
            CellBuffer buffer = new CellBuffer(width, Math.Max(1, headHeight + lines)) { GlyphTier = context.Glyphs.Tier };
            Region region = new Region(buffer);
            DrawHead(region, 0, layout, context, merge, first);
            DrawRows(region, headHeight, layout, first, end, context, merge && !ShowHeader);
            for (int i = first; i < end; i++) {
                layout.Rows[i].Lines = null;
                layout.Rows[i].Cells = null;
            }
            return buffer;
        }
        /// <summary>
        /// The header cells of the last <see cref="RenderWindow"/>: the rows they span and, per shown column, its source
        /// column, first cell and width, so an interactive grid can tell which header a click hit.
        /// </summary>
        internal bool WindowHeader(out int top, out int height, out int[] columns, out int[] starts, out int[] widths) {
            top = height = 0; columns = starts = widths = new int[0];
            TableLayout? layout = _window;
            if (layout == null || !ShowHeader) { return false; }
            top = (!string.IsNullOrEmpty(Title) ? 1 : 0) + (IsBoxed ? 1 : 0);
            height = layout.HeaderHeight;
            columns = layout.Visible;
            widths = layout.Widths;
            starts = new int[widths.Length];
            int x = IsBoxed ? 1 : 0;
            for (int v = 0; v < widths.Length; v++) {
                if (IsBoxed) { x += layout.CellPadding; }
                starts[v] = x;
                x += widths[v];
                if (IsBoxed) { x += layout.CellPadding + 1; }
                else if (v < widths.Length - 1) { x += layout.Gaps[v + 1]; }
            }
            return true;
        }

        // Find in an interactive grid uses the same per-column decimal precision as its drawn window.
        internal PresenterContext[] WindowColumnContexts(RenderContext context) =>
            ColumnContexts(Presentation.CreateContext(context));

        private int HeadHeight(TableLayout layout, bool mergeFirstGroup) {
            bool boxed = IsBoxed;
            // Without a header, the first group heading is drawn as the top rule.
            int height = (!string.IsNullOrEmpty(Title) ? 1 : 0) + (boxed && !(mergeFirstGroup && !ShowHeader) ? 1 : 0);
            if (ShowHeader) {
                // When the first group heading takes the separator's place, the separator line is not part of the head.
                height += layout.HeaderHeight + (HeaderSeparator && (boxed || (Border == TableBorder.Minimal || Border == TableBorder.Rule)) && !mergeFirstGroup ? 1 : 0);
            }
            return height;
        }

        private int TailHeight(TableLayout layout) {
            bool boxed = IsBoxed;
            int height = (boxed ? 1 : 0) + (layout.HiddenMarker != null ? 1 : 0) + (layout.ShowingLine != null ? 1 : 0) + layout.HintLines.Count + (!string.IsNullOrEmpty(Caption) ? 1 : 0);
            if (layout.Total != null) {
                height += layout.Total.Height + (boxed || (Border == TableBorder.Minimal || Border == TableBorder.Rule) ? 1 : 0);
            }
            return height;
        }

        private int DrawHead(Region region, int y, TableLayout layout, RenderContext context, bool mergeFirstGroup, int firstRow = 0) {
            Style border = context.Style(Border == TableBorder.Rule ? ThemeToken.Subtle : ThemeToken.Border);
            bool boxed = IsBoxed;
            BoxGlyphs box = context.Glyphs.GetBox(BoxStyleFor(Border));
            bool section = GroupHeadersAsRows && firstRow < layout.Rows.Count && layout.Rows[firstRow].Kind == TableRowKind.Group;
            if (!string.IsNullOrEmpty(Title)) {
                int indent = Math.Max(0, Math.Min(region.Width - 1, TitleIndent ?? (boxed ? 1 : 0)));
                StyledLine title = TextWrapper.Truncate(context.Markup(Title!).JoinedLine().WithBaseStyle(context.Style(ThemeToken.Title)), Math.Max(0, region.Width - indent), context.Ellipsis);
                region.Write(indent, y++, title);
            }
            if (boxed && !(mergeFirstGroup && !ShowHeader)) {
                DrawRule(region, y++, layout, box.TopLeft, section && !ShowHeader ? box.Horizontal : box.TopJoint, box.TopRight, box.Horizontal, border);
            }
            if (ShowHeader) {
                y = DrawCells(region, y, layout, layout.HeaderLines, null, null, layout.HeaderHeight, box, border, context);
                if (!HeaderSeparator || mergeFirstGroup) {
                    // The underlined header carries the separation, or the first group heading is drawn as the separator.
                } else if (boxed) {
                    // Close header columns above a spanning section; a cross would leave downward stubs.
                    DrawRule(region, y++, layout, box.LeftJoint, section ? box.BottomJoint : box.Cross, box.RightJoint, box.Horizontal, border);
                } else if ((Border == TableBorder.Minimal || Border == TableBorder.Rule)) {
                    DrawRule(region, y++, layout, string.Empty, " ", string.Empty, context.Glyphs.Get(Glyph.RuleLine), border, skipBlankHeaders: true);
                }
            }
            return y;
        }

        // mergeTop: the first row is a group heading drawn as the table's top rule (a boxed table without a header).
        private int DrawRows(Region region, int y, TableLayout layout, int start, int end, RenderContext context, bool mergeTop) {
            Style border = context.Style(Border == TableBorder.Rule ? ThemeToken.Subtle : ThemeToken.Border);
            BoxGlyphs box = context.Glyphs.GetBox(BoxStyleFor(Border));
            for (int i = start; i < end; i++) {
                TableLayoutRow row = layout.Rows[i];
                if (row.Kind == TableRowKind.Group) {
                    y += Math.Max(0, row.Height - 1);
                    y = DrawGroupRule(region, y, layout, row.Spanning!, box, border, context, mergeTop && i == start);
                } else {
                    y = DrawCells(region, y, layout, row.Lines!, row.Cells, row.VisualCells, row.BodyHeight, box, border, context);
                    if (row.Below != null) {
                        foreach (StyledLine detail in row.Below) { region.Write(0, y++, detail); }
                    }
                }
            }
            return y;
        }

        private void DrawTail(Region region, int y, TableLayout layout, RenderContext context) {
            Style border = context.Style(Border == TableBorder.Rule ? ThemeToken.Subtle : ThemeToken.Border);
            bool boxed = IsBoxed;
            BoxGlyphs box = context.Glyphs.GetBox(BoxStyleFor(Border));
            if (layout.Total != null) {
                if (boxed) {
                    DrawRule(region, y++, layout, box.LeftJoint, box.Cross, box.RightJoint, box.Horizontal, border);
                } else if ((Border == TableBorder.Minimal || Border == TableBorder.Rule)) {
                    DrawRule(region, y++, layout, string.Empty, " ", string.Empty, context.Glyphs.Get(Glyph.RuleLine), border);
                }
                y = DrawCells(region, y, layout, layout.Total.Lines!, layout.Total.Cells, layout.Total.VisualCells, layout.Total.BodyHeight, box, border, context);
                if (layout.Total.Below != null) {
                    foreach (StyledLine detail in layout.Total.Below) { region.Write(0, y++, detail); }
                }
            }
            if (boxed) {
                DrawRule(region, y++, layout, box.BottomLeft, box.BottomJoint, box.BottomRight, box.Horizontal, border);
            }
            int indent = boxed ? 1 : 0;
            foreach (StyledLine hint in layout.HintLines) { region.Write(indent, y++, hint); }
            if (layout.HiddenMarker != null && y < region.Height) {
                region.Write(indent, y++, layout.HiddenMarker);
            }
            if (layout.ShowingLine != null && y < region.Height) {
                region.Write(indent, y++, layout.ShowingLine);
            }
            if (!string.IsNullOrEmpty(Caption) && y < region.Height) {
                StyledLine caption = TextWrapper.Truncate(context.Markup(Caption!).JoinedLine().WithBaseStyle(context.Style(ThemeToken.Muted)), region.Width, context.Ellipsis);
                region.Write(indent, y, caption);
            }
        }
        private void DrawRule(Region region, int y, TableLayout layout, string left, string joint, string right, string line, Style style, bool skipBlankHeaders = false) {
            if (y >= region.Height) {
                return;
            }
            int x = 0;
            if (left.Length > 0) {
                region.Put(x++, y, left, style);
            }
            for (int v = 0; v < layout.Widths.Length; v++) {
                int span = layout.Widths[v] + (IsBoxed ? 2 * layout.CellPadding : 0);
                TableColumn column = _columns[layout.Visible[v]];
                if (!(Border == TableBorder.Rule || skipBlankHeaders) || ((!skipBlankHeaders || column.HeaderSeparator) && !string.IsNullOrWhiteSpace(Markup.Strip(column.Header)))) { region.HorizontalLine(x, y, span, line, style); }
                x += span;
                if (v < layout.Widths.Length - 1) {
                    if (IsBoxed) {
                        region.Put(x++, y, joint, style);
                    } else {
                        x += layout.Gaps[v + 1];
                    }
                }
            }
            if (right.Length > 0) {
                region.Put(x, y, right, style);
            }
        }

        // A group heading as a labelled rule: "├─ 1Password · 5 ──┼────┼───┤". The rule closes the columns of the group
        // above and opens them below on one line; the layout widens the first column to hold the label when the window
        // allows, so the column lines stay joined. Without a border the heading is the label alone. At the top of a boxed
        // table without a header the heading is the top rule ("╭─ 1Password · 5 ──┬────╮").
        private int DrawGroupRule(Region region, int y, TableLayout layout, StyledLine text, BoxGlyphs box, Style border, RenderContext context, bool top = false) {
            if (y >= region.Height) {
                return y;
            }
            if (GroupHeadersAsRows) {
                region.HorizontalLine(0, y, layout.TotalWidth, " ", Style.Plain);
                if (IsBoxed) {
                    region.Put(0, y, box.Vertical, border);
                    region.Put(layout.TotalWidth - 1, y, box.Vertical, border);
                }
                int inset = IsBoxed ? 1 + layout.CellPadding : 0;
                region.Write(inset, y, TextWrapper.Truncate(text, Math.Max(0, layout.TotalWidth - 2 * inset), context.Ellipsis));
                return y + 1;
            }
            int start;
            int room;
            if (IsBoxed) {
                if (top) {
                    DrawRule(region, y, layout, box.TopLeft, box.TopJoint, box.TopRight, box.Horizontal, border);
                } else {
                    DrawRule(region, y, layout, box.LeftJoint, box.Cross, box.RightJoint, box.Horizontal, border);
                }
                start = 2;
                room = layout.TotalWidth - 6;
            } else if ((Border == TableBorder.Minimal || Border == TableBorder.Rule)) {
                DrawRule(region, y, layout, string.Empty, " ", string.Empty, context.Glyphs.Get(Glyph.RuleLine), border);
                start = 1;
                room = layout.TotalWidth - 3;
            } else {
                region.Write(0, y, TextWrapper.Truncate(text, Math.Max(1, layout.TotalWidth), context.Ellipsis));
                return y + 1;
            }
            if (room < 1) {
                // Too narrow for a label: the rule alone.
                return y + 1;
            }
            StyledLine label = TextWrapper.Truncate(text, room, context.Ellipsis);
            region.Put(start, y, " ", Style.Plain);
            int end = region.Write(start + 1, y, label);
            region.Put(end, y, " ", Style.Plain);
            return y + 1;
        }

        private int DrawCells(Region region, int y, TableLayout layout, List<StyledLine>[] lines, CellContent[]? cells, int[]? visuals, int height, BoxGlyphs box, Style border, RenderContext context) {
            for (int line = 0; line < height && y < region.Height; line++, y++) {
                int x = 0;
                if (IsBoxed) {
                    region.Put(x++, y, box.Vertical, border);
                }
                for (int v = 0; v < layout.Widths.Length; v++) {
                    int width = layout.Widths[v];
                    if (IsBoxed) {
                        x += layout.CellPadding;
                    }
                    int visual = visuals != null ? visuals[v] : 0;
                    if (visual > 0 && line == 0 && cells != null) {
                        PresentedValueDraw(region, x, y, visual, cells[layout.Visible[v]], context);
                    }
                    int textX = x + (visual > 0 ? visual + 1 : 0);
                    int textWidth = width - (visual > 0 ? visual + 1 : 0);
                    if (line < lines[v].Count) {
                        StyledLine text = lines[v][line];
                        int offset = 0;
                        HorizontalAlignment alignment = cells == null ? _columns[layout.Visible[v]].HeaderAlignment ?? layout.Alignments[v]
                            : visual > 0 ? cells[layout.Visible[v]].Alignment ?? layout.Alignments[v] : layout.Alignments[v];
                        if (alignment == HorizontalAlignment.Right) {
                            offset = Math.Max(0, textWidth - text.Width);
                        } else if (alignment == HorizontalAlignment.Center) {
                            offset = Math.Max(0, (textWidth - text.Width) / 2);
                        }
                        region.Write(textX + offset, y, text, textWidth - offset);
                    }
                    x += width;
                    if (IsBoxed) {
                        x += layout.CellPadding;
                        region.Put(x++, y, box.Vertical, border);
                    } else if (v < layout.Widths.Length - 1) {
                        x += layout.Gaps[v + 1];
                    }
                }
            }
            return y;
        }

        private static void PresentedValueDraw(Region region, int x, int y, int cells, CellContent content, RenderContext context) {
            if (content.Presented != null) {
                CellRendering.DrawVisual(region, x, y, cells, content.Presented, context);
            }
        }
    }
}
