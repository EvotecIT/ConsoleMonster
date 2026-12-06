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
        [InlineData(TerminalKind.Conhost, "Cascadia Mono", null, false)]
        [InlineData(TerminalKind.Conhost, "Cascadia Code PL", null, true)]
        [InlineData(TerminalKind.Conhost, "CaskaydiaCove NF", null, true)]
        [InlineData(TerminalKind.Conhost, "JetBrainsMono NF", null, true)]
        [InlineData(TerminalKind.Conhost, "DejaVu Sans Mono", null, false)]
        [InlineData(TerminalKind.Unknown, null, "1", true)]
        [InlineData(TerminalKind.Kitty, null, "off", false)]
        [InlineData(TerminalKind.Conhost, "Consolas", "yes", true)]
        public void TheFontOrTheTerminalDecides(TerminalKind kind, string? font, string? setting, bool expected) {
            Assert.Equal(expected, PowerlineGlyphs.Decide(kind, font, setting, () => null, out _));
        }

        [Theory]
        [InlineData(null, true, true)]
        [InlineData("Consolas", true, true)]
        [InlineData(null, false, false)]
        [InlineData("Consolas", false, false)]
        [InlineData("Cascadia Mono PL", false, true)]
        [InlineData("MesloLGS NF", false, true)]
        public void WindowsTerminalDrawsThemUnlessItsBuiltInGlyphsAreOff(string? font, bool builtin, bool expected) {
            Assert.Equal(expected, PowerlineGlyphs.Decide(TerminalKind.WindowsTerminal, null, null, () => new TerminalFont(font, builtin), out string reason));
            Assert.Contains(builtin ? "Windows Terminal draws them" : font ?? "Cascadia Mono", reason);
            Assert.True(PowerlineGlyphs.Decide(TerminalKind.WindowsTerminal, null, null, () => null, out _));
        }

        [Fact]
        public void WindowsTerminalSettingsGiveTheProfileFontThenTheDefaults() {
            const string settings = @"{
  // Windows Terminal accepts comments and trailing commas.
  ""defaultProfile"": ""{b}"",
  ""profiles"": {
    ""defaults"": { ""font"": { ""face"": ""Consolas"", ""builtinGlyphs"": false } },
    ""list"": [
      { ""guid"": ""{a}"", ""name"": ""PowerShell"", ""font"": { ""face"": ""CaskaydiaCove NF"", ""builtinGlyphs"": true }, },
      { ""guid"": ""{b}"", ""name"": ""cmd"" },
      /* the older key */
      { ""guid"": ""{c}"", ""fontFace"": ""Lucida Console"" },
    ]
  }
}";
            Assert.True(PowerlineGlyphs.FontIn(settings, "{A}", out TerminalFont? first));
            Assert.Equal(("CaskaydiaCove NF", true), (first!.Face, first.BuiltinGlyphs));
            Assert.True(PowerlineGlyphs.FontIn(settings, "{b}", out TerminalFont? second));
            Assert.Equal(("Consolas", false), (second!.Face, second.BuiltinGlyphs));
            Assert.True(PowerlineGlyphs.FontIn(settings, "{c}", out TerminalFont? third));
            Assert.Equal(("Lucida Console", false), (third!.Face, third.BuiltinGlyphs));
            Assert.True(PowerlineGlyphs.FontIn(settings, null, out TerminalFont? fallback));
            Assert.Equal("Consolas", fallback!.Face);
            Assert.False(PowerlineGlyphs.FontIn(settings, "{missing}", out _));
        }

        [Fact]
        public void InstallationsThatDisagreeGiveTheFontWithoutTheSymbols() {
            var drawn = new TerminalFont(null, true);
            var missing = new TerminalFont("Consolas", false);
            var patched = new TerminalFont("Cascadia Code PL", false);
            Assert.Same(missing, PowerlineGlyphs.Choose(new[] { drawn, missing }));
            Assert.Same(missing, PowerlineGlyphs.Choose(new[] { missing, patched }));
            Assert.Same(patched, PowerlineGlyphs.Choose(new[] { patched, drawn }));
            Assert.Null(PowerlineGlyphs.Choose(new TerminalFont[0]));
        }

        [Fact]
        public void AChangedSettingsFileIsReadAgain() {
            string local = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cm-wt-" + System.Guid.NewGuid().ToString("N"));
            string folder = System.IO.Path.Combine(local, "Microsoft", "Windows Terminal");
            System.IO.Directory.CreateDirectory(folder);
            string path = System.IO.Path.Combine(folder, "settings.json");
            try {
                System.IO.File.WriteAllText(path, @"{ ""profiles"": [ { ""guid"": ""{a}"", ""font"": { ""face"": ""Cascadia Mono"" } } ] }");
                Assert.True(PowerlineGlyphs.WindowsTerminalFont(local, "{a}")!.Draws);
                System.IO.File.WriteAllText(path, @"{ ""profiles"": [ { ""guid"": ""{a}"", ""font"": { ""face"": ""Consolas"", ""builtinGlyphs"": false } } ] }");
                System.IO.File.SetLastWriteTimeUtc(path, System.DateTime.UtcNow.AddMinutes(1));
                Assert.False(PowerlineGlyphs.WindowsTerminalFont(local, "{a}")!.Draws);
            } finally {
                System.IO.Directory.Delete(local, true);
            }
        }

        [Fact]
        public void ProfileWithoutAFontLeavesTheDefault() {
            Assert.True(PowerlineGlyphs.FontIn(@"{ ""profiles"": [ { ""guid"": ""{a}"" } ] }", "{a}", out TerminalFont? font));
            Assert.Equal((null, true), (font!.Face, font.BuiltinGlyphs));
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
