using System;
using System.IO;
using System.Linq;
using ConsoleMonster.Commands;
using ConsoleMonster.Help;
using Xunit;

namespace ConsoleMonster.Extensions.Tests.Commands {
    public sealed class CommandEdgeCaseTests {
        private enum Small : byte { One = 1 }

        [Fact]
        public void ANumberOutsideTheEnumerationIsAUsageError() {
            var level = new Option<Small>("--level");
            var app = new CommandApp("tool") { level };

            Assert.Equal("Invalid value for --level: '256' is not one of: one.", Assert.Single(app.Parse("--level 256").Errors).Message);
        }

        [Fact]
        public void AnEmptyAttachedValueIsStillAnOption() {
            var label = new Option<string>("--label");
            var tag = new Option<string>("--tag");
            var app = new CommandApp("tool") { label, tag };

            Assert.Equal("--label needs a value.", Assert.Single(app.Parse("--label --tag=").Errors).Message);
            ParseResult valid = app.Parse("--label x --tag=");
            Assert.Empty(valid.Errors);
            Assert.Equal(("x", string.Empty), (valid.GetValue(label), valid.GetValue(tag)));
        }

        [Fact]
        public void HelpStopsAListThatTakesFollowingValues() {
            var tags = new ListOption<string>("--tag") { TakesFollowingValues = true };
            var app = new CommandApp("tool") { tags };
            app.SetAction(_ => ExitCode.Success);

            ParseResult result = app.Parse("--tag a /?");

            Assert.True(result.HelpRequested);
            Assert.Equal(new[] { "a" }, result.GetValue(tags));
        }

        [Fact]
        public void ForwardedTokensKeepTheirOrder() {
            var run = new Command("run") { AllowUnmatchedTokens = true };
            var app = new CommandApp("tool") { run };

            Assert.Equal(new[] { "in", "--output", "out", "--level", "2" }, app.Parse("run in --output out --level 2").UnmatchedTokens);
        }

        [Fact]
        public void ADoubleDashInAResponseFileKeepsLaterAtTokensLiteral() {
            string file = Path.Combine(Path.GetTempPath(), "cmon-args-" + Guid.NewGuid().ToString("N") + ".rsp");
            File.WriteAllText(file, "--\n");
            try {
                var name = new Argument<string>("name");
                var app = new CommandApp("tool") { name };

                ParseResult result = app.Parse(new[] { "@" + file, "@literal" });

                Assert.Empty(result.Errors);
                Assert.Equal("@literal", result.GetValue(name));
            } finally {
                File.Delete(file);
            }
        }

        [Fact]
        public void ACommandCannotBeAddedBelowItself() {
            var a = new Command("a");
            var b = new Command("b");
            a.Add(b);

            Assert.Throws<ArgumentException>(() => b.Add(a));
            Assert.Throws<ArgumentException>(() => a.Add(a));
        }

        [Fact]
        public void ASensitiveSuppliedValueIsNotRepeatedInTheError() {
            var password = new Option<string>("--password") { Sensitive = true };
            var app = new CommandApp("tool") { password };
            app.ValueSource = (_, option) => option == password ? throw new FormatException("'hunter2' is too short.") : null;

            Assert.Equal("The value supplied for --password is not valid.", Assert.Single(app.Parse(Array.Empty<string>()).Errors).Message);
        }

        [Fact]
        public void ACommandOptionHidesAnInheritedOneOfTheSameName() {
            var shared = new Option<string>("--format") { Recursive = true, Required = true };
            var own = new Option<string>("--format");
            var child = new Command("child") { own };
            var app = new CommandApp("tool") { shared, child };

            ParseResult result = app.Parse("child --format json");

            Assert.Empty(result.Errors);
            Assert.Equal("json", result.GetValue(own));
            Assert.DoesNotContain(shared, child.AvailableOptions);
        }

        [Fact]
        public void AcceptedValuesApplyToAnArrayReadByAParser() {
            var environment = new Option<string[]>("--env") { Parser = text => new[] { text } }.AcceptOnly("prod");
            var app = new CommandApp("tool") { environment };

            Assert.Equal("Invalid value for --env: 'staging' is not one of: prod.", Assert.Single(app.Parse("--env staging").Errors).Message);
            Assert.Equal(new[] { "prod" }, app.Parse("--env prod").GetValue(environment));
        }

        [Fact]
        public void ADefaultIsComputedOncePerLine() {
            int calls = 0;
            var limit = new Option<int>("--limit") { DefaultValueFactory = () => ++calls * 5 };
            var app = new CommandApp("tool") { limit };
            app.Validate(check => { if (check.ParseResult.GetValue(limit) > 5) { check.AddError("Too high."); } });

            ParseResult result = app.Parse(Array.Empty<string>());

            Assert.Empty(result.Errors);
            Assert.Equal((5, (object?)5, false), (result.GetValue(limit), result.GetValueObject(limit), result.IsGiven(limit)));
        }

        [Fact]
        public void TheBuiltInVersionIsNotTakenAsAValue() {
            var name = new Option<string>("--name");
            var app = new CommandApp("tool") { name };
            app.Version = "1.0.0";

            Assert.True(app.Parse("--name --version").VersionRequested);
        }

        [Fact]
        public void HelpFollowsIgnoreCase() {
            var app = new CommandApp("tool") { IgnoreCase = true };

            Assert.True(app.Parse("--HELP").HelpRequested);
            Assert.True(app.Parse("-H").HelpRequested);
        }

        [Fact]
        public void AValueSourceAndTheActionSeeTheSameDefault() {
            var run = new Option<string>("--run") { DefaultValueFactory = () => Guid.NewGuid().ToString("N") };
            var log = new Option<string>("--log");
            var app = new CommandApp("tool") { run, log };
            app.ValueSource = (early, option) => option == log ? new[] { early.GetValue(run) + ".log" } : null;

            ParseResult result = app.Parse(Array.Empty<string>());

            Assert.Equal(result.GetValue(run) + ".log", result.GetValue(log));
        }

        [Fact]
        public void CompletionOffersValuesAfterTheOptionTerminator() {
            var name = new Argument<string>("name").AcceptOnly("--literal");
            var live = new Option<bool>("--live");
            var app = new CommandApp("tool") { name, live };

            Assert.Equal(new[] { "--literal" }, app.Complete(new[] { "--", "--l" }).Select(item => item.Label));
        }

        [Fact]
        public void CompletionContinuesAListThatTakesFollowingValues() {
            var tags = new ListOption<string>("--tag") { TakesFollowingValues = true }.AcceptOnly("alpha", "beta");
            var other = new Option<bool>("--other");
            var app = new CommandApp("tool") { tags, other };

            Assert.Equal(new[] { "beta" }, app.Complete(new[] { "--tag", "alpha", "b" }).Select(item => item.Label));
            Assert.Equal(new[] { "--other" }, app.Complete(new[] { "--tag", "alpha", "--o" }).Select(item => item.Label));
        }

        [Fact]
        public void HelpListsAcceptedValuesWhenTheOptionNamesItsValue() {
            var mode = new Option<string>("--mode") { ValueName = "kind", Description = "How to run." }.AcceptOnly("fast", "safe");
            var app = new CommandApp("tool") { mode };

            HelpParameter parameter = CommandHelp.CreateTopic(app).Parameters.Single(p => p.Name == "-mode");

            Assert.Equal("How to run. Values: fast, safe.", parameter.Description);
        }

        [Fact]
        public void AStringLineKeepsBackslashEscapesTheWayAShellDoes() {
            var name = new Option<string>("--name");
            var app = new CommandApp("tool") { name };

            Assert.Equal("hello world", app.Parse(@"--name hello\ world").GetValue(name));
            Assert.Equal("say \"hi\"", app.Parse(@"--name ""say \""hi\""""").GetValue(name));
            Assert.Equal(@"a\b", app.Parse(@"--name 'a\b'").GetValue(name));
        }

        [Fact]
        public void CompletionKeepsNegativeNumbersInAList() {
            var steps = new ListOption<string>("--step") { TakesFollowingValues = true }.AcceptOnly("-1", "-2");
            var app = new CommandApp("tool") { steps };

            Assert.Equal(new[] { "-2" }, app.Complete(new[] { "--step", "-1", "-2" }).Select(item => item.Label));
        }

        [Fact]
        public void CompletionOffersNoSubcommandsAfterTheOptionTerminator() {
            var app = new CommandApp("tool") { new Command("scan") };

            Assert.Empty(app.Complete(new[] { "--", "sc" }));
        }
    }
}
