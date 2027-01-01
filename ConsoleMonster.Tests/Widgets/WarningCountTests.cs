using System.Globalization;
using ConsoleMonster;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Canvas;
using ConsoleMonster.Localization;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Widgets {
    public sealed class WarningCountTests {
        [Theory]
        [InlineData(0, "0 warnings")]
        [InlineData(1, "1 warning")]
        [InlineData(2, "2 warnings")]
        public void CountLabel_Warnings_SelectsSingularOnlyForOne(int count, string expected) {
            RenderContext context = new RenderContext(TerminalProfile.Fixed(120, 20), Theme.Dark);
            Assert.Equal(expected, CellMap.CountLabel(StatusKind.Warn, count, context));
        }

        [Fact]
        public void Lanes_Summary_SelectsSingularForOneWarning() {
            // The sentence of a finished lane in linear output.
            static string? Line(int warned) {
                Lanes lanes = new Lanes();
                lanes.Apply(new LiveEvent("lanes", "add", "dc01", "DC01", total: 2));
                for (int i = 0; i < warned; i++) { lanes.Apply(new LiveEvent("lanes", "advance", "dc01", status: "warn", value: 1)); }
                LiveEvent complete = new LiveEvent("lanes", "complete", "dc01");
                lanes.Apply(complete);
                return lanes.Describe(complete);
            }
            Assert.Contains("0 passed, 0 failed, 1 warning in", Line(1));
            Assert.Contains("0 passed, 0 failed, 2 warnings in", Line(2));
        }

        [Theory]
        [InlineData("de", "1 Warnung")]
        [InlineData("es", "1 advertencia")]
        [InlineData("fr", "1 avertissement")]
        [InlineData("it", "1 avviso")]
        [InlineData("pl", "1 ostrzeżenie")]
        public void Warnings_One_UsesLocalizedSingular(string language, string expected) {
            WidgetLabels labels = WidgetLabels.For(CultureInfo.GetCultureInfo(language));
            Assert.Equal(expected, WidgetLabels.Format(labels.Warnings(1), "1"));
        }
    }
}
