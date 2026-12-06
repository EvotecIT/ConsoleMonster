using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Commands;
using ConsoleMonster.Output;
using Xunit;

namespace ConsoleMonster.Extensions.Tests.Commands {
    public sealed class CommandShorthandTests {
        [Fact]
        public void AnOptionWithAnImplicitValueMayLeaveTheValueOut() {
            var log = new Option<string>("--log") { DefaultValue = "off", ImplicitValue = "debug" }.AcceptOnly("off", "debug", "warn");
            var level = new Option<int>("--level") { ImplicitValue = 1 };
            var color = new Option<string>("--color") { ImplicitValue = "always" };
            var target = new Argument<string>("target") { Optional = true };
            var app = new CommandApp("tool") { log, level, color, target };

            Assert.Equal("off", app.Parse("").GetValue(log));
            Assert.Equal("debug", app.Parse("--log").GetValue(log));
            Assert.Equal("warn", app.Parse("--log warn").GetValue(log));
            Assert.Equal("warn", app.Parse("--log=warn").GetValue(log));

            // The next word is taken only when the option accepts it; otherwise it stays an argument.
            ParseResult numbered = app.Parse("--level 3");
            Assert.Equal(3, numbered.GetValue(level));
            ParseResult positional = app.Parse("--level server1");
            Assert.Empty(positional.Errors);
            Assert.Equal((1, "server1"), (positional.GetValue(level), positional.GetValue(target)));

            // Free text is ambiguous, so a string without listed values takes only the attached form.
            ParseResult text = app.Parse("--color auto");
            Assert.Equal(("always", "auto"), (text.GetValue(color), text.GetValue(target)));
            Assert.Equal("auto", app.Parse("--color=auto").GetValue(color));

            Assert.Contains(CommandHelp.CreateTopic(app).Parameters, parameter => parameter.Syntax == "--level [<number>]");
            Assert.Throws<InvalidOperationException>(() => new Option<string[]>("--tag") { ImplicitValue = new[] { "a" } });
            Assert.Throws<InvalidOperationException>(() => new Option<bool>("--color") { ImplicitValue = false });
        }

        [Fact]
        public void CompletionAfterAnOptionalValueOffersItsValuesAndTheArguments() {
            var log = new Option<string>("--log") { ImplicitValue = "debug" }.AcceptOnly("debug", "warn");
            var color = new Option<string>("--color") { ImplicitValue = "always" };
            var target = new Argument<string>("target") { Optional = true, Completions = _ => new[] { new CompletionItem("alpha") } };
            var app = new CommandApp("tool") { log, color, target };

            Assert.Equal(new[] { "warn" }, app.Complete(new[] { "--log", "w" }).Select(item => item.Label));
            Assert.Equal(new[] { "alpha" }, app.Complete(new[] { "--color", "a" }).Select(item => item.Label));
            Assert.Equal(new[] { "debug", "warn", "alpha" }, app.Complete(new[] { "--log", "" }).Select(item => item.Label));

            // A number would be the level's value, so a numeric argument is not offered after a bare --level.
            var level = new Option<int>("--level") { ImplicitValue = 1 };
            var name = new Argument<string>("name") { Completions = _ => new[] { new CompletionItem("42"), new CompletionItem("server1") } };
            var leveled = new CommandApp("tool") { level, name };
            Assert.Equal(new[] { "server1" }, leveled.Complete(new[] { "--level", "" }).Select(item => item.Label));

            // Whether the option takes a word follows the application's case rule.
            var mode = new Option<string>("--mode") { ImplicitValue = "warn" }.AcceptOnly("warn");
            var word = new Argument<string>("word") { Completions = _ => new[] { new CompletionItem("WARN") } };
            var cased = new CommandApp("tool") { mode, word };
            Assert.Equal(new[] { "warn", "WARN" }, cased.Complete(new[] { "--mode", "w" }).Select(item => item.Label));
            cased.IgnoreCase = true;
            Assert.Equal(new[] { "warn" }, cased.Complete(new[] { "--mode", "w" }).Select(item => item.Label));
        }

        private enum Format { Text, DryRun }

        [Fact]
        public void AnEnumerationWithAnImplicitValueTakesEverySpellingItConverts() {
            var format = new Option<Format>("--format") { ImplicitValue = Format.Text };
            var app = new CommandApp("tool") { format };

            Assert.Equal(Format.DryRun, app.Parse("--format DryRun").GetValue(format));
            Assert.Equal(Format.DryRun, app.Parse("--format 1").GetValue(format));
            Assert.Equal(Format.Text, app.Parse("--format").GetValue(format));
        }

        [Fact]
        public void OneLetterSwitchesCanBeWrittenTogether() {
            var extract = new Option<bool>("--extract", "-x");
            var verbose = new Option<bool>("--verbose", "-v");
            var file = new Option<string>("--file", "-f");
            var number = new Argument<int>("number") { Optional = true };
            var app = new CommandApp("tool") { extract, verbose, file, number };

            ParseResult bundled = app.Parse("-xvf archive.tar");
            Assert.Empty(bundled.Errors);
            Assert.Equal((true, true, "archive.tar"), (bundled.GetValue(extract), bundled.GetValue(verbose), bundled.GetValue(file)));

            // The rest of the word after an option that takes a value is that value.
            ParseResult attached = app.Parse("-vfarchive.tar");
            Assert.Equal((true, false, "archive.tar"), (attached.GetValue(verbose), attached.GetValue(extract), attached.GetValue(file)));

            Assert.Equal("Unknown option '-xq'. Did you mean '-x'?", Assert.Single(app.Parse("-xq").Errors).Message);
            Assert.Equal(-12, app.Parse("-12").GetValue(number));

            // Separators belong to the value after the option that takes it.
            Assert.Equal((true, "https://example.test"), (app.Parse("-vfhttps://example.test").GetValue(verbose), app.Parse("-vfhttps://example.test").GetValue(file)));

            // A bundle is options, never the value of the option before it.
            ParseResult missing = app.Parse("--file -xv");
            Assert.Equal("--file needs a value.", Assert.Single(missing.Errors).Message);
            Assert.True(missing.GetValue(extract) && missing.GetValue(verbose));

            // As with "-x -v false", the last switch takes a following true or false.
            ParseResult literal = app.Parse("-xv false");
            Assert.Empty(literal.Errors);
            Assert.Equal((true, false), (literal.GetValue(extract), literal.GetValue(verbose)));
        }

        [Fact]
        public async Task ParseErrorsFollowTheLanguageOfTheErrorOutput() {
            var level = new Option<int>("--level");
            var app = new CommandApp("tool") { level };
            app.SetAction(_ => ExitCode.Success);
            var error = new StringWriter();
            app.Output = new WriterTarget(new StringWriter(), 100);
            app.ErrorOutput = new WriterTarget(error, 100, GlyphTier.Basic, culture: new CultureInfo("pl-PL"));
            app.HandleCancelKey = false;

            Assert.Equal(new[] { "Nieznana opcja '--levle'. Czy chodziło o '--level'?" }, app.Parse("--levle").Errors.Select(e => e.Message));
            Assert.Equal("Nieprawidłowa wartość dla --level: 'abc' nie jest liczbą całkowitą.", Assert.Single(app.Parse("--level abc").Errors).Message);

            Assert.Equal(ExitCode.Usage, await app.RunAsync(new[] { "--level" }));
            Assert.Contains("--level wymaga wartości.", error.ToString());
            Assert.Contains("Uruchom 'tool --help', aby zobaczyć opcje.", error.ToString());
        }
    }
}
