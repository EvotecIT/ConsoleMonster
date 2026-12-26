using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Highlighting;
using Xunit;

namespace ConsoleMonster.Tests.Interactive.App {
    /// <summary>An editor colours again only around an edit; the result must be what colouring the whole text gives.</summary>
    public sealed class IncrementalHighlightTests {
        private const string CSharp = "using System;\n#region A\nclass Job {\n    /* a\n b */ string name = \"x // y\";\n    int Count = 12; // twelve\n    List<int>\n        items = new();\n    char c = 'q';\n}\n#endregion\n";
        private const string Markdown = "# Title\n\nSome *soft* and **loud** `code`\n- one\n- two [a](b)\n> quote\n```ps\nGet-Item\n```\n";
        private const string Ini = "; note\n[main]\nname = \"web\"\nport=80\n\n[[jobs]]\non = yes\n";
        private static readonly string[] Pieces = { "/*", "*/", "\"", "'", "//", "\n", " ", "x", "#", "*", "**", "`", "[", "]", "=", "12", "int ", "\n\n", "Name", "Name value;", "\n\n\n", " y;", ";" };

        [Theory]
        [InlineData("csharp", CSharp)]
        [InlineData("markdown", Markdown)]
        [InlineData("ini", Ini)]
        public void EditsGiveTheSameTokensAsTheWholeText(string language, string seed) {
            // Without a time limit: a busy machine must not decide what is coloured here.
            RegexHighlighter highlighter = language == "csharp" ? BuiltInRules.CSharp() : language == "ini" ? BuiltInRules.Ini() : BuiltInRules.Markdown();
            highlighter.Timeout = System.Text.RegularExpressions.Regex.InfiniteMatchTimeout;
            bool complete = true;
            Assert.True(highlighter.CanUpdate);
            var random = new Random(7);
            string text = seed + seed + seed;
            IReadOnlyList<HighlightToken> tokens = highlighter.Tokenize(text);
            for (int step = 0; step < 1500; step++) {
                int at = random.Next(text.Length + 1);
                int removed = Math.Min(random.Next(3) == 0 ? random.Next(12) : 0, text.Length - at);
                string piece = removed > 0 && random.Next(2) == 0 ? string.Empty : Pieces[random.Next(Pieces.Length)];
                string next = text.Remove(at, removed).Insert(at, piece);
                tokens = highlighter.Update(next, text, tokens, ref complete);
                text = next.Length > 3000 ? seed : next;
                if (!ReferenceEquals(text, next)) { tokens = highlighter.Tokenize(text); }
                Assert.True(Describe(highlighter.Tokenize(text)).SequenceEqual(Describe(tokens)), "step " + step + " at " + at + ": " + text);
            }
        }

        [Fact]
        public void ATypeIsFoundWhenTheSignThatShowsItIsTypedThreeLinesBelow() {
            var highlighter = (RegexHighlighter)Highlighters.Get("csharp")!;
            const string before = "class A {\nList\n<int>\nitems\n\n}\n";
            string after = before.Insert(before.IndexOf("\n}", StringComparison.Ordinal), ";");
            IReadOnlyList<HighlightToken> whole = highlighter.Tokenize(after);
            bool complete = true;
            Assert.Contains(whole, token => token.Role == HighlightRole.Type && token.Start == after.IndexOf("List", StringComparison.Ordinal));
            Assert.Equal(Describe(whole), Describe(highlighter.Update(after, before, highlighter.Tokenize(before), ref complete)));
        }

        [Fact]
        public void TextLeftPlainByTheTimeLimitIsColouredByTheNextEdit() {
            RegexHighlighter highlighter = BuiltInRules.CSharp();
            const string before = "int a;\nint b;\nint c;\n";
            IReadOnlyList<HighlightToken> cut = highlighter.Tokenize(before).Take(2).ToList();
            bool complete = false;
            string after = " " + before;
            Assert.Equal(Describe(highlighter.Tokenize(after)), Describe(highlighter.Update(after, before, cut, ref complete)));
            Assert.True(complete);
        }

        // A rule of your own can span anything, so an edit far from its start can still complete it.
        [Fact]
        public void ALanguageOfYourOwnIsAlwaysColouredWhole() {
            Assert.False(new RegexHighlighter("spans").Rule("<a>[\\s\\S]*?</a>", HighlightRole.String).CanUpdate);
        }

        private static IEnumerable<string> Describe(IEnumerable<HighlightToken> tokens) => tokens.Select(token => token.Start + ":" + token.Length + ":" + token.Role);
    }
}
