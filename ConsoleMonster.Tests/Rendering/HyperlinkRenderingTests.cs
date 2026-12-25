using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Output;
using ConsoleMonster.Presenters;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Rendering {
    public sealed class HyperlinkRenderingTests {
        private const string Osc = "\u001b]8;;";
        private const string St = "\u001b\\";
        private static TerminalProfile Profile => TerminalProfile.Fixed(100, 20).WithHyperlinks(true);

        [Theory]
        [InlineData("/tmp/report.txt", "file:///tmp/report.txt")]
        [InlineData("/tmp/daily #1.txt", "file:///tmp/daily%20%231.txt")]
        [InlineData("C:\\Reports\\daily #1.txt", "file:///C:/Reports/daily%20%231.txt")]
        [InlineData("\\\\server\\share\\daily #1.txt", "file://server/share/daily%20%231.txt")]
        public void ExplicitPaths_NormalizeInDirectLinesAndFrames(string path, string expected) {
            CellBuffer buffer = new CellBuffer(6, 1);
            buffer.Write(0, 0, "report", Style.Plain.WithLink(path));
            foreach (bool inline in new[] { false, true }) {
                Assert.Contains(Osc + expected + St + "report" + Osc + St, Encode(buffer, Profile.WithColorDepth(ColorDepth.None), inline));
                StringTerminalWriter writer = new StringTerminalWriter();
                using (ITerminalOutput output = inline ? (ITerminalOutput)new InlineOutput(writer, Profile.WithColorDepth(ColorDepth.None), false)
                    : new VtOutput(writer, Profile.WithColorDepth(ColorDepth.None), false)) {
                    output.WriteLine(new StyledLine(new[] { new TextSpan("report", Style.Plain.WithLink(path)) }));
                }
                Assert.Contains(Osc + expected + St + "report" + Osc + St, writer.ToString());
            }
        }

        [Theory]
        [InlineData("https://example.com/docs", "https://example.com/docs")]
        [InlineData("mailto:admin@example.com", "mailto:admin@example.com")]
        [InlineData("C:\\Reports\\daily #1.txt", "file:///C:/Reports/daily%20%231.txt")]
        [InlineData("\\\\server\\share\\daily.txt", "file://server/share/daily.txt")]
        [InlineData("/var/log/daily #1.txt", "file:///var/log/daily%20%231.txt")]
        [InlineData("file:///tmp/report.txt", "file:///tmp/report.txt")]
        public void Presenter_UrlAndPaths_KeepLabelAndEncodeTarget(string address, string expected) {
            PresentedValue presented = new LinkPresenter(_ => "Open", _ => address).Present(address, Context(Profile));
            Assert.Equal("Open", presented.Text);
            Assert.Equal(expected, presented.Line[0].Style.Link);
            Assert.Equal("Open (" + address + ")", new LinkPresenter(_ => "Open", _ => address).Present(address, Context(Profile.WithHyperlinks(false))).Text);
        }

        [Theory]
        [InlineData("script")]
        [InlineData("data")]
        [InlineData("escape")]
        [InlineData("c1-terminator")]
        [InlineData("c1-control")]
        public void UnsafeTarget_NeverEmitsOscEvenWhenAssignedDirectlyToStyle(string caseName) {
            string address = caseName switch {
                "script" => "javascript:alert(1)",
                "data" => "data:text/html,test",
                "escape" => "https://example.com/\u001b]0;injected\u0007",
                "c1-terminator" => "https://example.com/\u009c",
                "c1-control" => "https://example.com/\u0085",
                _ => throw new ArgumentException("Unknown case.", nameof(caseName))
            };
            PresentedValue presented = new LinkPresenter(_ => "Open", _ => address).Present(address, Context(Profile));
            Assert.Null(presented.Line[0].Style.Link);
            CellBuffer buffer = new CellBuffer(10, 1);
            buffer.Write(0, 0, "Open", Style.Plain.WithLink(address));
            Assert.DoesNotContain(Osc, Encode(buffer, Profile, false));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Outputs_UseCapabilityAndCloseLinkBeforeFollowingText(bool inline) {
            CellBuffer buffer = new CellBuffer(20, 1);
            buffer.Write(0, 0, "Open", Style.Plain.WithLink("https://example.com"));
            buffer.Write(4, 0, " next", Style.Plain);
            string encoded = Encode(buffer, Profile.WithColorDepth(ColorDepth.None), inline);
            Assert.Contains(Osc + "https://example.com" + St + "Open" + Osc + St + " next", encoded);
            Assert.DoesNotContain(Osc, Encode(buffer, Profile.WithHyperlinks(false), inline));
            Assert.DoesNotContain(Osc, Encode(buffer, Profile.WithMode(OutputMode.Stream), inline));
            Assert.DoesNotContain(Osc, Encode(buffer, Profile.WithMode(OutputMode.Plain), inline));
            foreach (bool redirected in new[] { true, false }) {
                TerminalProfile guarded = new TerminalProfile(ColorDepth.None, GlyphTier.Full, OutputMode.Interactive,
                    kind: TerminalKind.WindowsTerminal, supportsVirtualTerminal: true,
                    isOutputRedirected: redirected, isContinuousIntegration: !redirected, supportsHyperlinks: true);
                Assert.DoesNotContain(Osc, Encode(buffer, guarded, inline));
            }
        }

        [Fact]
        public void TablesAndLists_UseAutomaticPathsAndDeclaredLinkLabels() {
            Table table = new Table();
            table.Column(new TableColumn("Report") { Presenter = new LinkPresenter(_ => "Daily report", _ => "C:\\Reports\\daily.txt") });
            table.Row(TableCell.FromValue("C:\\Reports\\daily.txt"));
            Assert.Contains(Osc + "file:///C:/Reports/daily.txt" + St, Terminal.RenderEncoded(table, Profile, Theme.Dark));
            KeyValueList list = new KeyValueList().Value("Report", "/var/log/daily.txt").Value("Docs", "https://example.com/docs");
            string encoded = Terminal.RenderEncoded(list, Profile, Theme.Dark);
            Assert.Contains(Osc + "file:///var/log/daily.txt" + St, encoded);
            Assert.Contains(Osc + "https://example.com/docs" + St, encoded);
            string plain = Terminal.RenderEncoded(table, Profile.WithMode(OutputMode.Plain), Theme.Dark);
            Assert.DoesNotContain("\u001b", plain, StringComparison.Ordinal);
            Assert.Contains("Daily report (C:\\Reports\\daily.txt)", plain);
        }

        [Fact]
        public void Markup_PlainOutput_ShowsTheTargetAfterDifferentLinkText() {
            TextBlock text = TextBlock.FromMarkup("see [link=https://evotec.xyz]Evo[bold]tec[/][/] and [link]https://evotec.xyz[/]");
            TerminalProfile plain = Profile.WithMode(OutputMode.Stream).WithColorDepth(ColorDepth.None);
            Assert.Equal("see Evotec (https://evotec.xyz) and https://evotec.xyz", Terminal.RenderText(text, plain, Theme.Dark).TrimEnd());
            // Fixed profiles (exports, tests) keep the link on the cells for the HTML and SVG writers.
            Assert.Equal("see Evotec and https://evotec.xyz", Terminal.RenderText(text, TerminalProfile.Fixed(100, 20), Theme.Dark).TrimEnd());
        }

        [Fact]
        public void Markup_HyperlinkTerminal_ShowsTheTargetOfALinkItCannotOpen() {
            TextBlock text = TextBlock.FromMarkup("[link=docs/report.pdf]Report[/] and [link=https://evotec.xyz]Evotec[/]");
            Assert.Equal("Report (docs/report.pdf) and Evotec", Terminal.RenderText(text, Profile, Theme.Dark).TrimEnd());
            // A label that is only part of the address still needs the address.
            Assert.Equal("report (docs/report.pdf)", Terminal.RenderText(TextBlock.FromMarkup("[link=docs/report.pdf]report[/]"), Profile, Theme.Dark).TrimEnd());
            Assert.Contains(Osc + "https://evotec.xyz", Terminal.RenderEncoded(text, Profile, Theme.Dark));
        }

        [Fact]
        public void Logs_LiteralUrlsAndPathsAndRichLabels_AreLinked() {
            LogRegion log = new LogRegion { ShowElapsed = false };
            log.Write("Saved /var/log/daily.txt; docs https://example.com/docs");
            log.Write(RichText.FromMarkup("[link=file:///tmp/daily.txt]Daily report[/]"));
            string encoded = Terminal.RenderEncoded(log, Profile, Theme.Dark);
            Assert.Contains(Osc + "file:///var/log/daily.txt" + St, encoded);
            Assert.Contains(Osc + "https://example.com/docs" + St, encoded);
            Assert.Contains(Osc + "file:///tmp/daily.txt" + St, encoded);
            Assert.DoesNotContain(Osc, Terminal.RenderEncoded(log, Profile.WithHyperlinks(false), Theme.Dark));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CutAddresses_OpenTheWholeAddressOrNothing(bool wrap) {
            const string url = "https://example.com/reports/2026/december/summary.html";
            StyledLine line = StyledLine.From("see " + url);
            CellBuffer buffer = new CellBuffer(24, 6);
            IReadOnlyList<StyledLine> rows = wrap ? TextWrapper.Wrap(line, 24) : new[] { TextWrapper.Truncate(line, 24) };
            for (int y = 0; y < rows.Count; y++) { new Region(buffer).Write(0, y, rows[y]); }
            // Text shortened elsewhere carries no address, so the visible beginning must not become one.
            buffer.Write(0, 5, TextWrapper.Truncate(url, 24), Style.Plain);
            List<string> targets = new List<string>();
            for (int y = 0; y < buffer.Height; y++) {
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                Style? current = null;
                CellEncoder.AppendRun(sb, buffer, y, 0, buffer.Width, ColorDepth.None, ref current, false, true, Profile);
                // Every link here shows a part of its address, and says so.
                foreach (string part in sb.ToString().Split(new[] { Osc, "\u001b]8;part=1;" }, StringSplitOptions.None).Skip(1)) {
                    string target = part.Substring(0, part.IndexOf(St, StringComparison.Ordinal));
                    if (target.Length > 0) { targets.Add(target); }
                }
            }
            Assert.Equal(wrap ? 3 : 1, targets.Count);
            Assert.All(targets, target => Assert.Equal(url, target));
        }

        [Fact]
        public void CutAddresses_StayOutOfDocuments() {
            const string url = "https://example.com/reports/2026/december/summary.html?token=abc";
            CellBuffer buffer = new CellBuffer(40, 2);
            new Region(buffer).Write(0, 0, TextWrapper.Truncate(StyledLine.From("see " + url), 24));
            new Region(buffer).Write(0, 1, StyledLine.From("report", Style.Plain.WithLink("https://example.com/asked-for")));
            foreach (string document in new[] { ConsoleMonster.Export.ConsoleExporter.ToHtml(buffer), ConsoleMonster.Export.ConsoleExporter.ToSvg(buffer) }) {
                Assert.DoesNotContain("token=abc", document);
                Assert.Contains("https://example.com/asked-for", document);
            }
        }

        [Fact]
        public void CutAddresses_StayOutOfAsciicasts() {
            const string url = "https://example.com/reports/2026/december/summary.html?token=abc";
            string Cast(StyledLine line, int width) {
                CellBuffer frame = new CellBuffer(80, 1);
                new Region(frame).Write(0, 0, TextWrapper.Truncate(line, width));
                return ConsoleMonster.Export.Recording.Render(new[] { new ConsoleMonster.Export.RecordedFrame(frame, 0) { Duration = 100 } }, ConsoleMonster.Export.OutputFormat.Asciicast).ToText();
            }
            Assert.DoesNotContain("token=abc", Cast(StyledLine.From("see " + url), 24));
            // An address the recording shows in full still opens, and so does a link someone asked for.
            Assert.Contains("]8;;" + url, Cast(StyledLine.From("see " + url), 80));
            Assert.Contains("]8;;" + url, Cast(StyledLine.From("a report with a long name", Style.Plain.WithLink(url)), 12));
        }

        [Fact]
        public void CutAddresses_StayOutOfDocumentsMadeFromATerminalRecording() {
            const string url = "https://example.com/reports/2026/december/summary.html?id=abc";
            const string asked = "https://example.com/asked-for";
            const string whole = "https://example.com/whole";
            CellBuffer frame = new CellBuffer(40, 3);
            new Region(frame).Write(0, 0, TextWrapper.Truncate(StyledLine.From("see " + url), 24));
            new Region(frame).Write(0, 1, StyledLine.From("report", Style.Plain.WithLink(asked)));
            new Region(frame).Write(0, 2, TextWrapper.Truncate(StyledLine.From(whole + " and more text than fits"), 36));
            StringTerminalWriter writer = new StringTerminalWriter();
            using (VtOutput output = new VtOutput(writer, TerminalProfile.Fixed(40, 3, ColorDepth.TrueColor, GlyphTier.Full).WithMode(OutputMode.Interactive).WithHyperlinks(true), false)) { output.RenderFrame(frame); }
            // The terminal itself still opens the whole address.
            Assert.Contains(";" + url + "\u001b\\", writer.ToString());
            ConsoleMonster.Sessions.VtScreen screen = new ConsoleMonster.Sessions.VtScreen(40, 3);
            screen.Feed(writer.ToString());
            CellBuffer replayed = screen.Snapshot();
            foreach (string document in new[] { ConsoleMonster.Export.ConsoleExporter.ToHtml(replayed), ConsoleMonster.Export.ConsoleExporter.ToSvg(replayed) }) {
                Assert.DoesNotContain("id=abc", document);
                Assert.Contains(asked, document);
                Assert.Contains("href=\"" + whole + "\"", document);
            }
        }

        [Fact]
        public void WrappedPathsBesideABorder_KeepTheirOwnTargets() {
            const string first = "https://example.com/first";
            const string second = "https://example.com/second";
            IReadOnlyList<StyledLine> rows = TextWrapper.Wrap(StyledLine.From(first + "│" + second + " trailing words"), 60);
            Assert.Equal(new[] { first, second }, rows.SelectMany(row => row).Select(span => span.Style.Link).Where(link => link != null).Distinct());
        }

        [Theory]
        [InlineData("https://example.com/a_(b)", "https://example.com/a_(b)")]
        [InlineData("(https://example.com/a)", "https://example.com/a")]
        [InlineData("(see https://example.com/a_(b))", "https://example.com/a_(b)")]
        public void ClosingParenthesis_BelongsToTheAddressThatOpenedIt(string text, string expected) {
            CellBuffer buffer = new CellBuffer(40, 1);
            buffer.Write(0, 0, text, Style.Plain);
            Assert.Contains(Osc + expected + St, Encode(buffer, Profile, false));
        }

        [Fact]
        public void AutoPresenter_KeepsOrdinaryTextAndRecognizesFileObjects() {
            Assert.IsType<TextPresenter>(AutoPresenter.For("ordinary words"));
            Assert.IsType<LinkPresenter>(AutoPresenter.For(new System.IO.FileInfo("report.txt")));
            PresentedValue value = CellPresenters.Auto.Present("/tmp/report.txt", Context(Profile));
            Assert.Equal("/tmp/report.txt", value.Text);
            Assert.Equal("file:///tmp/report.txt", value.Line[0].Style.Link);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DirectLines_LinksSurviveStylesAndWideGlyphsAndCloseAtLineEnd(bool inline) {
            StringTerminalWriter writer = new StringTerminalWriter();
            StyledLine line = new StyledLine(new[] {
                new TextSpan("界 docs ", Style.Plain), new TextSpan("https://example.com/docs", Style.Plain.With(TextDecoration.Bold)),
                new TextSpan(" report", Style.Plain.WithLink("/tmp/report.txt"))
            });
            using (ITerminalOutput output = inline ? (ITerminalOutput)new InlineOutput(writer, Profile.WithColorDepth(ColorDepth.None), false)
                : new VtOutput(writer, Profile.WithColorDepth(ColorDepth.None), false)) {
                output.WriteLine(line);
            }
            string encoded = writer.ToString();
            Assert.Contains("界 docs " + Osc + "https://example.com/docs" + St + "https://example.com/docs", encoded);
            Assert.Contains(Osc + "file:///tmp/report.txt" + St + " report" + Osc + St, encoded);
        }

        [Fact]
        public void LivePartialUpdate_UsesFullExplicitTargetForClippedLabel() {
            StringTerminalWriter writer = new StringTerminalWriter();
            CellBuffer frame = new CellBuffer(20, 2);
            string address = "https://example.com/a/very/long/report";
            frame.Write(0, 0, "Report", Style.Plain.WithLink(address));
            using (VtOutput output = new VtOutput(writer, Profile.WithColorDepth(ColorDepth.None), false)) {
                output.BeginLive();
                output.RenderFrame(frame);
                writer.Clear();
                frame.Write(0, 0, "r", Style.Plain.WithLink(address));
                output.RenderFrame(frame);
                Assert.Contains(Osc + address + St + "r" + Osc + St, writer.ToString());
            }
        }

        [Theory]
        [InlineData(false, "accent")]
        [InlineData(true, "accent")]
        [InlineData(false, "surrogate")]
        [InlineData(true, "surrogate")]
        [InlineData(false, "flag")]
        [InlineData(true, "flag")]
        [InlineData(false, "zwj")]
        [InlineData(true, "zwj")]
        public void DirectLines_PreserveGraphemesAcrossStyledSpans(bool inline, string example) {
            string first;
            string second;
            switch (example) {
                case "accent": first = "e"; second = "\u0301"; break;
                case "surrogate": first = "\ud83d"; second = "\udcbb"; break;
                case "flag": first = "\U0001f1f5"; second = "\U0001f1f1"; break;
                default: first = "\U0001f469"; second = "\u200d\U0001f4bb"; break;
            }
            StyledLine line = new StyledLine(new[] {
                new TextSpan(first, Style.Plain),
                new TextSpan(second, Style.Plain.With(TextDecoration.Bold)),
                new TextSpan(" tail", Style.Plain)
            });
            StringTerminalWriter writer = new StringTerminalWriter();
            using (ITerminalOutput output = inline ? (ITerminalOutput)new InlineOutput(writer, Profile.WithColorDepth(ColorDepth.None), false)
                : new VtOutput(writer, Profile.WithColorDepth(ColorDepth.None), false)) {
                output.WriteLine(line);
            }
            Assert.Equal(first + second + " tail\r\n", writer.ToString().Replace("\u001b[K", string.Empty));
        }

        private static PresenterContext Context(TerminalProfile profile) => new PresenterContext(new RenderContext(profile, Theme.Dark));

        private static string Encode(CellBuffer buffer, TerminalProfile profile, bool inline) {
            StringTerminalWriter writer = new StringTerminalWriter();
            using (ITerminalOutput output = inline ? (ITerminalOutput)new InlineOutput(writer, profile, false) : new VtOutput(writer, profile, false)) {
                output.WriteBlock(buffer);
            }
            return writer.ToString();
        }
    }
}
