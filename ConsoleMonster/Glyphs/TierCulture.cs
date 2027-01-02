using System.Globalization;
using System.Runtime.CompilerServices;
using ConsoleMonster.Capabilities;

namespace ConsoleMonster.Glyphs {
    /// <summary>
    /// A culture whose number separators a glyph tier can draw. A French or Polish number is grouped with a narrow or
    /// no-break space that ASCII does not have; the digits are data, the separators are formatting.
    /// </summary>
    internal static class TierCulture {
        private static readonly ConditionalWeakTable<CultureInfo, CultureInfo> Ascii = new ConditionalWeakTable<CultureInfo, CultureInfo>();
        private static readonly ConditionalWeakTable<CultureInfo, CultureInfo> Basic = new ConditionalWeakTable<CultureInfo, CultureInfo>();

        internal static CultureInfo For(CultureInfo culture, GlyphTier tier) =>
            tier == GlyphTier.Full ? culture : (tier == GlyphTier.Ascii ? Ascii : Basic).GetValue(culture, source => Create(source, tier));

        private static CultureInfo Create(CultureInfo culture, GlyphTier tier) {
            NumberFormatInfo format = (NumberFormatInfo)culture.NumberFormat.Clone();
            string Own(string text) => SymbolFallback.Own(text.Replace('\u2212', '-'), tier);
            format.NumberGroupSeparator = Own(format.NumberGroupSeparator);
            format.NumberDecimalSeparator = Own(format.NumberDecimalSeparator);
            format.PercentGroupSeparator = Own(format.PercentGroupSeparator);
            format.PercentDecimalSeparator = Own(format.PercentDecimalSeparator);
            format.PercentSymbol = Own(format.PercentSymbol);
            format.NegativeSign = Own(format.NegativeSign);
            format.PositiveSign = Own(format.PositiveSign);
            if (format.NumberGroupSeparator == culture.NumberFormat.NumberGroupSeparator && format.NumberDecimalSeparator == culture.NumberFormat.NumberDecimalSeparator
                && format.PercentGroupSeparator == culture.NumberFormat.PercentGroupSeparator && format.PercentDecimalSeparator == culture.NumberFormat.PercentDecimalSeparator
                && format.PercentSymbol == culture.NumberFormat.PercentSymbol && format.NegativeSign == culture.NumberFormat.NegativeSign
                && format.PositiveSign == culture.NumberFormat.PositiveSign) {
                return culture;
            }
            CultureInfo copy = (CultureInfo)culture.Clone();
            copy.NumberFormat = format;
            return copy;
        }
    }
}
