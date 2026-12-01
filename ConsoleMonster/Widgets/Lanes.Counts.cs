using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    public sealed partial class Lanes {
        // The pass, fail and third (warning, or skipped with CountSkipped) columns always show; the other outcomes add a
        // column only when some lane counts them, with the status symbol the rest of the display uses.
        private CountLayout ResolveCounts(RenderContext context) {
            IGlyphSet g = context.Glyphs;
            bool ascii = g.Tier == GlyphTier.Ascii;
            string pass = ascii ? "P" : g.Get(Glyph.Check);
            string fail = ascii ? "F" : g.Get(Glyph.Cross);
            string warn = CountSkipped ? (ascii ? "S" : g.Get(Glyph.Skip)) : ascii ? "W" : g.Get(Glyph.Warning);
            int passed = 0;
            int failed = 0;
            int warned = 0;
            double total = 0;
            foreach (Lane lane in _lanes) {
                passed = Math.Max(passed, lane.Passed);
                failed = Math.Max(failed, lane.Failed);
                warned = Math.Max(warned, CountSkipped ? lane.Skipped : lane.Warned);
                total = Math.Max(total, lane.Total);
            }
            // A lane can never count more steps than its total, so a known total reserves every column from the first frame.
            int totalWidth = total > 0 ? CountWidth((int)Math.Min(int.MaxValue, Math.Ceiling(total)), context) : 0;
            List<ExtraCount> extras = new List<ExtraCount>();
            if (CountSkipped) {
                Extra(extras, StatusKind.Warn, ascii ? "W" : g.Get(Glyph.Warning), lane => lane.Warned, totalWidth, context);
            }
            Extra(extras, StatusKind.Error, g.StatusSymbol(StatusKind.Error), lane => lane.Errors, totalWidth, context);
            Extra(extras, StatusKind.Investigate, g.StatusSymbol(StatusKind.Investigate), lane => lane.Investigate, totalWidth, context);
            Extra(extras, StatusKind.NotRun, g.StatusSymbol(StatusKind.NotRun), lane => lane.NotRun, totalWidth, context);
            return new CountLayout(
                pass, Resolve(_passColumn, pass, CountWidth(passed, context), totalWidth),
                fail, Resolve(_failColumn, fail, CountWidth(failed, context), totalWidth),
                warn, Resolve(_warnColumn, warn, CountWidth(warned, context), totalWidth), extras);
        }

        private void Extra(List<ExtraCount> extras, StatusKind status, string symbol, Func<Lane, int> value, int totalWidth, RenderContext context) {
            int most = 0;
            foreach (Lane lane in _lanes) {
                most = Math.Max(most, value(lane));
            }
            if (most > 0) {
                extras.Add(new ExtraCount(status, symbol, DisplayWidth.Measure(symbol) + 1 + Math.Max(CountWidth(most, context), totalWidth), value));
            }
        }

        private static int Resolve(StatColumn column, string symbol, int countWidth, int totalWidth) {
            int symbolWidth = DisplayWidth.Measure(symbol) + 1;
            return column.Resolve(symbolWidth + countWidth, symbolWidth, totalWidth > 0 ? symbolWidth + totalWidth : 0);
        }

        private static int CountWidth(int value, RenderContext context) => DisplayWidth.Measure(value.ToString("N0", context.Culture));

        private void DrawCounts(Region region, int x, int y, Lane lane, CountLayout counts, RenderContext context) {
            if (lane.Status == StatusKind.Pending && lane.Value == 0) {
                return;
            }
            Style muted = context.Style(ThemeToken.Muted);
            x = DrawCount(region, x, y, counts.PassSymbol, counts.PassWidth, lane.Passed, muted, context);
            x = DrawCount(region, x + 1, y, counts.FailSymbol, counts.FailWidth, lane.Failed, lane.Failed > 0 ? context.Style(ThemeToken.Fail) : muted, context);
            int third = CountSkipped ? lane.Skipped : lane.Warned;
            x = DrawCount(region, x + 1, y, counts.WarnSymbol, counts.WarnWidth, third, third > 0 ? context.Style(CountSkipped ? ThemeToken.Skip : ThemeToken.Warn) : muted, context);
            foreach (ExtraCount extra in counts.Extras) {
                int value = extra.Value(lane);
                x = DrawCount(region, x + 1, y, extra.Symbol, extra.Width, value, value > 0 ? context.Style(extra.Status) : muted, context);
            }
        }

        private int DrawCount(Region region, int x, int y, string symbol, int width, int value, Style style, RenderContext context) {
            int symbolWidth = DisplayWidth.Measure(symbol);
            region.Write(x, y, symbol + " ", style, width);
            StatColumn.Write(region, x + symbolWidth + 1, y, width - symbolWidth - 1, value.ToString("N0", context.Culture), style, CountColumn.Alignment);
            return x + width;
        }

        /// <summary>A count column shown only while some lane counts that outcome.</summary>
        private sealed class ExtraCount {
            internal ExtraCount(StatusKind status, string symbol, int width, Func<Lane, int> value) {
                Status = status;
                Symbol = symbol;
                Width = width;
                Value = value;
            }

            internal StatusKind Status { get; }

            internal string Symbol { get; }

            internal int Width { get; }

            internal Func<Lane, int> Value { get; }
        }

        /// <summary>The resolved count columns for one frame: symbol and total width per column.</summary>
        private readonly struct CountLayout {
            internal CountLayout(string passSymbol, int passWidth, string failSymbol, int failWidth, string warnSymbol, int warnWidth, IReadOnlyList<ExtraCount>? extras = null) {
                PassSymbol = passSymbol;
                PassWidth = passWidth;
                FailSymbol = failSymbol;
                FailWidth = failWidth;
                WarnSymbol = warnSymbol;
                WarnWidth = warnWidth;
                Extras = extras ?? new ExtraCount[0];
            }

            internal string PassSymbol { get; }

            internal int PassWidth { get; }

            internal string FailSymbol { get; }

            internal int FailWidth { get; }

            internal string WarnSymbol { get; }

            internal int WarnWidth { get; }

            internal IReadOnlyList<ExtraCount> Extras { get; }

            internal int Width {
                get {
                    if (PassWidth == 0) {
                        return 0;
                    }
                    int width = PassWidth + 1 + FailWidth + 1 + WarnWidth;
                    foreach (ExtraCount extra in Extras) {
                        width += 1 + extra.Width;
                    }
                    return width;
                }
            }

            internal static CountLayout Hidden => new CountLayout(string.Empty, 0, string.Empty, 0, string.Empty, 0);
        }
    }
}
