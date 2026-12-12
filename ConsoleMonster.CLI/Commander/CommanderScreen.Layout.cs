using System;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Apps.Commander {
    internal sealed partial class CommanderScreen {
        private readonly BytesPresenter _bytes = new BytesPresenter();

        public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth,
            constraints.IsHeightUnbounded ? 1 : constraints.MaxHeight);

        public void Render(Region region, RenderContext context) {
            if (region.Width < 1 || region.Height < 1) { _areas = Array.Empty<PanelArea>(); return; }
            int height = region.Height - 1;
            bool narrow = region.Width < 80;
            if (narrow) {
                var only = region.Sub(0, 0, region.Width, height);
                DrawPanel(only, context, _model.Active, _model.ActiveSide);
                _areas = new[] { Snapshot(only.Bounds, _model.ActiveSide) };
            } else {
                int left = region.Width / 2;
                var first = region.Sub(0, 0, left, height);
                var second = region.Sub(left, 0, region.Width - left, height);
                DrawPanel(first, context, _model.Left, CommanderSide.Left);
                DrawPanel(second, context, _model.Right, CommanderSide.Right);
                _areas = _preview
                    ? new[] { Snapshot(_model.ActiveSide == CommanderSide.Left ? first.Bounds : second.Bounds, _model.ActiveSide) }
                    : new[] { Snapshot(first.Bounds, CommanderSide.Left), Snapshot(second.Bounds, CommanderSide.Right) };
            }
            string query = _model.Active.QuickSearch;
            string line = _operation != null ? _status : _model.Active.Error ?? (query.Length > 0 ? "Find  " + query : _status);
            region.Write(0, height, TextSanitizer.Clean(line), context.Style(_model.Active.Error == null ? ThemeToken.Info : ThemeToken.Fail));
        }

        private void DrawPanel(Region area, RenderContext context, CommanderPanel panel, CommanderSide side) {
            bool active = side == _model.ActiveSide;
            if (_preview && !active) { DrawPreview(area, context); return; }
            string sort = panel.SortColumn + (panel.SortDescending ? " v" : " ^");
            string prefix = (active ? "> " : "") + side + " ";
            // Panel reserves six cells for title framing and three around the sort caption.
            int budget = Math.Max(1, area.Width - 9 - sort.Length - prefix.Length);
            string path = TextWrapper.TruncateMiddle(TextSanitizer.Clean(panel.Folder), budget, context.Ellipsis);
            var presenter = new PresenterContext(context);
            string footer = (panel.Entries.Count - (panel.Entries.Count > 0 && panel.Entries[0].IsParent ? 1 : 0)) + " items";
            if (panel.MarkedCount > 0) {
                footer = panel.MarkedCount + " marked  " + _bytes.Present(panel.MarkedSize, presenter).Text +
                    (panel.MarkedSizeIsComplete ? "" : "+") + "  " + footer;
            }
            new Panel(new Listing(panel, active, presenter, _bytes), Markup.Escape(prefix + path)) {
                HeaderRight = sort, Caption = footer, PaddingLeft = 0, PaddingRight = 0,
                BorderRole = active ? ThemeToken.Accent : ThemeToken.Border
            }.Render(area, context);
        }

        // Draw only the visible page. The panel owns selection, marks and row ordering.
        private sealed class Listing(CommanderPanel panel, bool active, PresenterContext presenter, BytesPresenter bytes) : IWidget {
            public Size Measure(Constraints constraints, RenderContext context) => new Size(constraints.MaxWidth, Math.Min(panel.Entries.Count + 1, constraints.MaxHeight));

            public void Render(Region area, RenderContext context) {
                int rows = Math.Max(1, area.Height - 1);
                panel.PageSize = rows;
                int first = FirstRow(panel);
                bool dates = area.Width >= 51;
                int sizeColumn = area.Width - (dates ? 23 : 11);
                Style header = context.Style(ThemeToken.Header);
                area.Write(3, 0, "Name", header);
                area.Write(sizeColumn + 5, 0, "Size", header);
                if (dates) { area.Write(area.Width - 11, 0, "Modified", header); }
                for (int row = 0; row < rows && first + row < panel.Entries.Count; row++) {
                    PanelEntry item = panel.Entries[first + row];
                    bool marked = panel.IsMarked(item);
                    bool current = panel.CursorIndex == first + row;
                    Style style = context.Style(marked ? ThemeToken.Warn : item.IsFolder ? ThemeToken.Accent : ThemeToken.Text);
                    if (current && active) {
                        style = style.With(TextDecoration.Reverse);
                        area.HorizontalLine(0, row + 1, area.Width, " ", style);
                    }
                    string prefix = (current ? ">" : " ") + (marked ? "*" : " ") + (item.IsLink ? "@" : item.IsFolder ? "/" : " ");
                    area.Write(0, row + 1, prefix, style);
                    string name = TextWrapper.TruncateMiddle(TextSanitizer.Clean(item.Name), Math.Max(1, sizeColumn - 4), context.Ellipsis);
                    area.Write(3, row + 1, name, style);
                    if (item.IsParent) { continue; }
                    string size = item.Size is long count ? bytes.Present(count, presenter).Text : item.IsLink ? "Link" : "Folder";
                    area.Write(sizeColumn, row + 1, size.PadLeft(10), style, 10);
                    if (dates) { area.Write(area.Width - 11, row + 1, item.Modified.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), style); }
                }
            }
        }
    }
}
