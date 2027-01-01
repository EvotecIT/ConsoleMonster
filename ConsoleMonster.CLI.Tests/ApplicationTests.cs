using System;
using System.IO;
using System.Threading.Tasks;
using ConsoleMonster.Tests.FileSystem;
using Xunit;

namespace ConsoleMonster.CLI.Tests {
    public sealed class ApplicationTests {
        [Fact]
        public async Task RedirectedLauncherAndBareCommandAreFiniteAndExplainHowToStartApplications() {
            var help = await CmonProcess.Run("");
            Assert.Equal(0, help.Code);
            Assert.Contains("cmon [command]", help.Output);
            Assert.Contains("pick", help.Output);
            var menu = await CmonProcess.Run("", "launch");
            Assert.Equal(0, menu.Code);
            Assert.Contains("cmon files", menu.Output);
            Assert.Contains("cmon edit", menu.Output);
            Assert.Contains("cmon explore", menu.Output);
            Assert.DoesNotContain('\u001b', menu.Output);
        }

        [Fact]
        public async Task BareFileNameUsesReaderAndExplicitCommandKeepsItsMeaning() {
            using var temp = new TempFolder();
            string path = temp.File("user notes.md", "# **Heading**\n\nmessage");
            var implicitView = await CmonProcess.Run("", path, "--width", "38");
            var explicitView = await CmonProcess.Run("", "view", path, "--width", "38");
            Assert.Equal(0, implicitView.Code);
            Assert.Equal(explicitView.Output, implicitView.Output);
            Assert.Contains("Heading", implicitView.Output);
            Assert.DoesNotContain("**", implicitView.Output);
        }

        [Fact]
        public async Task ARedirectedFileKeepsItsLongLines() {
            using var temp = new TempFolder();
            string json = "{\n  \"text\": \"" + new string('w', 300) + "\",\n  \"word\": \"Zażółć\"\n}";
            var shown = await CmonProcess.Run("", "explore", temp.File("long.json", json));
            Assert.Equal(0, shown.Code);
            // These tests ask for ASCII output, which covers the text of a file too.
            Assert.Equal(json.Replace("Zażółć", "Zazolc"), shown.Output.Replace("\r\n", "\n").TrimEnd());
        }

        [Fact]
        public async Task AFileCannotGiveCommandsToAnAzurePipeline() {
            using var temp = new TempFolder();
            string path = temp.File("note.json", "{ \"text\": \"##vso[task.setvariable variable=X]changed\" }");
            var shown = await CmonProcess.RunWith("TF_BUILD", "True", "", "view", path);
            Assert.Contains("changed", shown.Output);
            Assert.DoesNotContain("##vso[", shown.Output);
        }

        [Theory]
        [InlineData("a.jsonl", "{\"a\":1}\n\nnot json", "Line 3 is not valid JSON")]
        [InlineData("a.csv", "Name;Value\na;1,5", "semicolons")]
        [InlineData("b.csv", "Name,Value\na,1\nb", "Row 3 has 1 field")]
        public async Task ADamagedFileIsRefusedWithThePlaceOfTheProblem(string name, string content, string expected) {
            using var temp = new TempFolder();
            var shown = await CmonProcess.Run("", "view", temp.File(name, content));
            Assert.NotEqual(0, shown.Code);
            Assert.Contains(expected, shown.Error);
        }

        [Fact]
        public async Task PickKeepsOnlyMatchingDataOnStandardOutput() {
            var item = await CmonProcess.Run("server01\nWEB node\nserver02", "pick", "--filter", "web");
            Assert.Equal(0, item.Code);
            Assert.Empty(item.Error);
            Assert.Equal("WEB node\n", item.Output.Replace("\r\n", "\n"));
            var noMatch = await CmonProcess.Run("server01", "pick", "--filter", "web");
            Assert.Equal(1, noMatch.Code);
            Assert.Empty(noMatch.Output);
            var control = await CmonProcess.Run("unsafe\u001b[0m", "pick", "--first");
            Assert.NotEqual(0, control.Code);
            Assert.Empty(control.Output);
            Assert.DoesNotContain('\u001b', control.Error);
        }

        [Fact]
        public async Task StartupAndThemePersistWithoutOverwritingOtherSettingsOrOpeningAPagerInAPipe() {
            using var temp = new TempFolder();
            string file = temp.File("settings.json", "{\"OtherSection\":{\"nested\":\"kept\"}}");
            Task<(int Code, string Output, string Error)> Run(params string[] args) => CmonProcess.RunWithSettings(file, "", args);
            Assert.Equal(0, (await Run("config", "set", "startup", "files")).Code);
            Assert.Equal(0, (await Run("theme", "Light", "--save")).Code);
            string saved = File.ReadAllText(file);
            Assert.Contains("Light", saved);
            Assert.Contains("kept", saved);
            Assert.Contains("Startup = files", (await Run("config", "list")).Output);
            Assert.Contains("cmon [command]", (await Run()).Output);
            Assert.NotEqual(0, (await Run("config", "set", "startup", "unknown")).Code);
            Assert.Equal(saved, File.ReadAllText(file));
            Assert.Equal(0, (await Run("config", "reset", "startup")).Code);
            var report = await Run("doctor");
            Assert.Equal(0, report.Code);
            Assert.Contains("Startup = launcher", report.Output);
            Assert.Contains("Output redirected  True", report.Output);
            Assert.Contains("Light", File.ReadAllText(file));
        }
    }
}
