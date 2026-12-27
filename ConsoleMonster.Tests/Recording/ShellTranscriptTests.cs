using System;
using System.Text;
using ConsoleMonster.Sessions;
using Xunit;

namespace ConsoleMonster.Tests.Sessions {
    public class ShellTranscriptTests {
        private const string Secret = "secret";
        private readonly StringBuilder _shown = new StringBuilder();
        private int _question;

        private ShellTranscript Shell(int width = 20, int height = 5, int limit = 1000) => new ShellTranscript(Secret, width, height, limit);

        private void Send(ShellTranscript shell, string text) => shell.Accept(text, part => _shown.Append(part));

        private void Command(ShellTranscript shell, string output) =>
            Send(shell, "PS> x\r\n" + Mark(ShellTranscript.Run) + output + Mark(ShellTranscript.End) + "PS> " + Mark(ShellTranscript.Read));

        private static string Mark(string mark) => ShellTranscript.Mark(Secret, mark);

        private ShellOutput? Ask(ShellTranscript shell, bool copy = false) {
            string question = "q" + ++_question;
            Send(shell, Mark(ShellTranscript.Ask + question));
            return shell.Answer(question, copy, TimeSpan.Zero);
        }

        [Theory]
        [InlineData("one\r\ntwo\r\n", "one\ntwo")]
        [InlineData("no line end", "no line end")]
        [InlineData("a 1%\ra 50%\ra 100%\r\n", "a 100%")]
        [InlineData("typo\b\b\u001b[Kpe\r\n", "type")]
        [InlineData("01234567890123456789abc\r\nnext\r\n", "01234567890123456789abc\nnext")]
        [InlineData("01234567890123456789\r\nnext\r\n", "01234567890123456789\nnext")]
        [InlineData("0123456789012345678\u4e2d\u6587\r\n", "0123456789012345678\u4e2d\u6587")]
        [InlineData("old\r\n\u001b[H\u001b[2J\u001b[3Jnew\r\n", "new")]
        [InlineData("before\r\n\u001b[?1049h\u001b[Hfull screen\u001b[?1049lafter\r\n", "before\nafter")]
        [InlineData("a\r\nb\u001b7\u001b[H\u001b[2L\u001b8", "PS> x\na\nb")]
        [InlineData("\u001b7one\r\ntwo\u001b8", "one\ntwo")]
        [InlineData("\r\n  \u001b[31mred\u001b[0m  \r\n\r\n", "  red")]
        public void KeepsWhatTheScreenShowedWhenTheCommandEnded(string output, string expected) {
            ShellTranscript shell = Shell();
            Command(shell, output);

            Assert.Equal(expected, Ask(shell)?.Text);
        }

        [Fact]
        public void PassesEverythingButItsOwnMarksOnHoweverTheOutputIsSplit() {
            string foreign = ShellTranscript.Mark("other", ShellTranscript.End) + "\u001b]133;A\a";
            string output = "PS> x\r\n" + Mark(ShellTranscript.Run) + "one" + foreign + "\u001b[31mtwo\u001b[0m\r\n" + Mark(ShellTranscript.End) + "PS> ";
            ShellTranscript shell = Shell();
            foreach (char value in output) { Send(shell, value.ToString()); }

            Assert.Equal("PS> x\r\none" + foreign + "\u001b[31mtwo\u001b[0m\r\nPS> ", _shown.ToString());
            Assert.Equal("onetwo", Ask(shell)?.Text);
        }

        [Fact]
        public void KeepsTheLastRowsOfLongOutputAndSaysThatTheStartIsMissing() {
            ShellTranscript shell = Shell(limit: 3);
            StringBuilder output = new StringBuilder();
            for (int i = 1; i <= 20; i++) { output.Append(i).Append("\r\n"); }
            Command(shell, output.ToString());

            ShellOutput? kept = Ask(shell);
            Assert.Equal("18\n19\n20", kept?.Text);
            Assert.True(kept?.Cut);
            Command(shell, "short\r\n");
            Assert.False(Ask(shell)?.Cut);
        }

        [Fact]
        public void KeepsThePreviousOutputWhenACommandShowsNothing() {
            ShellTranscript shell = Shell();
            Assert.Null(Ask(shell));
            Command(shell, "one\r\n");
            Command(shell, "");
            Command(shell, "\r\n");

            Assert.Equal("one", Ask(shell)?.Text);
        }

        [Fact]
        public void LeavesOutTheMessageOfACopyButNotWhatFollowsIt() {
            ShellTranscript shell = Shell();
            Command(shell, "one\r\n");
            Send(shell, "x\r\n" + Mark(ShellTranscript.Run));
            Assert.Equal("one", Ask(shell, copy: true)?.Text);
            Send(shell, "Copied 1 line.\r\n" + Mark(ShellTranscript.Resume) + Mark(ShellTranscript.End) + "PS> ");
            Assert.Equal("one", Ask(shell)?.Text);

            Send(shell, "x\r\n" + Mark(ShellTranscript.Run) + "before\r\n");
            Assert.Equal("before", Ask(shell, copy: true)?.Text);
            Send(shell, "Copied 1 line.\r\n" + Mark(ShellTranscript.Resume) + "after\r\n" + Mark(ShellTranscript.End) + "PS> ");
            Assert.Equal("before\nafter", Ask(shell)?.Text);
        }

        [Fact]
        public void LeavesOutAPromptThatDidNotMarkTheEnd() {
            ShellTranscript shell = Shell();
            Send(shell, Mark(ShellTranscript.Run) + "one\r\nremote> " + Mark(ShellTranscript.Read));

            Assert.Equal("one", Ask(shell)?.Text);
        }

        [Fact]
        public void LimitsACommandThatCopiesItsOwnOutputOnTheWay() {
            ShellTranscript shell = Shell(limit: 3);
            Send(shell, Mark(ShellTranscript.Run));
            for (int i = 1; i <= 20; i++) {
                Send(shell, i + "\r\n");
                Ask(shell, copy: true);
                Send(shell, Mark(ShellTranscript.Resume));
            }

            ShellOutput? kept = Ask(shell);
            Assert.Equal("18\n19\n20", kept?.Text);
            Assert.True(kept?.Cut);
        }

        [Fact]
        public void KeepsEachRowOnceWhenTheWindowShrinksDuringAFullScreenProgram() {
            ShellTranscript shell = Shell(height: 6);
            Send(shell, Mark(ShellTranscript.Run) + "one\r\ntwo\r\nthree\r\nfour\r\n\u001b[?1049h");
            shell.Resize(20, 2);
            Send(shell, "\u001b[Hfull\u001b[?1049lfive\r\n" + Mark(ShellTranscript.End));

            Assert.Equal("one\ntwo\nthree\nfour\nfive", Ask(shell)?.Text);
        }

        [Fact]
        public void FailsRatherThanAnswerWithTextFromBeforeTheQuestion() {
            ShellTranscript shell = Shell();
            Command(shell, "old\r\n");

            Assert.Throws<TimeoutException>(() => shell.Answer("unseen", false, TimeSpan.Zero));
        }

        [Fact]
        public void KeepsWhatWasRedrawnAfterTheWindowBecameTaller() {
            ShellTranscript shell = Shell();
            Send(shell, Mark(ShellTranscript.Run) + "old\r\nkeep\r\n");
            shell.Resize(20, 7);
            Send(shell, "\u001b[2A\r\u001b[2Knew\r\u001b[2B" + Mark(ShellTranscript.End));

            Assert.Equal("new\nkeep", Ask(shell)?.Text);
        }

        [Fact]
        public void KeepsOutputThroughAResize() {
            ShellTranscript shell = Shell(height: 6);
            Send(shell, "PS> x\r\n" + Mark(ShellTranscript.Run) + "one\r\ntwo\r\nthree\r\n");
            shell.Resize(30, 2);
            Send(shell, "four\r\n");
            shell.Resize(30, 10);
            Send(shell, "five\r\n" + Mark(ShellTranscript.End));

            Assert.Equal("one\ntwo\nthree\nfour\nfive", Ask(shell)?.Text);
        }
    }
}
