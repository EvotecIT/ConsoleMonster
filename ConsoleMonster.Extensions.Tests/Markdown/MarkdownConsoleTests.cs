using System;
using System.IO;
using System.Linq;
using System.Threading;
using ConsoleMonster.Canvas;
using ConsoleMonster.Export;
using ConsoleMonster.Layout;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Markdown;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Tests.Rendering;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Extensions.Tests.Markdown {
    public sealed class MarkdownConsoleTests {
        private static CellBuffer Render(string source, int width = 60, bool links = false, GlyphTier tier = GlyphTier.Full) =>
            FrameComposer.RenderBlock(MarkdownConsole.Parse(source), width,
                new RenderContext(TerminalProfile.Fixed(width, 30, ColorDepth.TrueColor, tier).WithHyperlinks(links), Theme.Dark));

        [Theory]
        [InlineData(120, GlyphTier.Full)]
        [InlineData(60, GlyphTier.Full)]
        [InlineData(60, GlyphTier.Ascii)]
        public void CompleteDocument_ReflowsForTheDestinationRepertoire(int width, GlyphTier tier) {
            string source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "everyday.md"));
            string text = Render(source, width, tier: tier).ToPlainText();
            Golden.Match("markdown/document." + width + "." + tier.ToString().ToLowerInvariant() + ".txt", text.TrimEnd() + "\n");
            Assert.Contains("Deployment notebook", text);
            Assert.Contains("Compact terminal reading", text);
            Assert.Contains("5. Continue only after verification.", text);
            Assert.Contains("incident review", text);
            Assert.Contains("deployment-notes", text);
            Assert.Contains("検証", text);
            // The tier is for what the view draws; the characters of the document stay.
            string document = System.Net.WebUtility.HtmlDecode(source);
            if (tier == GlyphTier.Ascii) Assert.All(text, c => Assert.True(c < 128 || document.IndexOf(c) >= 0, "Drawn U+" + ((int)c).ToString("X4")));
            Assert.All(text.Split('\n'), line => Assert.True(DisplayWidth.Measure(line) <= width));
        }

        [Theory]
        [InlineData(GlyphTier.Full)]
        [InlineData(GlyphTier.Ascii)]
        public void GitHubReadme_AlertsAndTasksUseRoleMarkersAndFrontMatterStaysHidden(GlyphTier tier) {
            const string source = "---\ntitle: Sample module\ntags: [demo]\n---\n# Sample\n\n"
                + "> [!NOTE]\n> Callout text.\n\n> [!TIP]\n> Tip text.\n\n> [!IMPORTANT]\n> Important text.\n\n"
                + "> [!WARNING]\n> Warning text.\n\n> [!CAUTION]\n> Caution text.\n\n"
                + "- [x] done item\n- [ ] open item\n- plain item\n\n2. [x] numbered done\n";
            CellBuffer frame = Render(source, 80, tier: tier);
            string text = frame.ToPlainText();
            Golden.Match("markdown/github." + tier.ToString().ToLowerInvariant() + ".txt", text.TrimEnd() + "\n");
            string[] rows = text.Split('\n');
            void Role(string line, ThemeToken role) {
                int y = Array.FindIndex(rows, row => row.Contains(line));
                Assert.True(y >= 0, line);
                Assert.Equal(Theme.Dark.Resolve(role, ColorDepth.TrueColor).Color, frame[0, y].Style.Color);
            }
            Role("Note", ThemeToken.Info);
            Role("Callout text.", ThemeToken.Info);
            Role("Tip", ThemeToken.Info);
            Role("Important", ThemeToken.Accent);
            Role("Warning", ThemeToken.Warn);
            Role("Caution", ThemeToken.Fail);
            Role("done item", ThemeToken.Pass);
            Role("open item", ThemeToken.Muted);
            int note = Array.FindIndex(rows, row => row.Contains("Note"));
            Assert.True((frame[2, note].Style.Decoration & TextDecoration.Bold) != 0);
            if (tier == GlyphTier.Ascii) Assert.All(text, c => Assert.InRange((int)c, 0, 127));
        }

        // Indented code that shows front matter or alert syntax stays code: neither block is metadata nor an alert.
        // An alert at the margin in the same document is still an alert.
        [Fact]
        public void IndentedFrontMatterAndAlertExamplesStayCode() {
            const string source = "    ---\n    title: example\n    ---\n\nVisible\n\n    > [!NOTE]\n    > example\n\n> [!TIP]\n> Real tip.\n";
            MarkdownView view = MarkdownConsole.Parse(source);
            Assert.Equal(4, view.Children.Count);
            Assert.IsType<CodeView>(view.Children[0]);
            Assert.IsType<CodeView>(view.Children[2]);
            string[] rows = Render(source, 60).ToPlainText().Split('\n');
            Assert.Contains(rows, row => row.StartsWith("│ title: example", StringComparison.Ordinal));
            Assert.Contains(rows, row => row.StartsWith("│ > [!NOTE]", StringComparison.Ordinal));
            Assert.Contains(rows, row => row.Trim() == "Visible");
            Assert.DoesNotContain(rows, row => row.Trim() == "Note");
            Assert.Contains(rows, row => row.Contains("Tip") && !row.Contains("[!TIP]"));
            Assert.Contains(rows, row => row.Contains("Real tip."));
        }

        [Fact]
        public void ParsedMarkdownComposesBetweenLiteralWidgets() {
            Rows composed = Ui.Rows().Content(content => {
                content.Text("Before");
                content.Markdown("## Inventory\n\n**web01** is online.");
                content.Text("After");
            });
            string text = ConsoleExporter.ToText(composed, new ExportOptions { Width = 60 });
            Assert.Contains("web01 is online.", text);
            Assert.True(text.IndexOf("Before", StringComparison.Ordinal) < text.IndexOf("Inventory", StringComparison.Ordinal));
            Assert.True(text.IndexOf("web01", StringComparison.Ordinal) < text.IndexOf("After", StringComparison.Ordinal));
        }

        [Fact]
        public void CommonMark_NestingEscapesAndEntitiesRetainStyles() {
            CellBuffer frame = Render("**bold *both*** &amp; `[fail]literal[/]` \\*plain\\*");
            Assert.Equal("bold both & [fail]literal[/] *plain*", frame.ToPlainText());
            Assert.True((frame[0, 0].Style.Decoration & TextDecoration.Bold) != 0);
            Assert.Equal(TextDecoration.Bold | TextDecoration.Italic,
                frame[5, 0].Style.Decoration & (TextDecoration.Bold | TextDecoration.Italic));
        }

        [Fact]
        public void CommonMark_OrderedStartNestedQuotesAndCodeUseNativeWidgets() {
            MarkdownView view = MarkdownConsole.Parse("# Title\n\n3. first\n4. second\n\n> quoted\n>\n> - nested\n\n```csharp\nint count = 42;\n```");
            string text = FrameComposer.RenderBlock(view, 60, new RenderContext(TerminalProfile.Fixed(60, 30), Theme.Dark)).ToPlainText();
            Assert.Contains("3. first", text);
            Assert.Contains("4. second", text);
            Assert.Contains("│ quoted", text);
            Assert.Contains("│ - nested", text);
            Assert.Single(view.Children.OfType<CodeView>());
            Assert.Contains("csharp", text);
            Assert.Contains("int count = 42;", text);
        }

        [Fact]
        public void PipeTable_KeepsInlineStylesAndAlignment() {
            CellBuffer frame = Render("| Label | Value |\n| :--- | ---: |\n| **first** | 12 |\n| second | 3 |", 60);
            string[] rows = frame.ToPlainText().Split('\n');
            string first = Assert.Single(rows, row => row.Contains("first"));
            string second = Assert.Single(rows, row => row.Contains("second"));
            Assert.Equal(first.IndexOf("12", StringComparison.Ordinal) + 1, second.IndexOf('3'));
            int y = Array.FindIndex(rows, row => row.Contains("first"));
            Assert.True((frame[first.IndexOf("first", StringComparison.Ordinal), y].Style.Decoration & TextDecoration.Bold) != 0);
        }

        [Fact]
        public void ReferenceLinks_UseCapabilityAndAppendOneMutedDestination() {
            const string source = "[**Read** more][guide]\n\n[guide]: https://example.org/guide";
            CellBuffer plain = Render(source);
            Assert.Equal("Read more (https://example.org/guide)", plain.ToPlainText());
            Assert.Equal(Theme.Dark.Resolve(ThemeToken.Muted, ColorDepth.TrueColor).Color, plain[10, 0].Style.Color);
            CellBuffer linked = Render(source, links: true);
            Assert.Equal("Read more", linked.ToPlainText());
            Assert.Equal("https://example.org/guide", linked[0, 0].Style.Link);
            Assert.Equal("https://example.org/guide", linked[5, 0].Style.Link);
        }

        [Fact]
        public void UnsafeLinks_StayVisibleWithoutControlSequences() {
            foreach (string address in new[] { "javascript:alert(1)", "data:text/html,hello", "file:///C:/notes.md", "ftp://example.org/doc", "./guide.md", "guide.md" }) {
                CellBuffer frame = Render("[open](" + address + ")", links: true);
                Assert.Contains("open", frame.ToPlainText());
                for (int y = 0; y < frame.Height; y++) {
                    for (int x = 0; x < frame.Width; x++) { Assert.Null(frame[x, y].Style.Link); }
                }
                Assert.DoesNotContain('\u001b', frame.ToPlainText());
            }
        }

        [Fact]
        public void FileReaderKeepsTheOriginalRootAcrossLinksAndLoadsOnlyRequestedLocalImages() {
            string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string docs = Directory.CreateDirectory(Path.Combine(root, "docs")).FullName;
            try {
                string index = Path.Combine(root, "index.md");
                File.WriteAllText(index, "# Start\n\n## Setup\n\n[Next](docs/guide.md)");
                File.WriteAllText(Path.Combine(docs, "guide.md"), "# Guide\n\n![map](../a%20b.png)\n\n![remote](https://example.org/a.png)");
                string image = Path.Combine(root, "a b.png");
                File.WriteAllText(image, "image fixture");
                string? loaded = null;
                var options = new MarkdownRenderOptions {
                    TableOfContents = true,
                    LocalImage = path => { Assert.Null(loaded); loaded = path; return new MarkdownView().Paragraph(RichText.Plain("Local preview")); }
                };
                MarkdownView first = MarkdownConsole.ParseFile(index, out string text, options);
                Assert.Equal(File.ReadAllText(index), text);
                string RenderView(MarkdownView view) => FrameComposer.RenderBlock(view, 60,
                    new RenderContext(TerminalProfile.Fixed(60, 30, ColorDepth.TrueColor, GlyphTier.Full), Theme.Dark)).ToPlainText();
                Assert.Contains("- Setup", RenderView(first));
                Assert.Null(loaded);
                MarkdownView next = Assert.IsType<MarkdownView>(first.OpenDocument!("docs/guide.md"));
                Assert.Equal(image, loaded);
                Assert.Contains("Local preview", RenderView(next));
                Assert.Contains("https://example.org/a.png", RenderView(next));
                Assert.NotNull(next.OpenDocument!("../index.md"));
                Assert.Null(next.OpenDocument(index));
                Assert.Null(next.OpenDocument("../a b.png"));
                Assert.Null(next.OpenDocument("../missing.md"));
                Assert.Throws<InvalidDataException>(() => MarkdownConsole.ParseFile(index, new MarkdownRenderOptions { MaxFileBytes = 2 }));
            } finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void CaseVariantOfTheRootMustResolveToTheSameDirectoryEntry() {
            string parent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string docs = Directory.CreateDirectory(Path.Combine(parent, "Docs")).FullName;
            try {
                string index = Path.Combine(docs, "index.md");
                File.WriteAllText(index, "# Start");
                File.WriteAllText(Path.Combine(docs, "guide.md"), "# Guide");
                string alternate = Path.Combine(parent, "docs");
                bool sameDirectory = Directory.Exists(alternate);
                if (!sameDirectory) {
                    Directory.CreateDirectory(alternate);
                    File.WriteAllText(Path.Combine(alternate, "guide.md"), "# Other");
                }
                MarkdownView view = MarkdownConsole.ParseFile(index);
                Assert.NotNull(view.OpenDocument!("./guide.md"));
                Assert.Equal(sameDirectory, view.OpenDocument("../docs/guide.md") != null);
            } finally { Directory.Delete(parent, true); }
        }

        [Fact]
        public void DenseFrameLimitRejectsManyShortLinesBeforeAllocatingTheFrame() {
            MarkdownView view = MarkdownConsole.Parse("~~~\n" + new string('\n', 9000) + "last\n~~~");
            var context = new RenderContext(TerminalProfile.Fixed(500, 30, ColorDepth.None, GlyphTier.Ascii), Theme.Dark);
            Assert.Throws<InvalidDataException>(() => view.Measure(new Constraints(500), context));
        }

        [Fact]
        public void HtmlAndImages_RemainLiteralWithoutFetchingOrMarkupInterpretation() {
            string text = Render("before <script>alert(1)</script> after\n\n<div>[fail]literal[/]</div>\n\n![diagram](https://example.invalid/image.png)").ToPlainText();
            Assert.Contains("<script>alert(1)</script>", text);
            Assert.Contains("<div>[fail]literal[/]</div>", text);
            Assert.Contains("[Image: diagram]", text);
            Assert.Contains("https://example.invalid/image.png", text);
        }

        [Fact]
        public void LinkedImages_UseTheOuterDestinationAndLiteralLabel() {
            foreach (string source in new[] {
                "[![Build](https://example.org/badge.svg)](https://example.org/build)",
                "[Build ![badge](https://example.org/badge.svg) result](https://example.org/build)"
            }) {
                CellBuffer frame = Render(source, 120, links: true);
                Assert.Contains("[Image:", frame.ToPlainText());
                for (int y = 0; y < frame.Height; y++) {
                    for (int x = 0; x < frame.Width; x++) {
                        if (frame[x, y].Style.Link != null) {
                            Assert.Equal("https://example.org/build", frame[x, y].Style.Link);
                        }
                    }
                }
                Assert.Contains("https://example.org/build", Render(source, 120).ToPlainText());
            }
        }

        [Theory]
        [InlineData("u")]
        [InlineData("sup")]
        [InlineData("sub")]
        [InlineData("ins")]
        [InlineData("q")]
        public void HtmlWrappers_StayLiteralInsideEmphasis(string tag) {
            string source = "**Read <" + tag + ">this note</" + tag + "> before continuing.**";
            CellBuffer frame = Render(source, 120);
            Assert.Equal("Read <" + tag + ">this note</" + tag + "> before continuing.", frame.ToPlainText());
            Assert.True((frame[0, 0].Style.Decoration & TextDecoration.Bold) != 0);
        }

        [Fact]
        public void LineBreaks_DistinguishHardAndSoftSourceBreaks() =>
            Assert.Equal("soft continuation\n\nhard\nbreak", Render("soft\ncontinuation\n\nhard\\\nbreak").ToPlainText());

        [Fact]
        public void EmptyAndNull_AreExplicitContracts() {
            Assert.Empty(MarkdownConsole.Parse(string.Empty).Children);
            Assert.Throws<ArgumentNullException>(() => MarkdownConsole.Parse(null!));
        }

        [Fact]
        public void CancelledShow_DoesNotWriteOrAcquireInput() {
            using CancellationTokenSource stop = new CancellationTokenSource();
            stop.Cancel();
            Assert.Throws<OperationCanceledException>(() => MarkdownConsole.Show("# stopped", cancellationToken: stop.Token));
        }
    }
}
