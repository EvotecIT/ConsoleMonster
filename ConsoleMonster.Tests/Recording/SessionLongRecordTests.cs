using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ConsoleMonster.Export;
using ConsoleMonster.Serialization;
using ConsoleMonster.Sessions;
using Xunit;

namespace ConsoleMonster.Tests.Sessions {
    // In-process recording and bounded redaction deadlines share the live-recording isolation.
    [Collection("Live sessions")]
    public sealed class SessionLongRecordTests : IDisposable {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "ConsoleMonster-long-record-" + Guid.NewGuid().ToString("N"));
        private SessionRecordingOptions Options() => new SessionRecordingOptions {
            RecordingPath = Path.Combine(_folder, "session.cast"), Width = 120, Height = 40, InProcess = true,
            MaxBytes = 8 * 1024 * 1024
        };

        [Fact]
        public void SingleLine_PreservesTwoHundredKiBAndSurrogatePairs() {
            SessionRecordingOptions options = Options();
            string text = new string('a', 16383) + "\U0001f680" + new string('b', 200 * 1024 - 16385);
            using (SessionRecorder recorder = SessionRecorder.Start(options)) {
                // A caller can split a surrogate pair even though the native UTF-8 decoder does not.
                recorder.CapturePowerShellOutput(text.Substring(0, 16384));
                recorder.CapturePowerShellOutput(text.Substring(16384));
                Assert.True(new FileInfo(options.RecordingPath!).Length > 1000, "Long output must stream before finalization.");
            }
            Assert.Equal(text, Output(options.RecordingPath!));
            Assert.Equal(120, SessionRecording.Read(options.RecordingPath!).Width);
        }

        [Fact]
        public void CursorRepaints_PreserveEveryControlAndFinalFrame() {
            SessionRecordingOptions options = Options();
            StringBuilder output = new StringBuilder();
            for (int frame = 0; frame < 50; frame++) {
                output.Append("\u001b[1;1HFrame ").Append(frame.ToString("D2"));
                for (int row = 2; row <= 40; row++) {
                    output.Append("\u001b[").Append(row).Append(";1H\u001b[38;2;").Append(frame).Append(";100;200m")
                        .Append(new string((char)('a' + frame % 26), 119));
                }
            }
            string text = output.ToString();
            using (SessionRecorder recorder = SessionRecorder.Start(options)) {
                for (int at = 0; at < text.Length; at += 4096) {
                    recorder.CapturePowerShellOutput(text.Substring(at, Math.Min(4096, text.Length - at)));
                }
            }
            Assert.True(text.Length > 200 * 1024);
            Assert.Equal(text, Output(options.RecordingPath!));
            Assert.StartsWith("Frame 49", ConsoleExporter.ToText(SessionRecording.Read(options.RecordingPath!).FinalFrame()));
        }

        [Theory]
        [InlineData(24)]
        [InlineData(256)]
        [InlineData(8192)]
        public void LiteralSecret_StraddlesTheStreamingReadWithoutPersistingItsPrefix(int length) {
            SessionRecordingOptions options = Options();
            string secret = "synthetic-" + new string('q', length - 17) + "-secret";
            options.Redact.Add(secret);
            int half = secret.Length / 2;
            string prefix = new string('a', 65536 - half);
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(prefix + secret.Substring(0, half));
                Assert.True(new FileInfo(options.RecordingPath!).Length > 1000);
                Assert.DoesNotContain(secret.Substring(0, half), ReadLiveCast(options.RecordingPath!));
                writer.Append(secret.Substring(half) + " safe\n");
            }
            Assert.Equal(prefix + "[REDACTED] safe\n", Output(options.RecordingPath!));
        }

        [Theory]
        [InlineData(@"(?i)\bsecret-[A-Z]{4}\b", 4)]
        [InlineData(@"(?:secret|private)-[A-Z0-9]{2,4}", 4)]
        [InlineData(@"(?i)\bsecret-[A-Z]{96}\b", 96)]
        public void BoundedRegex_ProtectsASecretCrossingTheCommitPointAndColourCodes(string pattern, int length) {
            SessionRecordingOptions options = Options(); options.Redact.Add(pattern);
            string styled = "sec\u001b[31mret-" + (length == 4 ? "ABCD" : new string('Q', length)) + "\u001b[0m";
            int prefixLength = length > 32 ? 65536 - styled.Length / 2 : 65500;
            string prefix = new string('a', prefixLength - 1) + " ";
            string suffix = "!" + new string('z', 200 * 1024);
            string text = prefix + styled + suffix;
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(text.Substring(0, 65536));
                writer.Append(text.Substring(65536));
            }
            Assert.Equal(prefix + "[REDACTED]\u001b[31m\u001b[0m" + suffix, Output(options.RecordingPath!));
        }

        [Fact]
        public void BuiltInSecret_ProtectsAnUnterminatedQuoteLongerThanAFlush() {
            SessionRecordingOptions options = Options();
            string prefix = new string('a', 70000) + " ";
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(prefix + "password='" + new string('x', 70000));
                Assert.DoesNotContain(new string('x', 100), ReadLiveCast(options.RecordingPath!));
                writer.Append("'; visible\n");
            }
            Assert.Equal(prefix + "[REDACTED]; visible\n", Output(options.RecordingPath!));
        }

        [Fact]
        public void BuiltInSecret_ProtectsAnOverlappingKeyAfterARejectedWordBoundary() {
            SessionRecordingOptions options = Options();
            string prefix = new string('a', 65500) + " xaccess-";
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(prefix + "token='" + new string('q', 70000));
                Assert.DoesNotContain(new string('q', 100), ReadLiveCast(options.RecordingPath!));
                writer.Append("'; visible\n");
            }
            Assert.Equal(prefix + "[REDACTED]; visible\n", Output(options.RecordingPath!));
        }

        // The value is complete and the commit point falls inside it, so what identifies it must stay for the next pass.
        [Theory]
        [InlineData(" tool --password ", " ", " ")]
        [InlineData(" tool --password a` ", " --verbose\n", "\n")]
        [InlineData(" tool --password a\\ ", " --verbose\n", "\n")]
        [InlineData(" tool --password [", "] ", " ")]
        [InlineData(" tool --password $(printf $(printf 'a ", "') b) --verbose\n", "\n")]
        [InlineData(" https://user:", "@host/x ", "@host/x ")]
        [InlineData(" {\"passwords\": [\"a\", \"", "\"]} ", "} ")]
        [InlineData("\u001b[2J--password ", " ", " ")]
        public void BuiltInSecret_StaysRecognizableWhenTheCommitPointFallsInsideIt(string before, string after, string kept) {
            SessionRecordingOptions options = Options();
            string secret = new string('q', 80);
            string text = new string('x', 65536 - before.Length - secret.Length - after.Length) + before + secret + after;
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) { writer.Append(text); writer.Append("safe\n"); }
            string output = Output(options.RecordingPath!);
            Assert.DoesNotContain("qq", output);
            Assert.EndsWith("[REDACTED]" + kept + "safe\n", output);
        }

        [Fact]
        public void LiveCastReader_DoesNotPermitAnotherWriterOnWindows() {
            if (!System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)) { return; }
            SessionRecordingOptions options = Options();
            using (SessionCastWriter writer = new SessionCastWriter(options, "test"))
            using (FileStream reader = new FileStream(options.RecordingPath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                Assert.Equal((int)'{', reader.ReadByte());
                Assert.Throws<IOException>(() => {
                    using (FileStream other = new FileStream(options.RecordingPath!, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { }
                });
            }
        }

        [Theory]
        [InlineData("\u001b]0;first\a", "\u001b]0;second\a")]
        [InlineData("\u001b]0;first\u001b\\", "\u001b]0;second\u001b\\")]
        [InlineData("\u001b7", "\u001b8")]
        [InlineData("\u001b[1;7H", "\u001b[2J")]
        [InlineData("\u001b(B", "\u001b)0")]
        [InlineData("\u001bPfirst\u001b\\", "\u001bPsecond\u001b\\")]
        public void LiteralSecret_RemainsPrivateAcrossTerminalControls(string first, string second) {
            SessionRecordingOptions options = Options(); options.Redact.Add("synthetic-secret");
            string prefix = new string('a', 65500) + " ";
            string text = prefix + "synthe" + first + "tic-" + second + "secret" + new string('z', 70000);
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(text.Substring(0, 65536)); writer.Append(text.Substring(65536));
            }
            Assert.Equal(prefix + "[REDACTED]" + first + second + new string('z', 70000), Output(options.RecordingPath!));
        }

        [Theory]
        [InlineData("\u001b]0;", "\a")]
        [InlineData("\u001bP", "\u001b\\")]
        public void IncompleteTerminalString_DoesNotReleaseTheVisibleSecretPrefix(string start, string end) {
            SessionRecordingOptions options = Options(); options.Redact.Add("synthetic-secret");
            string prefix = new string('a', 65500) + " ";
            string control = start + new string('x', 70000) + end;
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(prefix + "synthe" + control.Substring(0, control.Length - end.Length));
                Assert.DoesNotContain("synthe", ReadLiveCast(options.RecordingPath!));
                writer.Append(end + "tic-secret safe\n");
            }
            Assert.Equal(prefix + "[REDACTED]" + control + " safe\n", Output(options.RecordingPath!));
        }

        [Theory]
        [InlineData("\u001b]0;", "\a", 4093, "")]
        [InlineData("\u001b]0;", "\u001b\\", 65536, "\n")]
        [InlineData("\u001bP", "\u001b\\", 997, "\r\n")]
        [InlineData("\u001bX", "\u001b\\", 70000, "")]
        [InlineData("\u001b^", "\u001b\\", 32768, "\n")]
        [InlineData("\u001b_", "\u001b\\", 8191, "\r\n")]
        public void LongTerminalStrings_RedactAcrossSplitIntroducersBodiesAndTerminators(string start, string end, int chunkSize, string lineEnding) {
            SessionRecordingOptions options = Options(); options.Redact.Add("synthetic-secret");
            string prefix = new string('a', 65500) + " ";
            string body = new string('x', 70000);
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(prefix + "synthe");
                foreach (char c in start) { writer.Append(c.ToString()); }
                for (int at = 0; at < body.Length; at += chunkSize) {
                    writer.Append(body.Substring(at, Math.Min(chunkSize, body.Length - at)));
                }
                Assert.DoesNotContain("synthe", ReadLiveCast(options.RecordingPath!));
                foreach (char c in end) { writer.Append(c.ToString()); }
                writer.Append("tic-");
                Assert.DoesNotContain("synthe", ReadLiveCast(options.RecordingPath!));
                writer.Append("secret safe" + lineEnding);
            }
            Assert.Equal(prefix + "[REDACTED]" + start + body + end + " safe" + lineEnding, Output(options.RecordingPath!));
        }

        [Theory]
        [InlineData("\u001b]0;", "\a")]
        [InlineData("\u001bP", "\u001b\\")]
        public void LongTerminalStrings_RedactSecretsInsideTheirNonPrintingBodies(string start, string end) {
            SessionRecordingOptions options = Options(); options.Redact.Add("synthetic-secret");
            string body = new string('x', 70000) + " ";
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append("visible" + start + body + "synthetic-");
                writer.Append("secret" + end + "tail");
            }
            Assert.Equal("visible" + start + body + "[REDACTED]" + end + "tail", Output(options.RecordingPath!));
        }

        [Theory]
        [InlineData("\u001b]0;")]
        [InlineData("\u001bP")]
        public void UnterminatedControlBodies_DoNotRestartAtNestedEscapeIntroducers(string start) {
            RecordingRedactor redactor = new RecordingRedactor(new[] { "synthetic-secret" });
            // Each nested ESC P used to restart an unsuccessful search for the missing terminator.
            string body = string.Concat(Enumerable.Repeat("\u001bP", 35000));
            string text = "left synthe" + start + body;
            Assert.Equal(0, redactor.PrefixLength(text));
            Assert.Equal("left [REDACTED]" + start + body + "\u001b\\ right",
                redactor.Apply(text + "\u001b\\tic-secret right"));
        }

        [Theory]
        [InlineData("end")]
        [InlineData("newline")]
        [InlineData("stop")]
        public void UnfinishedQuotedCredential_RemainsPrivateWhenTheRecordEnds(string boundary) {
            SessionRecordingOptions options = Options();
            string prefix = new string('a', 100) + " ";
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(prefix + "password='" + new string('x', 70000));
                if (boundary == "newline") { writer.Append("\nVisible\n"); }
                if (boundary == "stop") { writer.Append(SessionRecorder.StopSequence + "unrecorded"); }
            }
            Assert.Equal(prefix + "[REDACTED]" + (boundary == "newline" ? "\nVisible\n" : string.Empty), Output(options.RecordingPath!));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OverlappingRules_MatchOriginalOutputInEitherOrder(bool reverse) {
            SessionRecordingOptions options = Options();
            options.Redact.Add(reverse ? "private-value" : "value");
            options.Redact.Add(reverse ? "value" : "private-value");
            string prefix = new string('a', 65530);
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(prefix + "private-"); writer.Append("value safe\n");
            }
            Assert.Equal(prefix + "[REDACTED] safe\n", Output(options.RecordingPath!));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AdjacentMatches_DoNotRestartInsideCommittedContext(bool styled) {
            SessionRecordingOptions options = Options(); options.Redact.Add("[A-F0-9]{8}");
            string prefix = styled ? "\u001b[31m" + new string('x', 65491) : new string('x', 65496);
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(prefix + "0123456789ABCDEF" + new string('z', 24)); writer.Append("\n");
            }
            Assert.Equal(prefix + "[REDACTED][REDACTED]" + new string('z', 24) + "\n", Output(options.RecordingPath!));
        }

        [Fact]
        public void CompleteRecordMatching_PreservesOrderAcrossManyEqualTimeChunks() {
            SessionRecordingOptions options = Options(); options.Redact.Add("BEGIN.*END");
            string text = string.Concat(Enumerable.Range(0, 48001).Select(i => i.ToString("D6") + "abcdefghij")) + "\n";
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) { writer.Append(text); }
            Assert.Equal(text, Output(options.RecordingPath!));
        }

        [Fact]
        public void ArbitraryRegex_MatchesTheCompleteLongRecordWithoutLosingSafeOutput() {
            SessionRecordingOptions options = Options(); options.Redact.Add("BEGIN.*END");
            string prefix = new string('a', 100000), suffix = new string('z', 110000);
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(prefix + "BEGINprivate-");
                writer.Append("valueEND" + suffix + "\n");
            }
            Assert.Equal(prefix + "[REDACTED]" + suffix + "\n", Output(options.RecordingPath!));
        }

        // Zeros in Base64. Several secret names start with "a", which made the search for assignments slow here.
        [Fact]
        public void LongEncodedLine_IsKept() {
            SessionRecordingOptions options = Options(); options.Redact.Add("BEGIN.*END");
            string text = new string('A', 1000000) + "\n";
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) { writer.Append(text); }
            Assert.Equal(text, Output(options.RecordingPath!));
        }

        [Fact]
        public void CompleteRecordFallback_ReportsOmissionWithoutClaimingTheTotalByteCap() {
            SessionRecordingOptions options = Options(); options.Redact.Add("BEGIN.*END");
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(new string('a', SessionCastWriter.MaximumPendingCharacters + 100));
                writer.Append("\nRecovered\n");
                Assert.False(writer.LimitReached);
            }
            string text = Output(options.RecordingPath!);
            Assert.Contains("complete-record regex buffer exceeds 1,048,576 characters; output omitted through next line break", text);
            Assert.EndsWith("Recovered\n", text);
            Dictionary<string, object?> metadata = (Dictionary<string, object?>)MiniJson.Read(File.ReadAllText(options.RecordingPath + ".json"))!;
            Assert.False((bool)metadata["sizeLimitReached"]!);
            Assert.Equal("1", metadata["redactionFallbacks"]);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void StreamingRedaction_PreservesMarkerAndResizeOrderAcrossASecret(bool hold) {
            SessionRecordingOptions options = Options(); options.Redact.Add("synthetic-secret");
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(new string('a', 65530) + "synthe");
                writer.Append("tic-" + (hold ? SessionRecorder.MarkerSequence(TimeSpan.FromSeconds(3), "Chapter") : SessionRecorder.MarkerSequence("Chapter")) + "secret");
                writer.Resize(140, 40);
                writer.Append("\nDone\n");
            }
            string cast = File.ReadAllText(options.RecordingPath!);
            Assert.DoesNotContain("synthe", cast); Assert.DoesNotContain("secret", cast);
            List<List<object?>> events = Events(options.RecordingPath!);
            int marker = events.FindIndex(e => (string)e[1]! == (hold ? "cm" : "m"));
            int resize = events.FindIndex(e => (string)e[1]! == "r");
            int done = events.FindIndex(e => (string)e[1]! == "o" && ((string)e[2]!).Contains("Done"));
            Assert.True(marker > 0 && marker < resize && resize < done);
            Assert.Equal(140, SessionRecording.Read(options.RecordingPath!).FinalFrame().Width);
        }

        [Fact]
        public void CustomRegexTimeout_OmitsTheRecordAndRecoversWithoutPersistingSecrets() {
            SessionRecordingOptions options = Options();
            options.Redact.Add("(a+)+$");
            using (SessionCastWriter writer = new SessionCastWriter(options, "test")) {
                writer.Append(new string('a', 32768) + "!\nRecovered\n");
                Assert.False(writer.LimitReached);
            }
            Assert.Equal("[REDACTED: pattern timeout]\r\nRecovered\n", Output(options.RecordingPath!));
            Dictionary<string, object?> metadata = (Dictionary<string, object?>)MiniJson.Read(File.ReadAllText(options.RecordingPath + ".json"))!;
            Assert.Equal("1", metadata["redactionFallbacks"]);
        }

        // The time limit is wall-clock time: a busy computer can use it up on harmless text.
        [Theory]
        [InlineData(0, true)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        [InlineData(3, false)]
        public void PausedMasking_IsRepeatedBeforeTheTextIsHidden(int pauses, bool finishes) {
            int attempts = 0;
            Func<string> match = () => ++attempts <= pauses ? throw new System.Text.RegularExpressions.RegexMatchTimeoutException() : "text";
            if (finishes) { Assert.Equal("text", RecordingRedactor.RetryInterrupted(match)); }
            else { Assert.Throws<System.Text.RegularExpressions.RegexMatchTimeoutException>(() => RecordingRedactor.RetryInterrupted(match)); }
            Assert.Equal(Math.Min(pauses + 1, 3), attempts);
        }

        private static List<List<object?>> Events(string path) => File.ReadAllLines(path).Skip(1)
            .Select(line => (List<object?>)MiniJson.Read(line)!).ToList();
        private static string Output(string path) => string.Concat(Events(path).Where(e => (string)e[1]! == "o").Select(e => (string)e[2]!));
        private static string ReadLiveCast(string path) {
            // Permit the existing writer on Windows; its FileShare.Read still denies other writers.
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8)) {
                return reader.ReadToEnd();
            }
        }
        public void Dispose() { if (Directory.Exists(_folder)) { Directory.Delete(_folder, true); } }
    }
}
