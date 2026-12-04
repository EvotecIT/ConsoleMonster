using System;
using System.IO;
using System.Linq;
using ConsoleMonster.Commands;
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
    }
}
