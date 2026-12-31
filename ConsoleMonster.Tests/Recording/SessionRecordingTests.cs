using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using ConsoleMonster.Export;
using ConsoleMonster.Sessions;
using ConsoleMonster.Serialization;
using System.Collections.Generic;
using Xunit;
using ConsoleMonster.Tests.Rendering;

namespace ConsoleMonster.Tests.Sessions {
    public sealed class SessionRecordingTests : IDisposable {
        private readonly string _folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ConsoleMonster-recording-" + Guid.NewGuid().ToString("N"));
        public SessionRecordingTests() { Directory.CreateDirectory(_folder); }
        private SessionRecordingOptions Options(string name = "session") => new SessionRecordingOptions { RecordingPath = System.IO.Path.Combine(_folder, name + ".cast"), Width = 30, Height = 6, InProcess = true };

        // The recording without its first line, which names the computer: that name can contain any short text.
        private static string Events(SessionRecordingOptions options) {
            string cast = File.ReadAllText(options.RecordingPath!);
            return cast.Substring(cast.IndexOf('\n') + 1);
        }

        [Fact]
        public void Redaction_CustomLabelPreservesContextAndStyles() {
            SessionRecordingOptions options = Options("label");
            options.Width = 60;
            options.RedactionText = "•••••••";
            options.Redact.Add("synthetic-value");
            using (SessionRecorder recorder = SessionRecorder.Start(options)) {
                recorder.CaptureOutput("\u001b[90mACCOUNT=synthetic-");
                Thread.Sleep(30);
                recorder.CapturePowerShellOutput("value (redacted)\u001b[0m\r\n");
                recorder.AddMarker("Report");
            }
            SessionRecording recording = SessionRecording.Read(options.RecordingPath!);
            Assert.DoesNotContain("synthetic-", File.ReadAllText(options.RecordingPath!));
            Assert.Contains("ACCOUNT=••••••• (redacted)", recording.Render(OutputFormat.Text).ToText());
            Assert.Equal(ConsoleMonster.Styling.Color.FromAnsi16(8), recording.FinalFrame()[0, 0].Style.Color);
            Assert.Contains("Report", recording.ToPlayerData());
        }

        [Theory]
        [InlineData("")]
        [InlineData("\u001b[31m")]
        [InlineData("mask\r\n")]
        public void Redaction_RejectsEmptyOrControlBearingLabels(string label) {
            SessionRecordingOptions options = Options("invalid-label"); options.RedactionText = label;
            Assert.Throws<ArgumentException>(() => SessionRecorder.Start(options));
            Assert.False(File.Exists(options.RecordingPath!));
        }

        [Fact]
        public void Writer_AutoNamesUseTheConfiguredFolderAndDescribeTheRecording() {
            SessionRecordingOptions options = Options();
            options.RecordingPath = null;
            options.Folder = System.IO.Path.Combine(_folder, "automatic");
            options.Title = "Automatic recording";
            options.Redact.Add("\\A" + System.Text.RegularExpressions.Regex.Escape(Environment.MachineName) + "\\z");
            long earliest = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string first, second;
            using (SessionRecorder recorder = SessionRecorder.Start(options)) { first = recorder.Path; recorder.CapturePowerShellOutput("first\n"); }
            using (SessionRecorder recorder = SessionRecorder.Start(options)) { second = recorder.Path; recorder.CapturePowerShellOutput("second\n"); }
            long latest = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            Assert.NotEqual(first, second);
            Assert.Equal(options.Folder, System.IO.Path.GetDirectoryName(first));
            Assert.Equal(options.Folder, System.IO.Path.GetDirectoryName(second));
            Assert.Equal(".cast", System.IO.Path.GetExtension(first));
            Assert.Contains("first", SessionRecording.Read(first).Render(OutputFormat.Text).ToText());
            Assert.Contains("second", SessionRecording.Read(second).Render(OutputFormat.Text).ToText());
            var header = (Dictionary<string, object?>)MiniJson.Read(File.ReadAllLines(first)[0])!;
            Assert.InRange(long.Parse((string)header["timestamp"]!), earliest, latest);
            Assert.Equal("Automatic recording", header["title"]);
            var metadata = (Dictionary<string, object?>)header["consolemonster"]!;
            Assert.True((bool)metadata["recording"]!);
            Assert.Equal("in-process output only", metadata["mode"]);
            Assert.Equal("[REDACTED]", metadata["host"]);
        }

        [Fact]
        public void Writer_RedactsAcrossReadsAndProtectsChapterMetadata() {
            SessionRecordingOptions options = Options();
            options.Redact.Add("private-project");
            options.Title = "token=title-secret";
            using (SessionRecorder recorder = SessionRecorder.Start(options)) {
                recorder.CapturePowerShellOutput("Bearer syn");
                recorder.CapturePowerShellOutput("thetic-token\r\napi_key=sample-key\r\nprivate-");
                recorder.CapturePowerShellOutput("project\r\n");
                recorder.AddMarker("Deploy private-project password=chapter-secret");
                recorder.CapturePowerShellOutput("sk-abcdefgh12345678\r\n");
                recorder.CapturePowerShellOutput("password=colour-\u001b[31msplit-secret\u001b[0m\r\n");
                recorder.CapturePowerShellOutput("Server=localhost;Password='quoted secret value';Database=sample\r\n");
                recorder.CapturePowerShellOutput("Server=localhost;Password=unquoted secret value;Database=sample\r\n");
            }
            string cast = File.ReadAllText(options.RecordingPath!), metadata = File.ReadAllText(options.RecordingPath + ".json");
            foreach (string secret in new[] { "synthetic-token", "sample-key", "private-project", "chapter-secret", "title-secret", "sk-abcdefgh12345678", "colour-", "split-secret", "quoted secret value", "unquoted secret value" }) {
                Assert.DoesNotContain(secret, cast); Assert.DoesNotContain(secret, metadata);
            }
            Assert.Contains("[REDACTED]", cast);
            Assert.Contains("in-process output only", cast);
            Assert.Contains("Deploy [REDACTED] [REDACTED]", SessionRecording.Read(options.RecordingPath!).ToPlayerData());
        }

        public static IEnumerable<object[]> CredentialForms() {
            // The text, the secret inside it, and what must stay readable.
            yield return new object[] { "{\"password\": \"x1y2z3\", \"user\": \"app\"}", "x1y2z3", "\"user\": \"app\"}" };
            yield return new object[] { "{\"client_secret\":\"x1\\\"y2z3\", \"port\": 1}", "y2z3", "\"port\": 1}" };
            yield return new object[] { "{'password': ['a;b', 'x1y2z3'], 'user': 'app'}", "x1y2z3", "'user': 'app'}" };
            yield return new object[] { "{\"passwords\":[\"a]b\",\"x1y2z3\"],\"port\":1}", "x1y2z3", ",\"port\":1}" };
            yield return new object[] { "{\"api_keys\": [[\"a\"], [[1], [\"x1y2z3\"]]], \"port\": 1}", "x1y2z3", ", \"port\": 1}" };
            yield return new object[] { "{\"secrets\": [[[[\"a\"]]], \"x1y2z3\"], \"port\": 1}", "x1y2z3", "{\"" };
            yield return new object[] { "{\"tokens\": [\"a\", \"x1y2z3", "x1y2z3", "{\"" };
            yield return new object[] { "\"{\\\"passwords\\\":[\\\"a\\\",\\\"x1y2z3\\\"]}\"", "x1y2z3", "" };
            yield return new object[] { "{\"passwords\": [[], \"x1y2z3\"], \"port\": 1}", "x1y2z3", ", \"port\": 1}" };
            yield return new object[] { "{\"passwords\": [" + new string(' ', 300) + "\"x1y2z3\"], \"port\": 1}", "x1y2z3", ", \"port\": 1}" };
            yield return new object[] { "DB_PASSWORD=x1y2z3", "x1y2z3", "DB_" };
            yield return new object[] { "SMTP_PASS=x1y2z3", "x1y2z3", "SMTP" };
            yield return new object[] { "GITHUB_TOKEN=x1y2z3", "x1y2z3", "GITHUB_" };
            yield return new object[] { "AWS_SECRET_ACCESS_KEY=x1y2z3", "x1y2z3", "AWS_" };
            yield return new object[] { "clone https://user:x1y2z3@host.example/repo", "x1y2z3", "@host.example/repo" };
            yield return new object[] { "get https://host.example/r?access_token=ab;x1y2z3", "x1y2z3", "https://host.example/r?" };
            yield return new object[] { "get https://host.example/r?access_token=;x1y2z3", "x1y2z3", "https://host.example/r?access_token=[REDACTED]" };
            yield return new object[] { "redis://:x1y2z3@cache.example", "x1y2z3", "@cache.example" };
            yield return new object[] { "Authorization: Basic dXNlcjpwYXNz", "dXNlcjpwYXNz", "" };
            yield return new object[] { "tool --password x1y2z3 --verbose", "x1y2z3", "tool --password [REDACTED] --verbose" };
            yield return new object[] { "tool -ClientSecret 'x1 y2z3' -Force", "y2z3", " -Force" };
            yield return new object[] { "tool --password \"abc\\\"x1y2z3\" --verbose", "x1y2z3", "tool --password [REDACTED]" };
            yield return new object[] { "tool --password 'abc''x1y2z3' --verbose", "x1y2z3", "[REDACTED] --verbose" };
            yield return new object[] { "glpat-synthetic", "glpat-synthetic", "" };
            yield return new object[] { "xoxb-synthetic", "xoxb-synthetic", "" };
        }

        [Theory]
        [MemberData(nameof(CredentialForms))]
        public void Writer_RedactsCommonCredentialFormsAlsoWhenReadOneCharacterAtATime(string text, string secret, string kept) {
            foreach (int size in new[] { text.Length, 1 }) {
                SessionRecordingOptions options = Options("forms-" + size);
                options.Width = 80;
                using (SessionRecorder recorder = SessionRecorder.Start(options)) {
                    for (int i = 0; i < text.Length; i += size) { recorder.CapturePowerShellOutput(text.Substring(i, size)); }
                    recorder.CapturePowerShellOutput("\r\nnext line\r\n");
                }
                string shown = ConsoleExporter.ToText(SessionRecording.Read(options.RecordingPath!).FinalFrame());
                Assert.DoesNotContain(secret, shown);
                Assert.Contains("[REDACTED]", shown);
                Assert.Contains(kept, shown);
                Assert.Contains("next line", shown);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("\u001b[0m")]
        public void Writer_KeepsTheNameOfASecretListOverALongRunOfSpaces(string style) {
            SessionRecordingOptions options = Options("list-spaces");
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append("\"passwords\":" + style + new string(' ', 70000) + "\n[\n\"q1\"\n]\n\"after\"\n");
            }
            string cast = Events(options);
            Assert.DoesNotContain("q1", cast);
            Assert.Contains("after", cast);
        }

        // A line that is too long is left out, with whatever lists it opens or closes. What reads as an item after it is masked
        // until a line that does not.
        [Theory]
        [InlineData("{\"passwords\": [\n[\"", "\"]\n]}\nReady\n\"after\"\n")]
        [InlineData("{\"passwords\": [\n[\"", "]\"\n],\n\"q1\"\n]}\nReady\n\"after\"\n")]
        [InlineData("{\"password\": \"", "\", \"passwords\": [\n\"q1\"\n]}\nReady\n\"after\"\n")]
        [InlineData("\"passwords\": [\n\"", "\\\u001b[0m\"]\",\n\"q1\"\n]\nReady\n\"after\"\n")]
        [InlineData("\"password\": \"", "\", \"tokens\": [[ {spaces}\n\"q1\"],\n\"q1\"\n]}\nReady\n\"after\"\n")]
        [InlineData("\"password\": \"", "\", \"tokens\": [ \u001bP\"{spaces}\u001b\\\"]\",\n\"q1\"\n]}\nReady\n\"after\"\n")]
        [InlineData("\"passwords\": [\n\u001b]0;\u001bZ\"a\a", "]\",\n\"q1\"\n]\nReady\n\"after\"\n")]
        [InlineData("\"password\": \"", "\", \u001b]0;\u001bZ\"tokens\": [\a\n\"q1\"\n]\nReady\n\"after\"\n")]
        public void Writer_AfterAnOversizedLine_MasksWhatReadsAsAnItem(string before, string after) {
            SessionRecordingOptions options = Options("list-oversized");
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(before + new string('x', 1048576) + after.Replace("{spaces}", new string(' ', 9000)));
            }
            string cast = Events(options);
            Assert.DoesNotContain("q1", cast);
            Assert.DoesNotContain(new string('x', 100), cast);
            Assert.Contains("Ready", cast);
            Assert.Contains("after", cast);
        }

        [Theory]
        [InlineData("-1")]
        [InlineData("true")]
        public void Writer_AnItemThatArrivesInParts_KeepsTheList(string item) {
            SessionRecordingOptions options = Options("list-parts");
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append("\"passwords\": [\n" + new string(' ', 65535) + item + ",\n\"q1\"\n]\nReady\n");
            }
            string cast = Events(options);
            Assert.DoesNotContain("q1", cast);
            Assert.Contains("Ready", cast);
        }

        [Fact]
        public void Writer_ALongLineThatIsNoListItem_IsRecorded() {
            SessionRecordingOptions options = Options("list-ended");
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append("\"passwords\": [\nBuild log " + new string('x', 1048576) + "\nReady\n");
            }
            string cast = File.ReadAllText(options.RecordingPath!);
            Assert.Contains("Build log xxx", cast);
            Assert.Contains("Ready", cast);
            Assert.DoesNotContain("REDACTED", cast);
        }

        // The rule for a list has no answer for its first line here; the items after it are still a secret list's.
        [Fact]
        public void Writer_FollowsASecretListAfterAPatternTimesOut() {
            SessionRecordingOptions options = Options("list-timeout");
            options.Redact.Add("(x+x+)+y");
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append("\"passwords\": [ " + new string('x', 60) + "\n\"q1\"\n]\n\"after\"\n");
            }
            string cast = Events(options);
            Assert.Contains("pattern timeout", cast);
            Assert.DoesNotContain("q1", cast);
            Assert.Contains("after", cast);
        }

        [Theory]
        [InlineData("{\n  \"passwords\": [\n    \"q]q\",\n    \"q\"\n  ],\n  \"user\": \"app\"\n}\n", "{\n  \"passwords\": [\n    [REDACTED],\n    [REDACTED]\n  ],\n  \"user\": \"app\"\n}\n")]
        [InlineData("\"\u001b[36msecrets\u001b[0m\": [\n\u001b[32m\"q\"\u001b[0m\n]\n\"a\"\n", "\"\u001b[36msecrets\u001b[0m\": [\n\u001b[32m[REDACTED]\u001b[0m\n]\n\"a\"\n")]
        [InlineData("\"api_keys\": [\n[\n\"q\"\n],\n\"q\"], \"a\": 1\n\"b\"\n", "\"api_keys\": [\n[\n[REDACTED]\n],\n[REDACTED]], \"a\": 1\n\"b\"\n")]
        [InlineData("\"passwords\":\n\n  [\n    \"q\"\n  ],\n\"a\"\n", "\"passwords\":\n\n  [\n    [REDACTED]\n  ],\n\"a\"\n")]
        [InlineData("\"passwords\":\n[[\"q\"], \"q\"]\n\"a\"\n", "\"passwords\":\n[[REDACTED]]\n\"a\"\n")]
        [InlineData("\"passwords\":\n\"a\"\n[\"b\"]\n", "\"passwords\":\n\"a\"\n[\"b\"]\n")]
        [InlineData("\\\"tokens\\\": [\\\"q\\\", \\\"q\\\\\\\"]\\\"]\n\"a\"\n", "\\\"[REDACTED]\n\"a\"\n")]
        [InlineData("\"tokens\": [[1], 2], \"names\": [\"a\"]\n\"b\"\n", "\"tokens\": [[1], 2], \"names\": [\"a\"]\n\"b\"\n")]
        [InlineData("\"tokens\": [\n15496,\n995\n]\n", "\"tokens\": [\n15496,\n995\n]\n")]
        [InlineData("Reading secrets: [\nPS C:\\> \"a\"\n\"b\"\n", "Reading secrets: [\nPS C:\\> \"a\"\n\"b\"\n")]
        public void Writer_MasksASecretListOverSeveralLines(string text, string expected) {
            foreach (string lineEnd in new[] { "\n", "\r\n" }) {
                foreach (int size in new[] { text.Length * 2, 1 }) {
                    string source = text.Replace("\n", lineEnd);
                    SessionRecordingOptions options = Options("list-" + size + "-" + lineEnd.Length);
                    using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                        for (int i = 0; i < source.Length; i += size) { writer.Append(source.Substring(i, Math.Min(size, source.Length - i))); }
                    }
                    string output = string.Concat(File.ReadAllLines(options.RecordingPath!).Skip(1).Select(line => (List<object?>)ConsoleMonster.Serialization.MiniJson.Read(line)!)
                        .Where(e => (string)e[1]! == "o").Select(e => (string)e[2]!));
                    Assert.Equal(expected.Replace("\n", lineEnd), output);
                }
            }
        }

        [Theory]
        [InlineData("qq")]
        [InlineData("\"q q\"")]
        [InlineData("'q''q q'qq")]
        [InlineData("\"q\"\"q q\"")]
        [InlineData("\"C:\\q\\q q\"")]
        [InlineData("[qqqqqqqqq]")]
        [InlineData("<q1>")]
        [InlineData("-qq")]
        [InlineData("q$q;q")]
        public void Redaction_PlainOptionValueLeavesTheRestOfTheLine(string value) {
            RecordingRedactor redactor = new RecordingRedactor(Array.Empty<string>());
            Assert.Equal("tool --password [REDACTED] --verbose", redactor.Apply("tool --password " + value + " --verbose"));
            Assert.Equal("tool \"--password\" [REDACTED] --verbose", redactor.Apply("tool \"--password\" " + value + " --verbose"));
        }

        /// <summary>Arguments in PowerShell, POSIX shells and cmd, alone and in pairs. Every q belongs to the secret.</summary>
        private static IEnumerable<string> OptionValues() {
            string[] pieces = {
                "qq", "\"q q\"", "'q q'", "[q", "<q", "C:\\q\\", "\"C:\\q\\\"", "q` q", "q\\ q", "q`\"q", "\"q\\\"q q\"", "\"q`\"q q\"", "'q'\\''q q'",
                "$'q\\'q q'", "\u201cq q\u201d", "q, 'q q'", "`printf \"q q\" q`", "$(printf \"q q\")", "\"$(printf \"q q\")\"", "${q:-\"q q\"}",
                "(ConvertTo-SecureString 'q)q q' -Force)", "$(printf '%s' $(printf '%s' $(printf '%s' 'q')) 'q q')",
                "\"$(X (Y \"q)\" $(Z 'q q')) 'q q')\"", "{ q 'q q' }", "\"q\\\" --token q q\"",
            };
            yield return "--token q";
            foreach (string first in pieces) {
                yield return first;
                foreach (string second in pieces) { yield return first + second; }
            }
        }

        private static IEnumerable<string> OptionLines(params string[] options) {
            foreach (string value in OptionValues()) {
                foreach (string option in options) { yield return "tool " + option + value + " --verbose"; }
            }
        }

        // A PowerShell variable takes any expression; in a shell assignment the value is one word.
        private static IEnumerable<string> AssignmentLines(string[] variables, string[] names) {
            string[] expressions = {
                "ConvertTo-SecureString 'q q' -AsPlainText -Force", "\"q\" + \"q q\"", "'q {0}' -f 'q q'", "if ($q) { \"q q\" } else { \"q\" }",
                "\"q q\".Trim(\"q q\")", "[X]::Y('q q', \"q`\")",
            };
            foreach (string value in expressions.Concat(OptionValues())) {
                foreach (string variable in variables) { yield return variable + value; }
            }
            string[] pieces = {
                "qq", "\"q q\"", "'q q'", "\"q\"q", "'q'\\''q q'", "$'q\\'q q'", "q\\ q", "q\"q q\"", "q'q q'", "\"q\\\"q q\"", "q\\;q", "q\\\"q", "q\" q\"",
                "$(printf \"q q\")", "\"$(printf \"q q\")\"", "$(printf '%s' $(printf '%s' $(printf 'q')) 'q q')", "`printf \"q q\" q`", "${q:-\"q q\"}",
            };
            foreach (string value in pieces.Concat(pieces.SelectMany(first => pieces.Select(second => first + second)))) {
                foreach (string name in names) { yield return name + value; }
            }
        }

        [Fact]
        public void Redaction_NoPartOfASecretValueIsReadable() {
            RecordingRedactor redactor = new RecordingRedactor(Array.Empty<string>());
            IEnumerable<string> lines = OptionLines("--password ", "-ClientSecret:", "--password=", "\"--password\" ").Concat(AssignmentLines(
                new[] { "$password = ", "$env:DB_PASSWORD = ", "$env:DB_PASSWORD=", "[string]$token += ", "$h[\"password\"] = " },
                new[] { "DB_PASSWORD=", "export DB_PASSWORD=", "env A=1 GITHUB_TOKEN=" }));
            foreach (string line in lines) {
                string shown = redactor.Apply(line);
                Assert.False(shown.Contains("q") || !shown.Contains("[REDACTED]"), line + " => " + shown);
            }
        }

        [Theory]
        [InlineData("PasswordLastSet : 1/5/2026 \"x y\"", "PasswordLastSet : 1/5/2026 \"x y\"")]
        [InlineData("if ($password -eq \"abc\") { \"x y\" }", "if ($password -eq \"abc\") { \"x y\" }")]
        [InlineData("Server=db;Password=\"abc\";Database=\"x y\"", "Server=db;[REDACTED];Database=\"x y\"")]
        [InlineData("{\"conn\":\"Server=db;Password=abc\",\"port\":1}", "{\"conn\":\"Server=db;[REDACTED]\",\"port\":1}")]
        [InlineData("{\"password\": \"abc\", \"user\": \"x y\"}", "{\"[REDACTED], \"user\": \"x y\"}")]
        [InlineData("DB_PASSWORD=\"a b\" DB_USER=\"x y\"", "DB_[REDACTED] DB_USER=\"x y\"")]
        [InlineData("DB_PASSWORD=${DB_PASSWORD} NAME=\"x y\"", "DB_[REDACTED]\"x y\"")]
        [InlineData("level=info token=\"abc\" msg=\"x y\"", "level=info [REDACTED] msg=\"x y\"")]
        [InlineData("token=\"abc\",user=\"x y\"", "[REDACTED],user=\"x y\"")]
        [InlineData("<user password=\"abc\"/><user name=\"x y\"/>", "<user [REDACTED]/><user name=\"x y\"/>")]
        [InlineData("curl \"https://h/x?token=abc\" -H \"x y\"", "curl \"https://h/x?[REDACTED]\" -H \"x y\"")]
        [InlineData("$password = \"abc\"; Write-Host \"x y\"", "$[REDACTED]; Write-Host \"x y\"")]
        public void Redaction_FieldsAfterASecretStayReadable(string text, string expected) {
            Assert.Equal(expected, new RecordingRedactor(Array.Empty<string>()).Apply(text));
        }

        // A shortened address still opens in full, so its target can hold a secret that the screen never shows.
        [Theory]
        [InlineData("https://example.com/report?access_token=synthetic-value-1234")]
        [InlineData("https://user:synthetic-value-1234@example.com/report")]
        [InlineData("https://example.com/report?access_token=;synthetic-value-1234")]
        [InlineData("https://example.com/report?id=1&access_token=abc;synthetic-value-1234")]
        public void Redaction_SecretInTheTargetOfAShortenedLinkIsMasked(string target) {
            string written = "\u001b]8;;" + target + "\u001b\\https://example.com/r…\u001b]8;;\u001b\\ done";
            string redacted = new RecordingRedactor(Array.Empty<string>()).Apply(written);
            Assert.DoesNotContain("synthetic-value-1234", redacted);
            Assert.EndsWith(" done", redacted);
        }

        [Fact]
        public void Redaction_ValueSplitAcrossWritesIsMaskedAsAWhole() {
            RecordingRedactor redactor = new RecordingRedactor(Array.Empty<string>());
            string[] placeholders = { "tool --password <password>", "tool --password [value]", "tool --password <your password>, or a prompt" };
            foreach (string start in OptionLines("--password ").Concat(placeholders).Concat(AssignmentLines(new[] { "x $password = " }, new[] { "export DB_PASSWORD=" }))) {
                string line = start + new string('.', 70);
                string expected = redactor.Apply(line);
                // The writer commits a prefix at a time and carries the rest over, with one visible character of context.
                for (int cut = 6; cut < line.Length; cut += start.Length > 56 ? 7 : 1) {
                    string text = line.Substring(0, cut), shown = string.Empty;
                    int context = 0, taken = 0;
                    int prefix = redactor.PrefixLength(text);
                    if (prefix > 0) {
                        RedactedOutput first = redactor.ApplyPrefix(text, prefix);
                        shown = first.Text;
                        if (first.SourceLength > 0) {
                            taken = RecordingRedactor.ContextStart(text, first.SourceLength);
                            context = first.SourceLength - taken;
                        }
                    }
                    string rest = line.Substring(taken);
                    shown += redactor.ApplyPrefix(rest, rest.Length, context).Text;
                    Assert.True(expected == shown, line + " cut at " + cut + " => " + shown);
                }
            }
        }

        [Theory]
        [InlineData("PasswordLastSet : 2026-01-05")]
        [InlineData("PasswordPolicy = strict")]
        [InlineData("tokens: 512")]
        [InlineData("{\"tokens\": [15496, 995], \"names\": [\"a\", \"b\"]}")]
        [InlineData("tool --password <password> [--verbose]")]
        [InlineData("tool --password <your password>, or answer the prompt")]
        [InlineData("tool --token [value] --password [<String>]")]
        [InlineData("[[-Password] <securestring>] [-Force]")]
        [InlineData("git log --author someone")]
        [InlineData("https://example.com:8443/docs?mail=a@b")]
        [InlineData("https://example.com:8443?mail=a@b")]
        public void Redaction_TextAboutCredentialsStaysReadable(string text) {
            Assert.Equal(text, new RecordingRedactor(Array.Empty<string>()).Apply(text));
        }

        [Fact]
        public void Writer_IdleLimitIsAPlayerHintAndPreservesSourceGaps() {
            SessionRecordingOptions options = Options(); options.IdleLimit = TimeSpan.FromMilliseconds(10);
            using (SessionRecorder recorder = SessionRecorder.Start(options)) {
                recorder.CapturePowerShellOutput("first\n");
                Thread.Sleep(50);
                recorder.CapturePowerShellOutput("second\n");
            }
            string[] lines = File.ReadAllLines(options.RecordingPath!);
            double last = double.Parse(lines[2].Substring(1, lines[2].IndexOf(',') - 1), System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(last >= 0.05, "Capture keeps the source pause for later export choices.");
            Assert.Contains("\"idle_time_limit\":0.01", lines[0]);
            Assert.Contains("second", ConsoleExporter.ToText(SessionRecording.Read(options.RecordingPath!).FinalFrame()));
        }

        [Fact]
        public void Redaction_PreservesTerminalStyleForFollowingOutput() {
            SessionRecordingOptions options = Options();
            using (SessionRecorder recorder = SessionRecorder.Start(options)) {
                recorder.CapturePowerShellOutput("password=hidden-value\u001b[32m\r\nGreen next line\u001b[0m\r\n");
            }
            var frame = SessionRecording.Read(options.RecordingPath!).FinalFrame();
            Assert.DoesNotContain("hidden-value", File.ReadAllText(options.RecordingPath!));
            Assert.Equal(ConsoleMonster.Styling.Color.FromAnsi16(2), frame[0, 1].Style.Color);
            Assert.Contains("Green next line", ConsoleExporter.ToText(frame));
        }

        [Fact]
        public void Writer_SizeCapKeepsCompleteJsonAndFinalizesSidecar() {
            SessionRecordingOptions options = Options(); options.MaxBytes = 1024;
            using (SessionRecorder recorder = SessionRecorder.Start(options)) {
                recorder.CapturePowerShellOutput(new string('a', 2000) + "\n");
                Assert.True(recorder.LimitReached);
            }
            Assert.InRange(new FileInfo(options.RecordingPath!).Length, 1, options.MaxBytes);
            var metadata = (Dictionary<string, object?>)MiniJson.Read(File.ReadAllText(options.RecordingPath + ".json"))!;
            Assert.True((bool)metadata["sizeLimitReached"]!);
            Assert.NotNull(SessionRecording.Read(options.RecordingPath!).FinalFrame());
        }

        [Fact]
        public void Writer_StopControlRemainsActiveAfterSizeCap() {
            SessionRecordingOptions options = Options(); options.MaxBytes = 1024;
            using (SessionCastWriter writer = new SessionCastWriter(options, "in-process output only")) {
                writer.Append(new string('x', 2000) + "\n");
                Assert.True(writer.LimitReached);
                writer.Append(SessionRecorder.StopSequence);
                Assert.True(writer.StopRequested);
            }
            Assert.NotNull(SessionRecording.Read(options.RecordingPath!).FinalFrame());
        }

        [Theory]
        [InlineData("\u001b]1337;ConsoleMonster;", true)]
        [InlineData("\u001b]1337;ConsoleMonster;", false)]
        [InlineData("\u001b]777;ConsoleMonster;", true)]
        [InlineData("\u001b]777;ConsoleMonster;", false)]
        public void Writer_InterruptedPrivateMarkerDoesNotPersistEncodedLabel(string prefix, bool interrupted) {
            SessionRecordingOptions options = Options();
            string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes("private-label"));
            using (SessionCastWriter writer = new SessionCastWriter(options, "in-process output only")) {
                writer.Append(prefix + "marker;" + encoded);
                if (interrupted) { writer.Append("\u001b[32mVisible\r\n"); }
            }
            string cast = File.ReadAllText(options.RecordingPath!);
            Assert.DoesNotContain(encoded, cast); Assert.DoesNotContain("private-label", cast);
            if (interrupted) { Assert.Contains("Visible", SessionRecording.Read(options.RecordingPath!).Render(OutputFormat.Text).ToText()); }
        }

        [Fact]
        public void Writer_PreservesPartialWriteTimingAndResizeOrder() {
            SessionRecordingOptions options = Options(); options.Width = 4; options.Height = 4; options.IdleLimit = TimeSpan.Zero;
            using (SessionCastWriter writer = new SessionCastWriter(options, "in-process output only")) {
                writer.Append("ABCDEF");
                Thread.Sleep(80);
                writer.Resize(8, 4);
                writer.Marker("Expanded");
                writer.Append("\r\n");
            }
            string[] lines = File.ReadAllLines(options.RecordingPath!);
            Assert.Contains("ABCDEF", lines[1]);
            Assert.Contains("\"r\",\"8x4\"", lines[2]);
            Assert.Contains("\"m\",\"Expanded\"", lines[3]);
            List<object?> first = (List<object?>)MiniJson.Read(lines[1])!;
            List<object?> resize = (List<object?>)MiniJson.Read(lines[2])!;
            double gap = double.Parse((string)resize[0]!, System.Globalization.CultureInfo.InvariantCulture) - double.Parse((string)first[0]!, System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(gap >= 0.02, "Buffered output lost its original arrival time.");
            string text = SessionRecording.Read(options.RecordingPath!).Render(OutputFormat.Text).ToText();
            Assert.StartsWith("ABCD", text);
            Assert.Contains("EF", text.Split('\n')[1]);
        }

        [Fact]
        public void Writer_RedactsAcrossResizeWithoutPersistingASecretPrefix() {
            SessionRecordingOptions options = Options();
            using (SessionCastWriter writer = new SessionCastWriter(options, "in-process output only")) {
                writer.Append("password=split-"); writer.Resize(40, 8); writer.Append("secret\r\n");
            }
            string cast = File.ReadAllText(options.RecordingPath!);
            Assert.DoesNotContain("split-", cast); Assert.DoesNotContain("secret", cast);
            Assert.Contains("[REDACTED]", cast);
            Assert.Equal(40, SessionRecording.Read(options.RecordingPath!).FinalFrame().Width);
        }

        [Fact]
        public void Playback_ShowsInitialAndInterveningStatesDuringIdleGaps() {
            SessionRecording recording = SessionRecording.Read(new StringReader("{\"version\":2,\"width\":12,\"height\":4}\n[0,\"o\",\"Ready\"]\n[0.05,\"o\",\"!\"]\n[5,\"o\",\"\\rDone\"]\n"));
            Dictionary<string, object?> data = (Dictionary<string, object?>)MiniJson.Read(recording.ToPlayerData())!;
            List<object?> frames = (List<object?>)data["frames"]!;
            List<object?> rows = (List<object?>)data["rows"]!;
            List<object?> first = (List<object?>)frames[0]!;
            List<object?> firstRows = (List<object?>)first[1]!;
            Assert.Equal("0", first[0]);
            Assert.Contains("Ready", (string)rows[int.Parse((string)firstRows[0]!)]!);
            List<object?> second = (List<object?>)frames[1]!;
            Assert.Equal("100", second[0]);
            Assert.Contains("Ready!", (string)rows[int.Parse((string)((List<object?>)second[1]!)[0]!)]!);
            Assert.DoesNotContain("infinite", recording.Render(OutputFormat.Svg, new RecordingExportOptions { Loop = false }).ToText());
            Dictionary<string, object?> bounded = (Dictionary<string, object?>)MiniJson.Read(recording.ToPlayerData(new RecordingExportOptions { MaxFrames = 2 }))!;
            var boundedFrames = (List<object?>)bounded["frames"]!;
            Assert.InRange(boundedFrames.Count, 1, 2);
            var finalSample = (List<object?>)boundedFrames[boundedFrames.Count - 1]!;
            int finalRow = int.Parse((string)((List<object?>)finalSample[1]!)[0]!);
            Assert.Contains("Done", (string)((List<object?>)bounded["rows"]!)[finalRow]!);
        }

        [Fact]
        public void Writer_LongUnbrokenSecretRecordIsSuppressed() {
            SessionRecordingOptions options = Options();
            using (SessionRecorder recorder = SessionRecorder.Start(options)) {
                recorder.CapturePowerShellOutput("password=" + new string('x', 70000));
                recorder.CapturePowerShellOutput("end-secret\nVisible\n");
            }
            string cast = File.ReadAllText(options.RecordingPath!);
            Assert.DoesNotContain("end-secret", cast);
            Assert.DoesNotContain(new string('x', 100), cast);
            Assert.Contains("Visible", cast);
        }

        [Fact]
        public void Reader_ReconstructsColoursCursorResizeAndScrollback() {
            string cast = "{\"version\":2,\"width\":12,\"height\":4}\n"
                + "[0,\"o\",\"\\u001b[32mReady\\u001b[0m\\r\\nline two\"]\n"
                + "[0.1,\"r\",\"16x5\"]\n"
                + "[0.2,\"o\",\"\\r\\u001b[2KDone\\u001b[1;1HOK\"]\n";
            SessionRecording recording = SessionRecording.Read(new StringReader(cast));
            var frame = recording.FinalFrame();
            Assert.Equal(16, frame.Width); Assert.Equal(5, frame.Height);
            Assert.StartsWith("OKady", ConsoleExporter.ToText(frame));
            Assert.Contains("Done", ConsoleExporter.ToText(frame));
            Assert.Equal(ConsoleMonster.Styling.Color.FromAnsi16(2), frame[2, 0].Style.Color);
            Assert.Contains("Done", recording.Render(OutputFormat.Text).ToText());
            Assert.Contains("16x5", recording.ToAsciicast());
        }

        [Fact]
        public void Reader_WrapsAtRecordedWidthAcrossOutputEvents() {
            string first = new string('a', 88);
            SessionRecording recording = SessionRecording.Read(new StringReader(
                "{\"version\":2,\"width\":88,\"height\":4}\n"
                + "[0,\"o\",\"" + first + "\"]\n"
                + "[0.1,\"o\",\"b\\r\\nnext\"]\n"));
            var frame = recording.FinalFrame();
            Assert.Equal(first, frame.GetRowText(0));
            Assert.Equal("b", frame.GetRowText(1).TrimEnd());
            Assert.Equal("next", frame.GetRowText(2).TrimEnd());
            Assert.Equal(88, frame.Width);
            Assert.Equal(4, frame.Height);
            string player = recording.ToPlayerData();
            Assert.Contains(first, player);
            Assert.Contains("next", player);
        }

        [Theory]
        [InlineData(8)]
        [InlineData(12)]
        public void Player_WrapsLongLinesAtTheRecordedWidthBeforeAndAfterResize(int width) {
            string before = new string('a', width), after = new string('c', width + 4);
            SessionRecording recording = SessionRecording.Read(new StringReader(
                "{\"version\":2,\"width\":" + width + ",\"height\":6}\n"
                + "[0,\"o\",\"" + before + "tail\"]\n"
                + "[0.1,\"r\",\"" + (width + 4) + "x6\"]\n"
                + "[0.2,\"o\",\"\\r\\n" + after + "end\"]\n"));
            var data = (Dictionary<string, object?>)MiniJson.Read(recording.ToPlayerData())!;
            var rows = (List<object?>)data["rows"]!;
            var frames = (List<object?>)data["frames"]!;
            var last = (List<object?>)frames[frames.Count - 1]!;
            var indexes = (List<object?>)last[1]!;
            string[] expected = { before, "tail", after, "end" };
            Assert.Equal(expected.Length, indexes.Count);
            for (int y = 0; y < expected.Length; y++) {
                string html = (string)rows[int.Parse((string)indexes[y]!, System.Globalization.CultureInfo.InvariantCulture)]!;
                string text = System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(html, "<[^>]*>", ""));
                Assert.Equal(expected[y], text.TrimEnd());
            }
            Assert.Equal((width + 4).ToString(System.Globalization.CultureInfo.InvariantCulture), data["width"]);
        }

        [Fact]
        public void Export_TrimsOnlyUnusedBottomRowsAcrossAllPlaybackFrames() {
            SessionRecording recording = SessionRecording.Read(new StringReader(
                "{\"version\":2,\"width\":88,\"height\":28}\n"
                + "[0,\"o\",\"first\\r\\nsecond\\r\\nthird\"]\n"
                + "[1,\"o\",\"\\u001b[2J\\u001b[Hdone\"]\n"));
            var data = (Dictionary<string, object?>)MiniJson.Read(recording.ToPlayerData())!;
            Assert.Equal("3", data["height"]);
            Assert.Equal("88", data["width"]);
            Assert.Contains("third", recording.ToPlayerData());
            Assert.Equal(28, recording.FinalFrame().Height);
            Assert.Contains("\"height\":28", recording.ToAsciicast());
            Assert.Contains("height=\"40.8\"", recording.ToFinalSvg(new ExportOptions { Padding = 12 }));
        }

        [Fact]
        public void Export_StandaloneUsesTheRequestedFontForWindowAndCells() {
            SessionRecording recording = SessionRecording.Read(new StringReader(
                "{\"version\":2,\"width\":88,\"height\":4}\n[0,\"o\",\"\\u001b[41m████\\u001b[0m\\r\\nplain\"]\n"));
            RecordingExportOptions options = new RecordingExportOptions { FontSize = 8 };
            string html = recording.Render(OutputFormat.Html, options).ToText();
            var font = System.Text.RegularExpressions.Regex.Match(html, @"\.cm-export\.cm-standalone\{[^}]*font-size:(\d+(?:\.\d+)?)px");
            Assert.True(font.Success, "The standalone window must size itself in the configured terminal font.");
            Assert.Equal("8", font.Groups[1].Value);
            var data = (Dictionary<string, object?>)MiniJson.Read(recording.ToPlayerData(options))!;
            Assert.Contains("font-size:8px", (string)data["css"]!);
            Assert.Contains("height:9.6px", (string)data["css"]!);
        }

        [Fact]
        public void Reader_RejectsOversizedHeaderAndEventBeforeReadingTheWholeLine() {
            foreach (string prefix in new[] { "", "{\"version\":2,\"width\":88,\"height\":28}\n" }) {
                using (GeneratedRecordingReader reader = new GeneratedRecordingReader(prefix, 4 * 1024 * 1024)) {
                    Assert.Throws<FormatException>(() => SessionRecording.Read(reader));
                    Assert.InRange(reader.CharactersRead, 1024 * 1024, prefix.Length + 1024 * 1024 + 1);
                }
            }
        }

        [Theory]
        [InlineData("\n")]
        [InlineData("\r\n")]
        [InlineData("\r")]
        public void Reader_AcceptsLineEndingsAndAnUnterminatedLastEvent(string newline) {
            string cast = "{\"version\":2,\"width\":88,\"height\":28}" + newline + "[0,\"o\",\"Visible output\"]";
            Assert.Contains("Visible output", SessionRecording.Read(new StringReader(cast)).Render(OutputFormat.Text).ToText());
        }

        private sealed class GeneratedRecordingReader : TextReader {
            private readonly string _prefix;
            private readonly int _length;
            public int CharactersRead { get; private set; }
            public GeneratedRecordingReader(string prefix, int length) { _prefix = prefix; _length = prefix.Length + length; }
            public override int Read() {
                if (CharactersRead >= _length) { return -1; }
                int at = CharactersRead++;
                return at < _prefix.Length ? _prefix[at] : 'x';
            }
        }

        [Fact]
        public void Export_FinalFrameUsesRecordedTitleWithoutChangingCallerOptions() {
            SessionRecording recording = GoldenRecording();
            ExportOptions options = new ExportOptions { WindowChrome = true };
            Assert.Contains("<title>Recorded session</title>", recording.ToFinalSvg(options));
            Assert.Null(options.Title);
            options.Title = "Custom title";
            Assert.Contains("<title>Custom title</title>", recording.ToFinalSvg(options));
        }

        [Fact]
        public void Reader_Version3PlaysAtTheRecordedTimesAndWritesVersion2() {
            const string theme = "{\"fg\":\"#202020\",\"bg\":\"#f8f8f8\",\"palette\":\"#000000:#aa0000:#00aa00:#aa5500:#0000aa:#aa00aa:#00aaaa:#aaaaaa:#555555:#ff5555:#55ff55:#ffff55:#5555ff:#ff55ff:#55ffff:#ffffff\"}";
            string cast = "{\"version\":3,\"term\":{\"cols\":12,\"rows\":4,\"type\":\"xterm-256color\",\"theme\":" + theme + "},\"timestamp\":1700000000,\"title\":\"Version three\"}\n"
                + "# a comment\n[0.5,\"o\",\"one\"]\n[1,\"m\",\"Second\"]\n[1.5,\"o\",\" two\"]\n[0.25,\"x\",\"0\"]\n";

            SessionRecording recording = SessionRecording.Read(new StringReader(cast));

            Assert.Equal("Version three", recording.Title);
            Assert.Equal((12, 4), (recording.Width, recording.Height));
            Assert.Equal("one", recording.FrameAt(TimeSpan.FromSeconds(2.9)).ToPlainText().Trim());
            Assert.Equal("one two", recording.FrameAt(TimeSpan.FromSeconds(3)).ToPlainText().Trim());
            Assert.Equal(TimeSpan.FromSeconds(1.5), Assert.Single(recording.Chapters).Time);
            Assert.Contains("\"theme\":\"light\"", recording.ToPlayerData());

            SessionRecording copy = SessionRecording.Read(new StringReader(recording.ToAsciicast()));
            Assert.StartsWith("{\"version\":2", recording.ToAsciicast().Replace(" ", ""));
            Assert.Equal("Version three", copy.Title);
            Assert.Equal("one", copy.FrameAt(TimeSpan.FromSeconds(2.9)).ToPlainText().Trim());
            Assert.Equal(recording.ToPlayerData(), copy.ToPlayerData());
        }

        [Fact]
        public void Reader_Version3KeepsTheEndIdleLimitAndEightColourTheme() {
            const string cast = "{\"version\":3,\"term\":{\"cols\":12,\"rows\":4,\"theme\":{\"fg\":\"#202020\",\"bg\":\"#f8f8f8\",\"palette\":\"#000000:#aa0000:#00aa00:#aa5500:#0000aa:#aa00aa:#00aaaa:#aaaaaa\"}},\"idle_time_limit\":2.5}\n[0,\"o\",\"Ready\"]\n[10,\"x\",\"0\"]\n";

            SessionRecording recording = SessionRecording.Read(new StringReader(cast));

            Assert.Contains("\"theme\":\"light\"", recording.ToPlayerData());
            string exported = recording.ToAsciicast();
            Assert.Contains("\"idle_time_limit\":2.5", exported.Replace(" ", ""));
            Assert.Contains("\n[10,\"o\",\"\"]", exported);
        }

        [Fact]
        public void Reader_OneRowRecordingPlaysAndKeepsADateBefore1970() {
            SessionRecording recording = SessionRecording.Read(new StringReader("{\"version\":3,\"term\":{\"cols\":12,\"rows\":1},\"timestamp\":-1}\n[0,\"o\",\"first\"]\n[1,\"o\",\"\\r\\nlast\"]\n"));

            Assert.Equal("last", recording.FinalFrame().ToPlainText().Trim());
            Assert.Contains("last", recording.ToPlayerData());
            Assert.Contains("\"timestamp\":-1", recording.ToAsciicast().Replace(" ", ""));
        }

        [Fact]
        public void Reader_InvalidHeaderOrEventFailsWithoutRendering() {
            foreach (string cast in new[] {
                "{\"version\":3,\"width\":12,\"height\":4}",
                "{\"version\":4,\"width\":12,\"height\":4}",
                "{\"version\":3,\"term\":{\"cols\":12,\"rows\":4}}\n[1,\"o\",\"a\"]\n[-0.5,\"o\",\"b\"]",
                "{\"version\":2,\"width\":100000,\"height\":4}",
                "{\"version\":2,\"width\":12,\"height\":4}\n[1,\"r\",\"0x4\"]",
                "{\"version\":2,\"width\":12,\"height\":4}\n[1,\"o\",\"a\"]\n[0,\"o\",\"b\"]"
            }) { Assert.Throws<FormatException>(() => SessionRecording.Read(new StringReader(cast))); }
        }

        [Fact]
        public void Export_HtmlAndSvgMatchGoldenFrames() {
            SessionRecording recording = GoldenRecording();
            Golden.Match("recording/session.html", recording.Render(OutputFormat.Html, ExportOptions()).ToText());
            Golden.Match("recording/session.svg", recording.Render(OutputFormat.Svg, ExportOptions()).ToText());
            Assert.Contains("Working 50%", recording.ToPlayerData());
            Assert.Contains("Chapters", recording.Render(OutputFormat.Html).ToText());
            Assert.DoesNotContain("</script><img", recording.ToPlayerData());
            Assert.Contains("\\u003c/script\\u003e", recording.ToPlayerData());
            Assert.Contains("Done", recording.ToFinalSvg(new ExportOptions { Theme = ExportTheme.Light }));
        }
        private static RecordingExportOptions ExportOptions() => new RecordingExportOptions { Pace = RecordingPace.Source, IdleLimit = TimeSpan.Zero, Theme = ExportTheme.Dark, Title = "Recorded session", WindowChrome = true, HoldLastFrame = TimeSpan.FromSeconds(1) };
        private static SessionRecording GoldenRecording() => SessionRecording.Read(new StringReader(
            "{\"version\":2,\"width\":16,\"height\":4,\"title\":\"Recorded session\"}\n"
            + "[0,\"o\",\"\\u001b[32mBuild\\u001b[0m\\r\\n\"]\n"
            + "[0.2,\"m\",\"Build </script><img>\"]\n"
            + "[0.5,\"o\",\"Working 50%\\r\"]\n"
            + "[1,\"o\",\"\\u001b[2KDone\\r\\n\"]\n"));

        [Fact]
        public void NativeSession_RecordsColouredProgramResizeAndNoEchoInput() {
            bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            SessionRecordingOptions options = Options("native");
            options.InProcess = false; options.Timeout = TimeSpan.FromSeconds(30);
            using (ManualResetEventSlim prompt = new ManualResetEventSlim()) {
                if (windows) {
                    // Exercise the recorder directly; PowerShell startup and its input host have separate Pester coverage.
#if NETFRAMEWORK
                    options.Shell = typeof(TestHost.Program).Assembly.Location;
#else
                    options.Shell = "dotnet";
                    options.Arguments.Add("exec"); options.Arguments.Add("--runtimeconfig");
                    options.Arguments.Add(System.IO.Path.ChangeExtension(typeof(SessionRecordingTests).Assembly.Location, ".runtimeconfig.json"));
                    options.Arguments.Add(typeof(TestHost.Program).Assembly.Location);
#endif
                    options.Arguments.Add("recording-child");
                } else {
                    options.Shell = "/bin/sh";
                    options.Arguments.Add("-c");
                    // Start the size probe at column zero independently of the PTY's newline translation mode.
                    options.Arguments.Add(@"/usr/bin/printf '\033[32mNative colour\033[0m\r\n'; git --version; printf '\rProgress 3/3\r\n'; stty -echo; printf 'Password: '; IFS= read -r secret; stty echo; printf '\r\nNative rows/cols '; stty size; printf '\r\npassword=output-secret\r\nFinished\r\n'");
                }
                StringBuilder live = new StringBuilder();
                using (SessionRecorder recorder = SessionRecorder.Start(options, text => { lock (live) { live.Append(text); if (live.ToString().Contains("Password:")) { prompt.Set(); } } })) {
                    bool reachedPrompt = prompt.Wait(TimeSpan.FromSeconds(15));
                    if (!reachedPrompt && recorder.HasExited) { recorder.WaitForExit(); }
                    Assert.True(reachedPrompt, "The child did not reach its password prompt. Output: " + live);
                    recorder.Resize(40, 10);
                    recorder.SendInput("input-secret" + (windows ? "\r" : "\n"));
                    recorder.WaitForExit();
                    Assert.Equal(0, recorder.ExitCode);
                }
            }
            string raw = File.ReadAllText(options.RecordingPath!);
            Assert.DoesNotContain("input-secret", raw); Assert.DoesNotContain("output-secret", raw);
            Assert.Contains("\\u001b[32m", raw);
            Assert.DoesNotContain("\"i\",", raw);
            Assert.Contains("40x10", raw); Assert.Contains("[REDACTED]", raw);
            SessionRecording recording = SessionRecording.Read(options.RecordingPath!);
            Assert.Equal(40, recording.FinalFrame().Width);
            Assert.Contains("Finished", ConsoleExporter.ToText(recording.FinalFrame()));
            Assert.Contains("git version", recording.Render(OutputFormat.Text).ToText());
            string transcript = recording.Render(OutputFormat.Text).ToText();
            Assert.True(transcript.Contains(windows ? "Native size 40x10" : "Native rows/cols 10 40"), transcript);
            Assert.Contains("consolemonster-player", recording.Render(OutputFormat.Html).ToText());
        }

        [Fact]
        public void ExistingCastIsNeverOverwritten() {
            SessionRecordingOptions options = Options();
            File.WriteAllText(options.RecordingPath!, "existing recording");
            Assert.Throws<IOException>(() => SessionRecorder.Start(options));
            Assert.Equal("existing recording", File.ReadAllText(options.RecordingPath!));
        }

        [Theory]
        [InlineData("\u001b]1337;ConsoleMonster;")]
        [InlineData("\u001b]777;ConsoleMonster;")]
        public void Writer_RecognizesSplitMarkerAndStopWithoutPersistingControls(string prefix) {
            SessionRecordingOptions options = Options();
            using (SessionCastWriter writer = new SessionCastWriter(options, "in-process output only")) {
                string marker = prefix + "marker;" + Convert.ToBase64String(Encoding.UTF8.GetBytes("Deploy")) + "\a";
                foreach (char character in marker) { writer.Append(character.ToString()); }
                writer.Append("\u001b]1337;SetMark\aComplete\r\n"); writer.Append(prefix + "stop\a");
                writer.Append("After stop must not be stored\r\n");
                Assert.True(writer.StopRequested);
            }
            string cast = File.ReadAllText(options.RecordingPath!);
            Assert.Contains("\"m\",\"Deploy\"", cast);
            Assert.Contains("1337;SetMark", cast);
            Assert.DoesNotContain("ConsoleMonster;", cast);
            Assert.DoesNotContain("After stop", cast);
        }

        [Fact]
        public void NativeSession_TimeoutFinalizesTheCastAndStopsItsChild() {
            SessionRecordingOptions options = Options("timeout"); options.InProcess = false; options.Timeout = TimeSpan.FromMilliseconds(100);
            bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            options.Shell = windows ? "powershell.exe" : "/bin/sh";
            options.Arguments.Add(windows ? "-Command" : "-c");
            options.Arguments.Add(windows ? "Start-Sleep -Seconds 30" : "sleep 30");
            using (SessionRecorder recorder = SessionRecorder.Start(options)) { Assert.Throws<TimeoutException>(() => recorder.WaitForExit()); }
            Assert.NotNull(SessionRecording.Read(options.RecordingPath!).FinalFrame());
            Assert.True(File.Exists(options.RecordingPath + ".json"));
        }

        [Fact]
        public void NativeSession_NonzeroExitIsAvailableWithoutLosingOutput() {
            SessionRecordingOptions options = Options("failure"); options.InProcess = false; options.Timeout = TimeSpan.FromSeconds(20);
            bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            options.Shell = windows ? "powershell.exe" : "/bin/sh";
            options.Arguments.Add(windows ? "-Command" : "-c");
            options.Arguments.Add(windows ? "[Console]::WriteLine('Failed safely'); exit 7" : "printf 'Failed safely\n'; exit 7");
            using (SessionRecorder recorder = SessionRecorder.Start(options)) { recorder.WaitForExit(); Assert.Equal(7, recorder.ExitCode); }
            Assert.Contains("Failed safely", SessionRecording.Read(options.RecordingPath!).Render(OutputFormat.Text).ToText());
        }

        [Fact]
        public void Options_RejectNulArgumentsBeforeCreatingArtifacts() {
            SessionRecordingOptions options = Options(); options.Arguments.Add("one\0two");
            Assert.Throws<ArgumentException>(() => SessionRecorder.Start(options));
            Assert.False(File.Exists(options.RecordingPath));
        }

        public void Dispose() { if (Directory.Exists(_folder)) { Directory.Delete(_folder, true); } }

        [Fact]
        public void ShrinkingKeepsTheRowWithTheCursor() {
            string path = System.IO.Path.Combine(_folder, "shrink.cast");
            File.WriteAllText(path, "{\"version\":2,\"width\":20,\"height\":6}\n"
                + "[0.1,\"o\",\"one\\r\\ntwo\\r\\nthree\\r\\nfour\\r\\nfive\"]\n[0.2,\"r\",\"20x3\"]\n[0.3,\"o\",\"!\"]\n");
            SessionRecording recording = SessionRecording.Read(path);
            Assert.Equal("three\nfour\nfive!", recording.FinalFrame().ToPlainText());
            Assert.Contains("one", recording.Transcript().ToPlainText());
        }
    }
}
