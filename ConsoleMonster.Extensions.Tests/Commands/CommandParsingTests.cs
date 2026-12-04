using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConsoleMonster.Commands;
using Xunit;

namespace ConsoleMonster.Extensions.Tests.Commands {
    public sealed class CommandParsingTests {
        public enum Format { Table, Json, DryRun }

        [Flags]
        public enum Rights { None = 0, Read = 1, Write = 2 }

        public sealed class Tool {
            public readonly Option<bool> Verbose = new Option<bool>("--verbose", "-v") { Recursive = true, Description = "Write more." };
            public readonly Option<int> Depth = new Option<int>("--depth", "-d") { DefaultValue = 2, Description = "Levels to follow." };
            public readonly Option<Format> Format = new Option<Format>("--format") { Description = "How to write results." };
            public readonly Option<bool?> Cache = new Option<bool?>("--cache");
            public readonly Option<TimeSpan> Timeout = new Option<TimeSpan>("--timeout");
            public readonly ListOption<string> Tags = new ListOption<string>("--tag") { Separator = ',' };
            public readonly ListOption<string> Servers = new ListOption<string>("--server") { TakesFollowingValues = true };
            public readonly Option<string[]> Kinds = new Option<string[]>("--kind") { Separator = ',' };
            public readonly Option<Format[]> Formats = new Option<Format[]>("--formats") { Separator = ',' };
            public readonly Option<Rights> Rights = new Option<Rights>("--rights");
            public readonly Argument<string[]> Labels = new Argument<string[]>("labels");
            public readonly Option<string> Password = new Option<string>("--password") { Sensitive = true, Parser = text => text.Length >= 8 ? text : throw new FormatException("'" + text + "' is too short.") };
            public readonly Argument<string> Domain = new Argument<string>("domain") { Description = "The domain to check." };
            public readonly ListArgument<string> Extra = new ListArgument<string>("extra") { Optional = true };
            public readonly CommandApp App;
            public readonly Command Scan;
            public readonly Command Zone;
            public readonly Command Export;

            public Tool(bool ignoreCase = false) {
                Scan = new Command("scan", "Checks a domain.") { Depth, Format, Cache, Timeout, Tags, Servers, Kinds, Formats, Rights, Password, Domain, Extra };
                Export = new Command("export", "Exports a zone.") { new Argument<int>("count") };
                Zone = new Command("zone", "Works with zones.") { Export };
                App = new CommandApp("dnscheck", "Checks DNS.") { Verbose, Scan, Zone, new Command("label") { Labels } };
                App.IgnoreCase = ignoreCase;
            }
        }

        public static IEnumerable<object[]> Lines() {
            // Each row: the command line and what one value must be after parsing.
            yield return new object[] { "scan example.org --depth 3", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Depth)), 3 };
            yield return new object[] { "scan example.org --depth=4", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Depth)), 4 };
            yield return new object[] { "scan example.org --depth:5", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Depth)), 5 };
            yield return new object[] { "scan -d 6 example.org", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Depth)), 6 };
            yield return new object[] { "scan example.org", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Depth)), 2 };
            yield return new object[] { "scan example.org --depth 3 --depth 7", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Depth)), 7 };
            yield return new object[] { "--verbose scan example.org", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Verbose)), true };
            yield return new object[] { "scan example.org -v", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Verbose)), true };
            yield return new object[] { "scan example.org --cache false", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Cache)), false };
            yield return new object[] { "scan example.org --cache=false", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Cache)), false };
            yield return new object[] { "scan example.org", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Cache)), null! };
            yield return new object[] { "scan example.org --format dry-run", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Format)), Format.DryRun };
            yield return new object[] { "scan example.org --format JSON", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Format)), Format.Json };
            yield return new object[] { "scan example.org --timeout 1h30m", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Timeout)), TimeSpan.FromMinutes(90) };
            yield return new object[] { "scan example.org --timeout 00:00:05", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Timeout)), TimeSpan.FromSeconds(5) };
            yield return new object[] { "scan example.org --tag a,b --tag c", (Func<Tool, ParseResult, object?>)((t, r) => string.Join("|", r.GetValue(t.Tags))), "a|b|c" };
            yield return new object[] { "scan example.org --server a b --depth 1", (Func<Tool, ParseResult, object?>)((t, r) => string.Join("|", r.GetValue(t.Servers))), "a|b" };
            yield return new object[] { "scan example.org one two", (Func<Tool, ParseResult, object?>)((t, r) => string.Join("|", r.GetValue(t.Extra))), "one|two" };
            yield return new object[] { "scan -- --odd.example -x", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Domain) + "|" + string.Join("|", r.GetValue(t.Extra))), "--odd.example|-x" };
            yield return new object[] { "scan example.org --depth -1", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Depth)), -1 };
            yield return new object[] { "scan example.org --kind a,b --kind c", (Func<Tool, ParseResult, object?>)((t, r) => string.Join("|", r.GetValue(t.Kinds))), "a|b|c" };
            yield return new object[] { "scan example.org --formats json,dry-run", (Func<Tool, ParseResult, object?>)((t, r) => string.Join("|", r.GetValue(t.Formats))), "Json|DryRun" };
            yield return new object[] { "scan example.org", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Formats).Length), 0 };
            yield return new object[] { "scan example.org --rights read,write", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Rights)), Rights.Read | Rights.Write };
            yield return new object[] { "scan example.org --rights 3", (Func<Tool, ParseResult, object?>)((t, r) => r.GetValue(t.Rights)), Rights.Read | Rights.Write };
            yield return new object[] { "label a b", (Func<Tool, ParseResult, object?>)((t, r) => string.Join("|", r.GetValue(t.Labels))), "a|b" };
            yield return new object[] { "zone export 3", (Func<Tool, ParseResult, object?>)((t, r) => r.Command.Name), "export" };
        }

        [Theory]
        [MemberData(nameof(Lines))]
        public void CommandLineFormsGiveTheSameTypedValues(string line, Func<Tool, ParseResult, object?> read, object? expected) {
            var tool = new Tool();
            ParseResult result = tool.App.Parse(line);

            Assert.Empty(result.Errors);
            Assert.Equal(expected, read(tool, result));
        }

        [Theory]
        [InlineData("scan example.org --dpeth 3", "Unknown option '--dpeth'. Did you mean '--depth'?")]
        [InlineData("scan example.org --depth", "--depth needs a value.")]
        [InlineData("scan example.org --depth three", "Invalid value for --depth: 'three' is not a whole number.")]
        [InlineData("scan example.org --format xml", "Invalid value for --format: 'xml' is not one of: table, json, dry-run.")]
        [InlineData("scan example.org --format 7", "Invalid value for --format: '7' is not one of: table, json, dry-run.")]
        [InlineData("scan example.org --formats json,xml", "Invalid value for --formats: 'xml' is not one of: table, json, dry-run.")]
        [InlineData("scan", "The <domain> argument is required.")]
        [InlineData("scna example.org", "Unknown command 'scna'. Did you mean 'scan'?")]
        [InlineData("zone export 1 2", "Unexpected argument '2'.")]
        [InlineData("scan example.org --password hunter2", "The value given for --password is not valid.")]
        public void ProblemsAreReportedInTermsOfWhatWasTyped(string line, string message) {
            ParseResult result = new Tool().App.Parse(line);

            Assert.Equal(message, Assert.Single(result.Errors).Message);
            Assert.DoesNotContain(result.Errors, error => error.Message.Contains("hunter2"));
        }

        [Fact]
        public void IgnoreCaseMatchesOptionsCommandsAndListedValues() {
            var tool = new Tool(ignoreCase: true);
            tool.Format.AcceptOnly("Table", "Json");

            ParseResult result = tool.App.Parse("SCAN example.org --DEPTH 4 --Format json");

            Assert.Empty(result.Errors);
            Assert.Equal((4, Format.Json), (result.GetValue(tool.Depth), result.GetValue(tool.Format)));
            Assert.NotEmpty(new Tool().App.Parse("SCAN example.org").Errors);
        }

        [Fact]
        public void ResponseFileTokensReadAsIfTyped() {
            string file = Path.Combine(Path.GetTempPath(), "cmon-args-" + Guid.NewGuid().ToString("N") + ".rsp");
            File.WriteAllLines(file, new[] { "# defaults", "--depth 9", "--tag 'with space'" });
            try {
                var tool = new Tool();
                ParseResult result = tool.App.Parse(new[] { "scan", "@" + file, "example.org", "--depth", "1" });

                Assert.Empty(result.Errors);
                Assert.Equal((1, "with space"), (result.GetValue(tool.Depth), result.GetValue(tool.Tags).Single()));
                Assert.Contains("Could not read the response file", tool.App.Parse(new[] { "scan", "@" + file + ".missing" }).Errors[0].Message);
            } finally {
                File.Delete(file);
            }
        }

        [Fact]
        public void SuppliedValuesFillOnlyWhatTheLineLeftOutAndCountAsGiven() {
            var config = new Option<string>("--config") { Recursive = true };
            var name = new Option<string>("--name") { Required = true };
            var depth = new Option<int>("--depth") { DefaultValue = 1 };
            var run = new Command("run") { name, depth };
            var app = new CommandApp("tool") { config, run };
            app.ValueSource = (early, option) => early.GetValue(config) == "file.json" && option != config
                ? new[] { option == name ? "from-file" : "5" }
                : null;

            ParseResult supplied = app.Parse("run --config file.json --depth 2");
            ParseResult missing = app.Parse("run");

            Assert.Empty(supplied.Errors);
            Assert.Equal(("from-file", 2, true), (supplied.GetValue(name), supplied.GetValue(depth), supplied.IsGiven(name)));
            Assert.Equal("--name is required.", Assert.Single(missing.Errors).Message);
        }

        [Fact]
        public void CommandChecksSeeTypedValuesAndCanReportSeveralProblems() {
            var from = new Option<int>("--from");
            var to = new Option<int>("--to");
            var range = new Command("range") { from, to };
            range.Validate(check => {
                if (check.ParseResult.GetValue(from) > check.ParseResult.GetValue(to)) { check.AddError("--from must not be after --to."); }
                if (!check.ParseResult.IsGiven(to)) { check.AddError("Give --to."); }
            });
            var app = new CommandApp("tool") { range };

            Assert.Equal(new[] { "--from must not be after --to.", "Give --to." }, app.Parse("range --from 3").Errors.Select(e => e.Message));
            Assert.Empty(app.Parse("range --from 1 --to 2").Errors);
            Assert.Single(app.Parse("range --from x").Errors); // Checks wait for values that converted.
        }

        [Fact]
        public void HelpWinsOverProblemsAndFindsTheCommand() {
            var tool = new Tool();

            ParseResult flag = tool.App.Parse("scan --depth nope --help");
            ParseResult word = tool.App.Parse("help zone export");
            ParseResult windows = tool.App.Parse("scan /?");

            Assert.True(flag.HelpRequested);
            Assert.Same(tool.Scan, flag.Command);
            Assert.True(word.HelpRequested);
            Assert.Same(tool.Export, word.Command);
            Assert.True(windows.HelpRequested);
        }

        [Fact]
        public void ModelRejectsDefinitionsThatCouldNotParse() {
            var command = new Command("c") { new ListArgument<string>("files") };

            Assert.Throws<ArgumentException>(() => command.Add(new Argument<string>("after")));
            Assert.Throws<ArgumentException>(() => command.Add(new Option<int>("--help")));
            command.Add(new Option<int>("--n", "-n"));
            Assert.Throws<ArgumentException>(() => command.Add(new Option<string>("--other", "-n")));
            var app = new CommandApp("t") { command, new Command("d").Alias("x") };
            Assert.Throws<ArgumentException>(() => app.Add(new Command("x")));
            var custom = new Command("e") { new Option<System.Text.StringBuilder>("--builder") };
            Assert.Throws<NotSupportedException>(() => new CommandApp("u") { custom }.Parse("e --builder x"));
        }
    }
}
