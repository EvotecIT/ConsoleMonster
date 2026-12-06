using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Prompts;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Capabilities {
    /// <summary>The prompt draws Powerline separators only where the font is known to have them, and half blocks elsewhere.</summary>
    public sealed class PowerlineGlyphTests {
        [Theory]
        [InlineData(TerminalKind.Unknown, null, null, false)]
        [InlineData(TerminalKind.Xterm, null, null, false)]
        [InlineData(TerminalKind.ITerm2, null, null, false)]
        [InlineData(TerminalKind.VisualStudioCode, null, null, true)]
        [InlineData(TerminalKind.WezTerm, null, null, true)]
        [InlineData(TerminalKind.Kitty, null, null, true)]
        [InlineData(TerminalKind.Ghostty, null, null, true)]
        [InlineData(TerminalKind.Conhost, "Consolas", null, false)]
        [InlineData(TerminalKind.Conhost, "Cascadia Mono", null, true)]
        [InlineData(TerminalKind.Conhost, "JetBrainsMono NF", null, true)]
        [InlineData(TerminalKind.Conhost, "DejaVu Sans Mono", null, false)]
        [InlineData(TerminalKind.Unknown, null, "1", true)]
        [InlineData(TerminalKind.Kitty, null, "off", false)]
        [InlineData(TerminalKind.Conhost, "Consolas", "yes", true)]
        public void TheFontOrTheTerminalDecides(TerminalKind kind, string? font, string? setting, bool expected) {
            Assert.Equal(expected, PowerlineGlyphs.Decide(kind, font, setting, () => null, out _));
        }

        [Theory]
        [InlineData(null, true)]
        [InlineData("Cascadia Code", true)]
        [InlineData("Consolas", false)]
        [InlineData("MesloLGS NF", true)]
        public void WindowsTerminalUsesTheProfileFontAndCascadiaMonoWithoutOne(string? font, bool expected) {
            Assert.Equal(expected, PowerlineGlyphs.Decide(TerminalKind.WindowsTerminal, null, null, () => font, out string reason));
            Assert.Contains(font ?? "Cascadia Mono", reason);
        }

        [Fact]
        public void WindowsTerminalSettingsGiveTheProfileFontThenTheDefaults() {
            const string settings = @"{
  // Windows Terminal accepts comments and trailing commas.
  ""defaultProfile"": ""{b}"",
  ""profiles"": {
    ""defaults"": { ""font"": { ""face"": ""Consolas"" } },
    ""list"": [
      { ""guid"": ""{a}"", ""name"": ""PowerShell"", ""font"": { ""face"": ""CaskaydiaCove NF"" }, },
      { ""guid"": ""{b}"", ""name"": ""cmd"" },
      /* the older key */
      { ""guid"": ""{c}"", ""fontFace"": ""Lucida Console"" },
    ]
  }
}";
            Assert.True(PowerlineGlyphs.FontIn(settings, "{A}", out string? first));
            Assert.Equal("CaskaydiaCove NF", first);
            Assert.True(PowerlineGlyphs.FontIn(settings, "{b}", out string? second));
            Assert.Equal("Consolas", second);
            Assert.True(PowerlineGlyphs.FontIn(settings, "{c}", out string? third));
            Assert.Equal("Lucida Console", third);
            Assert.True(PowerlineGlyphs.FontIn(settings, null, out string? fallback));
            Assert.Equal("Consolas", fallback);
            Assert.False(PowerlineGlyphs.FontIn(settings, "{missing}", out _));
        }

        [Fact]
        public void InstallationsThatDisagreeGiveTheFontWithoutTheSymbols() {
            Assert.Equal("Consolas", PowerlineGlyphs.Choose(new[] { null, "Consolas" }));
            Assert.Equal("Consolas", PowerlineGlyphs.Choose(new[] { "Consolas", "Cascadia Code" }));
            Assert.Equal("Cascadia Code", PowerlineGlyphs.Choose(new[] { "Cascadia Code", null }));
            Assert.Null(PowerlineGlyphs.Choose(new string?[0]));
        }

        [Fact]
        public void ProfileWithoutAFontLeavesTheDefault() {
            Assert.True(PowerlineGlyphs.FontIn(@"{ ""profiles"": [ { ""guid"": ""{a}"" } ] }", "{a}", out string? font));
            Assert.Null(font);
        }

        [Theory]
        [InlineData(null, true)]
        [InlineData("WezTerm", true)]
        public void DetectionRecordsTheDecisionOnTheFullTier(string? program, bool expected) {
            var variables = new Dictionary<string, string> { ["TERM"] = "xterm-256color", ["LANG"] = "en_US.UTF-8" };
            if (program != null) { variables["TERM_PROGRAM"] = program; } else { variables["CONSOLEMONSTER_POWERLINE"] = "1"; }
            TerminalProfile profile = new CapabilityDetector(new TerminalEnvironment(variables, windowWidth: 80, windowHeight: 24)).Detect();
            Assert.Equal(GlyphTier.Full, profile.Glyphs);
            Assert.Equal(expected, profile.PowerlineGlyphs);
            Assert.Contains(profile.Decisions, decision => decision.StartsWith("powerline glyphs: yes", System.StringComparison.Ordinal));
        }

        [Fact]
        public void AnUnknownUnixTerminalHasNoPowerlineGlyphs() {
            var variables = new Dictionary<string, string> { ["TERM"] = "xterm-256color", ["LANG"] = "en_US.UTF-8" };
            TerminalProfile profile = new CapabilityDetector(new TerminalEnvironment(variables, windowWidth: 80, windowHeight: 24)).Detect();
            Assert.False(profile.PowerlineGlyphs);
            Assert.False(profile.WithSize(100, 30).PowerlineGlyphs);
        }

        [Theory]
        [InlineData(null, "")]
        [InlineData(true, "")]
        [InlineData(false, "▌")]
        public void PromptUsesHalfBlocksWhenTheFontLacksTheSeparators(bool? available, string edge) {
            TerminalProfile terminal = TerminalProfile.Fixed(80, 24, ColorDepth.TrueColor, GlyphTier.Full)
                .WithCulture(System.Globalization.CultureInfo.InvariantCulture).WithPowerlineGlyphs(available);
            string text = new ShellPrompt {
                Context = new PromptContext("/", terminal, Theme.Dark, new System.DateTimeOffset(2026, 6, 15, 14, 25, 0, System.TimeSpan.Zero)),
                Configuration = PromptConfiguration.FromPreset("Powerline")
            }.ToAnsi(new RenderContext(terminal, Theme.Dark), 80);
            Assert.Contains(edge, text);
            if (available == false) { Assert.DoesNotContain("", text); }
        }
    }
}
