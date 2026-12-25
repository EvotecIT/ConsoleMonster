using System;
using System.Collections.Generic;
using System.Linq;
using SiteFrames;
using Xunit;

namespace SiteFrames.Tests {
    /// <summary>The site states versions, counts and target frameworks only through generated facts, and release notes come from the changelog.</summary>
    public sealed class SiteFactsContracts {
        private static readonly HashSet<string> Released = new HashSet<string>(StringComparer.Ordinal) { "2.3.0", "3.0.2", "3.0.3" };

        private static readonly List<HashSet<string>> Targets = new List<HashSet<string>> {
            new HashSet<string>(new[] { ".NET Standard 2.0", ".NET Framework 4.7.2", ".NET 10" }, StringComparer.Ordinal),
            new HashSet<string>(new[] { ".NET Framework 4.7.2", ".NET 10" }, StringComparer.Ordinal),
            new HashSet<string>(new[] { "net472", "net10.0" }, StringComparer.Ordinal)
        };

        private static List<string> Problems(string line, bool prose = true) => SiteFactsCheck.LineProblems(line, prose, Released, Targets).ToList();

        [Theory]
        [InlineData("| `--ConsoleMonsterVersion` | `2.3.0` | The package version. |")]
        [InlineData("new { Artifact = \"ConsoleMonster.2.0.0.nupkg\", Size = 1_482_113L },")]
        [InlineData("Install-Module ConsoleMonster -RequiredVersion 3.0.3")]
        [InlineData("The ConsoleMonster module moved to 3.0.2 last week.")]
        [InlineData("ConsoleMonster is available as Version 3.0.2.")]
        public void LineProblems_HandTypedConsoleMonsterVersion_IsReported(string line) {
            Assert.NotEmpty(Problems(line, prose: false));
        }

        [Theory]
        [InlineData("| `--ConsoleMonsterVersion` | `{{< cm-fact key=\"template\" >}}` | The package version. |")]
        [InlineData("`ConsoleMonster.Graphics` exports PNG, GIF and APNG through ChartForgeX 3.1.0.")]
        [InlineData("`ConsoleMonster.Graphics` exports PNG through ChartForgeX 3.0.3.")]
        [InlineData("new { Artifact = \"Orion.2.0.0.nupkg\", Size = 1_482_113L },")]
        public void LineProblems_FactTokenOrAnotherProductsVersion_IsAccepted(string line) {
            Assert.Empty(Problems(line, prose: false));
        }

        [Fact]
        public void LineProblems_TypedCount_IsReportedInProseOnly() {
            Assert.NotEmpty(Problems("Browse 42 programs, from a welcome screen to a dashboard."));
            Assert.Empty(Problems("Write-Host 'Generate markdown help (38 commands)'", prose: false));
        }

        [Theory]
        [InlineData("It targets .NET Standard 2.0, .NET Framework 4.7.2 and .NET 10.", true)]
        [InlineData("It targets .NET Framework 4.7.2, .NET Standard 2.0 and .NET 10.", true)]
        [InlineData("It targets .NET Framework 4.7.2, .NET 8 and .NET 10.", false)]
        [InlineData("It targets .NET Standard 2.0, .NET Framework 4.7.2 and .NET 10.0.", true)]
        [InlineData("It targets .NET Standard 2.0 and .NET 10.", false)]
        [InlineData("The cmdlets target net472 and net10.0.", true)]
        [InlineData("The cmdlets target net472 and net8.0.", false)]
        public void LineProblems_FrameworkList_MustBeSomeProjectsTargets(string line, bool accepted) {
            Assert.Equal(accepted, Problems(line).Count == 0);
        }

        [Fact]
        public void FirstSentence_StopsAtTheFirstSentenceOutsideCode() {
            Assert.Equal("`Terminal.UseScreenOwner(owner)` declares that another component draws the screen.",
                Changelog.FirstSentence("`Terminal.UseScreenOwner(owner)` declares that another component draws the screen. Output then uses stream mode."));
        }

        [Fact]
        public void Html_CodeSpanWithBackticks_KeepsItsText() {
            Assert.Equal("Use <code>a`b</code> here.", Changelog.Html("Use ``a`b`` here."));
            Assert.Equal("Use <code>x</code>.", Changelog.Html("Use `x`."));
            Assert.Equal("<code>a```b</code>", Changelog.Html("`a```b`"));
        }

        [Fact]
        public void Plain_CodeSpan_KeepsItsCharacters() {
            Assert.Equal("Show-ConsolePrompt -Preset * names each preset.", Changelog.Plain("`Show-ConsolePrompt -Preset *` names **each** preset."));
        }

        [Fact]
        public void Shorten_LongSentence_CutsAtAWord() {
            string cut = Changelog.Shorten("Test runs carry assessment results with groups, severities, reasons and links to the report in every summary they print", 60);
            Assert.True(cut.Length <= 61);
            Assert.EndsWith("…", cut, StringComparison.Ordinal);
            Assert.DoesNotContain("  ", cut, StringComparison.Ordinal);
        }

        [Fact]
        public void Highlights_CurrentReleaseWithoutLinkedHeadlines_StillLeads() {
            Changelog.Release current = Release("3.2.2", "Open every app from one launcher.");
            Changelog.Release previous = Release("3.2.1", "Plain entry.", "**[Find bar](https://consolemonster.dev/docs/app-parts/)**: search in a pane.");
            Assert.Equal(new[] { "3.2.2 Open every app from one launcher.", "3.2.1 Find bar", "3.2.1 Plain entry." },
                Changelog.Highlights(new[] { Release("Unreleased", "Not yet."), current, previous, Release("3.1.0", "Older line.") }, "3.2")
                    .Select(h => h["version"] + " " + h["title"]));
        }

        private static Changelog.Release Release(string version, params string[] items) {
            Changelog.Release release = new Changelog.Release(version, null, null);
            Changelog.Section section = new Changelog.Section("What's new");
            section.Items.AddRange(items);
            release.Sections.Add(section);
            return release;
        }

        [Fact]
        public void Url_PublishedDocument_StaysOnTheSite() {
            Assert.Equal("/guides/migrating-to-3/", Changelog.Url("Docs/Migrating-to-3.0.md"));
            Assert.Equal("/docs/colour-schemes/", Changelog.Url("https://consolemonster.dev/docs/colour-schemes/"));
            Assert.StartsWith("https://github.com/EvotecIT/ConsoleMonster/blob/master/Docs/Flow.md", Changelog.Url("Docs/Flow.md"), StringComparison.Ordinal);
        }
    }
}
