using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Prompts;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Widgets {
    public sealed class PromptThemeFileTests {
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 6, 15, 14, 25, 0, TimeSpan.Zero);

        [Fact]
        public void SavedThemeReadsBackTheSameConfiguration() {
            var configuration = new PromptConfiguration(PromptStyle.Diamond, PromptLayout.TwoLine, new[] { "path", "git" }, new[] { "time" },
                null, true, false, new Dictionary<string, PromptSegmentOptions> {
                    ["git"] = new PromptSegmentOptions(new Dictionary<string, string> { ["Background"] = "#ff9248", ["Foreground"] = "Surface", ["Stash"] = "true" })
                }, "$");
            PromptThemeFile saved = PromptThemeFile.FromConfiguration("Team", configuration, "Shared prompt");

            PromptThemeFile read = PromptThemeFile.Parse(saved.ToJson());

            Assert.Equal(("Team", "Shared prompt"), (read.Name, read.Description));
            PromptConfiguration result = read.Configuration;
            Assert.Equal((PromptStyle.Diamond, PromptLayout.TwoLine, "$", true, false), (result.Style, result.Layout, result.Marker, result.Hints, result.ShellIntegration));
            Assert.Equal(new[] { "path", "git" }, result.Left);
            Assert.Equal(new[] { "time" }, result.Right);
            Assert.Null(result.Transient);
            Assert.Equal(configuration.Segments["git"].Values.OrderBy(pair => pair.Key), result.Segments["git"].Values.OrderBy(pair => pair.Key));
        }

        [Theory]
        [InlineData("{\"Name\":\"x\",\"Colour\":\"red\"}", "Colour is not a known setting")]
        [InlineData("{\"Name\":\"x\",\"Left\":[\"spotify\"]}", "Unknown prompt segment 'spotify'")]
        [InlineData("{\"Name\":\"x\",\"Segments\":{\"git\":{\"Background\":\"not-a-colour\"}}}", "Segments.git.Background must be a theme role or a colour")]
        [InlineData("{\"Name\":\"x\",\"Marker\":\"far too long\"}", "input marker needs one to 8 characters")]
        [InlineData("{\"Name\":\"x\",\"SchemaVersion\":2}", "SchemaVersion must be 1")]
        [InlineData("{\"Left\":[\"path\"]}", "Name must be non-empty text")]
        public void InvalidThemeIsRejectedWithTheSettingItNames(string json, string message) {
            FormatException error = Assert.Throws<FormatException>(() => PromptThemeFile.Parse(json));
            Assert.Contains(message, error.Message);
        }

        [Fact]
        public void EveryPresetIsAValidThemeWithItsOwnName() {
            foreach (string preset in PromptConfiguration.Presets) {
                PromptThemeFile file = PromptThemeFile.Parse(PromptThemeFile.FromPreset(preset.ToLowerInvariant()).ToJson());
                Assert.Equal(preset, file.Name);
            }
        }

        [Fact]
        public void SegmentColoursFillPowerlineSegmentsAndInkPlainOnes() {
            var terminal = TerminalProfile.Fixed(80, 24, ColorDepth.TrueColor, GlyphTier.Full).WithCulture(System.Globalization.CultureInfo.InvariantCulture);
            var options = new Dictionary<string, PromptSegmentOptions> {
                ["time"] = new PromptSegmentOptions(new Dictionary<string, string> { ["Background"] = "#102030", ["Foreground"] = "#405060" })
            };
            string Render(PromptStyle style) => new ShellPrompt {
                Context = new PromptContext("/", terminal, Theme.Dark, Now),
                Configuration = new PromptConfiguration(style, PromptLayout.Compact, new[] { "time" }, null, null, false, false, options, null)
            }.ToAnsi(new RenderContext(terminal, Theme.Dark), 80);

            string powerline = Render(PromptStyle.Powerline);
            Assert.Contains("38;2;64;80;96;48;2;16;32;48m 14:25 ", powerline.Replace("\u001b[", string.Empty));
            string plain = Render(PromptStyle.Plain);
            Assert.Contains("38;2;64;80;96;48;2;16;32;48m14:25", plain.Replace("\u001b[", string.Empty));
        }

        [Theory]
        [InlineData(GlyphTier.Full, "❯ ")]
        [InlineData(GlyphTier.Basic, "> ")]
        [InlineData(GlyphTier.Ascii, "> ")]
        public void MarkerFallsBackWhereTheGlyphTierCannotDrawIt(GlyphTier tier, string expected) {
            var terminal = TerminalProfile.Fixed(40, 24, ColorDepth.None, tier);
            string text = new ShellPrompt {
                Context = new PromptContext("/", terminal, Theme.Dark, Now),
                Configuration = PromptConfiguration.FromPreset("Minimal")
            }.ToAnsi(new RenderContext(terminal, Theme.Dark), 40);
            Assert.EndsWith(expected, text);
        }

        [Fact]
        public void OhMyPoshThemeKeepsWhatMapsAndListsWhatDoesNot() {
            const string json = @"{
  ""$schema"": ""https://example.invalid/schema.json"",
  ""version"": 3,
  ""console_title_template"": ""{{ .Folder }}"",
  ""palette"": { ""blue"": ""#61AFEF"", ""alias"": ""p:blue"" },
  ""blocks"": [
    { ""type"": ""prompt"", ""alignment"": ""left"", ""newline"": true, ""segments"": [
      { ""type"": ""root"", ""style"": ""powerline"", ""background"": ""red"", ""foreground"": ""lightWhite"" },
      { ""type"": ""path"", ""style"": ""powerline"", ""powerline_symbol"": ""x"", ""background"": ""p:alias"", ""foreground"": ""#111"", ""template"": "" {{ .Path }} "",
        ""options"": { ""style"": ""folder"" } },
      { ""type"": ""git"", ""style"": ""powerline"", ""background"": ""#95ffa4"", ""background_templates"": [ ""{{ if .Working.Changed }}#ff9248{{ end }}"" ],
        ""properties"": { ""fetch_status"": true, ""fetch_stash_count"": true } },
      { ""type"": ""spotify"", ""style"": ""powerline"" }
    ] },
    { ""type"": ""rprompt"", ""segments"": [
      { ""type"": ""executiontime"", ""style"": ""plain"", ""foreground"": ""p:missing"", ""properties"": { ""threshold"": 500 } },
      { ""type"": ""time"", ""style"": ""plain"", ""foreground"": ""transparent"", ""properties"": { ""time_format"": ""15:04:05"" } }
    ] },
    { ""type"": ""prompt"", ""alignment"": ""left"", ""newline"": true, ""segments"": [
      { ""type"": ""text"", ""style"": ""plain"", ""template"": ""❯ "" }
    ] }
  ],
  ""transient_prompt"": { ""template"": ""❯ "" },
  ""tooltips"": [ { ""type"": ""aws"", ""tips"": [ ""aws"", ""terraform"" ] }, { ""type"": ""docker"", ""tips"": [ ""docker"" ] } ]
}";
            PromptThemeImport result = PromptThemeImport.FromOhMyPosh(json, "sample");
            PromptConfiguration configuration = result.Theme.Configuration;

            Assert.Equal((PromptStyle.Powerline, PromptLayout.TwoLine, "❯", true), (configuration.Style, configuration.Layout, configuration.Marker, configuration.Hints));
            Assert.Equal(new[] { "admin", "path", "git" }, configuration.Left);
            Assert.Equal(new[] { "duration", "time" }, configuration.Right);
            Assert.Equal(Array.Empty<string>(), configuration.Transient);
            Assert.Equal(("1", "15"), (configuration.Segments["admin"].Get("Background"), configuration.Segments["admin"].Get("Foreground")));
            Assert.Equal(("#61afef", "#111", "Folder"), (configuration.Segments["path"].Get("Background"), configuration.Segments["path"].Get("Foreground"), configuration.Segments["path"].Get("Style")));
            Assert.Equal(("true", "true"), (configuration.Segments["git"].Get("Counts"), configuration.Segments["git"].Get("Stash")));
            Assert.Equal("00:00:00.5000000", configuration.Segments["duration"].Get("Threshold"));
            Assert.Equal("HH':'mm':'ss", configuration.Segments["time"].Get("Format"));
            Assert.Equal("aws,terraform", configuration.Segments["aws"].Get("Commands"));
            Assert.Equal("docker", configuration.Segments["docker"].Get("Commands"));
            Assert.Equal(new[] {
                "Setting 'console_title_template' is not read.",
                "Segments without a ConsoleMonster equivalent were left out: spotify.",
                "Segment text templates are not read; each segment shows its standard text.",
                "Conditional colours are not read; each segment keeps its base colour.",
                "Custom separators and caps use the glyphs of the chosen style.",
                "Colours p:missing, transparent follow the theme instead.",
                "Mixed segment styles use Powerline for every segment."
            }, result.Notes);
            Assert.Equal(configuration.Left, PromptThemeFile.Parse(result.Theme.ToJson()).Configuration.Left);
        }

        [Fact]
        public void SavingOverAThemeReplacesItAndLeavesNoTemporaryFile() {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cmon-theme-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(folder);
            try {
                string path = System.IO.Path.Combine(folder, "mine.prompt.json");
                PromptThemeFile.FromConfiguration("first", new PromptConfiguration()).Save(path);
                PromptThemeFile.FromConfiguration("second", new PromptConfiguration()).Save(path);

                Assert.Equal("second", PromptThemeFile.Load(path).Name);
                Assert.Equal(new[] { path }, System.IO.Directory.GetFiles(folder));
            } finally {
                System.IO.Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ARepeatedSegmentKeepsItsFirstCopyAndSaysSo() {
            const string json = "{\"blocks\":[{\"segments\":[{\"type\":\"path\",\"foreground\":\"red\"}]},"
                + "{\"type\":\"rprompt\",\"segments\":[{\"type\":\"path\",\"foreground\":\"blue\"}]}]}";

            PromptThemeImport result = PromptThemeImport.FromOhMyPosh(json, "twice"); // red reads as palette colour 1, blue as 4

            Assert.Equal(new[] { "path" }, result.Theme.Configuration.Left);
            Assert.Equal("1", result.Theme.Configuration.Segments["path"].Get("Foreground"));
            Assert.Empty(result.Theme.Configuration.Right);
            Assert.Contains("A segment appears once; later copies of path and their colours were left out.", result.Notes);
        }

        [Theory]
        [InlineData("15:04", "HH':'mm")]
        [InlineData("3:04 PM", "h':'mm' 'tt")]
        [InlineData("Monday 02 Jan 2006", "dddd' 'dd' 'MMM' 'yyyy")]
        [InlineData("15", "HH")]
        [InlineData("15%", "HH'%'")]
        [InlineData("MST 15:04", null)]
        public void GoTimeLayoutsBecomeDotNetFormats(string layout, string? expected) {
            string json = "{\"blocks\":[{\"segments\":[{\"type\":\"time\",\"properties\":{\"time_format\":\"" + layout + "\"}}]}]}";
            PromptConfiguration configuration = PromptThemeImport.FromOhMyPosh(json, "clock").Theme.Configuration;
            Assert.Equal(expected ?? string.Empty, configuration.Segments.TryGetValue("time", out PromptSegmentOptions? time) ? time.Get("Format") : string.Empty);
            if (expected != null) { _ = Now.ToString(expected, System.Globalization.CultureInfo.InvariantCulture); }
        }
    }
}
