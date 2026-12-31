using System;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Help;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Interactive {
    // The document viewer WidgetPager opens for Markdown with headings and for command help, driven through its input.
    [Collection("Live sessions")]
    public sealed class DocumentViewerTests {
        private static readonly RenderContext Context = new RenderContext(TerminalProfile.Fixed(100, 30), Theme.Dark);

        [Theory]
        [InlineData(GlyphTier.Ascii)]
        [InlineData(GlyphTier.Basic)]
        [InlineData(GlyphTier.Full)]
        public void LongMarkdownWithHeadingsOpensTheViewerAtEveryGlyphTier(GlyphTier tier) {
            RecordingSurface surface = new RecordingSurface(100, 24, false);
            InteractiveOptions options = PromptHarness.Options("Down*30 Escape", surface, tier);
            Assert.True(PromptHarness.Guard(surface, () => WidgetPager.TryShow(Guide(), "Guide", options)));
            string first = surface.Frames.First().ToPlainText();
            string scrolled = surface.Frames.Last().ToPlainText();
            // The outline lists the headings beside the text, and the pinned row names the section being read.
            int divider = Divider(first);
            Assert.Equal(new[] { "Guide", "Install", "Windows", "Usage" }, Rows(first).Skip(1).Take(4).Select(row => row.Substring(1, divider - 1).Trim()));
            Assert.StartsWith("Guide " + (tier == GlyphTier.Ascii ? ">" : "›") + " Install", Pinned(scrolled));
            if (tier == GlyphTier.Ascii) { Assert.All(surface.Frames, frame => Assert.True(frame.ToPlainText().All(c => c < 128), frame.ToPlainText())); }
        }

        [Fact]
        public void OutlineFollowsTheReadingPositionAndJumpsOnEnterAndClick() {
            DocumentView view = View(Guide());
            Draw(view);
            for (int i = 0; i < 50; i++) { Press(view, ConsoleKey.DownArrow); }
            Assert.Equal("Windows", Selected(Draw(view)));

            Press(view, ConsoleKey.Tab);
            Press(view, ConsoleKey.DownArrow);
            Press(view, ConsoleKey.Enter);
            string usage = Draw(view);
            Assert.StartsWith("Guide › Usage", Pinned(usage));

            int install = Rows(usage).ToList().FindIndex(row => row.StartsWith("    Install", StringComparison.Ordinal));
            Click(view, 6, install);
            Assert.StartsWith("Guide › Install", Pinned(Draw(view)));
        }

        [Fact]
        public void DividerDragAndResizeKeysWidenTheOutline() {
            DocumentView view = View(Guide());
            int start = Divider(Draw(view));
            view.Handle(InputEvent.Pointer(start, 5, MouseAction.Down, button: 1));
            view.Handle(InputEvent.Pointer(40, 5, MouseAction.Move, heldButtons: 1));
            view.Handle(InputEvent.Pointer(40, 5, MouseAction.Up, button: 1));
            Assert.Equal(40, Divider(Draw(view)));
            Press(view, ConsoleKey.LeftArrow, KeyModifiers.Control | KeyModifiers.Shift);
            Assert.True(Divider(Draw(view)) < 40);
        }

        [Fact]
        public void HeadingsFoldFromTheKeyboardAndOnAClick() {
            DocumentView view = View(Guide());
            Draw(view);
            for (int i = 0; i < 4; i++) { Press(view, ConsoleKey.DownArrow); }
            Assert.StartsWith("Guide › Install", Pinned(Draw(view)));
            Press(view, ConsoleKey.Enter);
            string folded = Draw(view);
            Assert.Contains("▸ Install", folded);
            Assert.DoesNotContain("install line 3", folded);

            int heading = Rows(folded).ToList().FindIndex(row => row.Contains("▸ Install"));
            Click(view, Divider(folded) + 6, heading);
            Assert.Contains("install line 3", Draw(view));
        }

        [Fact]
        public void HelpShowsTheHeaderCardAndStartsParametersAndExamplesFolded() {
            DocumentView view = View(Help());
            string overview = Draw(view);
            Assert.Contains("Get-Thing", overview); Assert.Contains("Demo", overview); Assert.Contains("v1.2.0", overview); Assert.Contains("-WhatIf", overview);
            Assert.Contains("Gets things from a store.", overview);
            Assert.Contains("Overview  Parameters  Examples  Related", overview);

            Type(view, "2");
            string parameters = Draw(view);
            Assert.Contains("▸ -Path  <string[]>  required  default .  Where things are.", parameters);
            Assert.DoesNotContain("Position:", parameters);
            Type(view, "3");
            string examples = Draw(view);
            Assert.Contains("▸ 1. List things  Get-Thing -Path .", examples);
            Assert.DoesNotContain("Lists every thing", examples);
        }

        [Fact]
        public void TabsSwitchWithNumberKeysTheFocusedStripAndAClick() {
            DocumentView view = View(Help());
            Draw(view);
            Type(view, "4");
            Assert.Contains("Get-Other", Draw(view));

            Press(view, ConsoleKey.Tab);
            Press(view, ConsoleKey.RightArrow);
            string overview = Draw(view);
            Assert.Contains("Syntax", Pinned(overview));
            Assert.Contains("←→ tabs", overview);

            string[] rows = Rows(overview);
            int strip = Array.FindIndex(rows, row => row.Contains(" Examples "));
            Click(view, rows[strip].IndexOf("Examples", StringComparison.Ordinal), strip);
            Assert.Contains("1. List things", Draw(view));
        }

        [Fact]
        public void FindOpensAFoldedSectionHoldingTheMatch() {
            DocumentView view = View(Help());
            Draw(view);
            Type(view, "3/every thing");
            string found = Draw(view);
            Assert.Contains("▾ 1. List things", found);
            Assert.Contains("Lists every thing", found);
            Assert.Contains("1 of 1", found);
            Assert.Contains("▸ 2. Remove a thing", found);
        }

        [Fact]
        public void FindStepsThroughSeveralMatchesOnScreenAcrossRedraws() {
            DocumentView view = View(Guide());
            Draw(view);
            Type(view, "/install line");
            CellBuffer first = DrawFrame(view);
            Assert.Contains("1 of 20", first.ToPlainText());
            int top = CurrentMatchRow(first);
            Assert.True(top > 0, first.ToPlainText());

            // Each step is drawn before the next; the match moved to must survive the redraw.
            Press(view, ConsoleKey.Enter);
            CellBuffer second = DrawFrame(view);
            Assert.Contains("2 of 20", second.ToPlainText());
            Assert.Contains("2 of 20", Draw(view));
            Press(view, ConsoleKey.Enter);
            Assert.Contains("3 of 20", Draw(view));
            Press(view, ConsoleKey.Enter, KeyModifiers.Shift);
            CellBuffer back = DrawFrame(view);
            Assert.Contains("2 of 20", back.ToPlainText());
            Assert.Equal(CurrentMatchRow(second), CurrentMatchRow(back));
            Assert.True(CurrentMatchRow(second) > top);

            // With the bar closed, n and N keep moving from the same match.
            Press(view, ConsoleKey.Escape);
            Draw(view);
            Type(view, "n");
            Draw(view);
            Type(view, "n");
            int fourth = CurrentMatchRow(DrawFrame(view));
            Type(view, "N");
            Assert.True(CurrentMatchRow(DrawFrame(view)) < fourth);
            Assert.Equal(CurrentMatchRow(DrawFrame(view)), CurrentMatchRow(DrawFrame(view)));
        }
        [Fact]
        public void RelativeDocumentLinksOpenTheRequestedSectionAndBackReturnsToTheOrigin() {
            var start = new MarkdownView().Heading(RichText.Plain("Start"))
                .Paragraph(new RichTextBuilder().AppendLink("Read the manual", "./guide.md#install").Build());
            start.OpenDocument = path => path == "./guide.md" ? Guide() : null;
            DocumentView view = View(start);
            Assert.Contains("Read the manual", Draw(view));
            Type(view, "]");
            Draw(view);
            Press(view, ConsoleKey.Enter);
            Assert.Equal("Guide › Install", Pinned(Draw(view)).Trim());
            Press(view, ConsoleKey.LeftArrow, KeyModifiers.Alt);
            Assert.Contains("Read the manual", Draw(view));
            Press(view, ConsoleKey.RightArrow, KeyModifiers.Alt);
            Assert.Contains("install line", Draw(view));
        }

        [Fact]
        public void OversizeLinkedDocumentLeavesThePageAndItsBackHistoryIntact() {
            var home = new MarkdownView().Heading(RichText.Plain("Home"))
                .Paragraph(new RichTextBuilder().AppendLink("Read the manual", "guide.md").Build());
            var guide = new MarkdownView().Heading(RichText.Plain("Guide"))
                .Paragraph(new RichTextBuilder().AppendLink("Open appendix", "large.md").Build())
                .Heading(RichText.Plain("Notes"), 2);
            // The guide has an outline, but the appendix gets the full width and exceeds the cell limit.
            var appendix = new MarkdownView().Heading(RichText.Plain("Appendix")).Code(new string('\n', 9000) + "last");
            home.OpenDocument = _ => guide;
            guide.OpenDocument = _ => appendix;
            appendix.OpenDocument = _ => null;
            DocumentView view = View(home);
            void FollowFirstLink() {
                Draw(view, 500);
                Type(view, "]");
                Draw(view, 500);
                Press(view, ConsoleKey.Enter);
            }
            FollowFirstLink();
            FollowFirstLink();
            Assert.Contains("Open appendix", Draw(view, 500));
            Assert.Equal("Cannot open large.md", view.CurrentToast?.Text);
            Press(view, ConsoleKey.LeftArrow, KeyModifiers.Alt);
            Assert.Contains("Read the manual", Draw(view, 500));
        }

        [Theory]
        [InlineData("caf%C3%A9")]
        [InlineData("café")]
        public void LinkedUnicodeHeadingAcceptsLiteralAndEncodedFragments(string fragment) {
            var home = new MarkdownView().Heading(RichText.Plain("Home"))
                .Paragraph(new RichTextBuilder().AppendLink("Read the manual", "guide.md#" + fragment).Build());
            home.OpenDocument = _ => new MarkdownView().Heading(RichText.Plain("Guide"))
                .Heading(RichText.Plain("Café"), 2).Paragraph(RichText.Plain("Details"));
            DocumentView view = View(home);
            Draw(view);
            Type(view, "]");
            Draw(view);
            Press(view, ConsoleKey.Enter);
            Assert.Equal("Guide › Café", Pinned(Draw(view)).Trim());
        }

        [Fact]
        public void AnchorLinksAreFoundFollowedAndRetracedWithBackAndForward() {
            DocumentView view = View(Guide());
            Draw(view);
            Press(view, ConsoleKey.End);
            Type(view, "]");
            CellBuffer selected = DrawFrame(view);
            string before = selected.ToPlainText();
            // The anchor is a link the viewer found: ] selects it, drawn reversed, without a printed (#install) target.
            int row = Rows(before).ToList().FindIndex(line => line.Contains("Go to Install"));
            Assert.True(row >= 0, before);
            Assert.DoesNotContain("#install", before);
            int column = Rows(before)[row].IndexOf("Install", StringComparison.Ordinal);
            Assert.True((selected[column, row].Style.Decoration & TextDecoration.Reverse) != 0);

            Press(view, ConsoleKey.Enter);
            string followed = Draw(view);
            Assert.Equal("Guide › Install", Pinned(followed).Trim());
            Assert.DoesNotContain("Go to Install", followed);

            Press(view, ConsoleKey.LeftArrow, KeyModifiers.Alt);
            Assert.Equal(before, Draw(view));
            Press(view, ConsoleKey.RightArrow, KeyModifiers.Alt);
            Assert.Equal(followed, Draw(view));

            Press(view, ConsoleKey.LeftArrow, KeyModifiers.Alt);
            Click(view, column, row);
            Assert.Equal("Guide › Install", Pinned(Draw(view)).Trim());
        }

        [Fact]
        public void OutlineKeepsItsSelectionAcrossFramesSoEnterOpensTheChosenEntry() {
            // Real frames bring a new render context each time; the outline must not reset between keys.
            RecordingSurface surface = new RecordingSurface(100, 24, false);
            InteractiveOptions options = PromptHarness.Options("Tab Down Enter Escape", surface);
            Assert.True(PromptHarness.Guard(surface, () => WidgetPager.TryShow(Guide(), "Guide", options)));
            Assert.Contains(surface.Frames, frame => Pinned(frame.ToPlainText()).Trim() == "Guide › Install");
        }

        [Fact]
        public void ClickingAnOutlineEntryKeepsTheKeysInTheOutline() {
            DocumentView view = View(Guide());
            string first = Draw(view);
            int install = Rows(first).ToList().FindIndex(row => row.StartsWith("    Install", StringComparison.Ordinal));
            Click(view, 6, install);
            Assert.Equal("Guide › Install", Pinned(Draw(view)).Trim());
            Press(view, ConsoleKey.DownArrow);
            Press(view, ConsoleKey.Enter);
            Assert.Equal("Guide › Install › Windows", Pinned(Draw(view)).Trim());
        }

        [Fact]
        public void TheWheelScrollsALongOutline() {
            var long_ = new MarkdownView();
            for (int i = 1; i <= 30; i++) {
                long_.Heading(RichText.Plain("Section " + i), 2);
                long_.Paragraph(RichText.Plain("text " + i));
            }
            DocumentView view = View(long_);
            string before = Draw(view, 100, 10);
            Assert.Contains("Section 1", Rows(before)[1].Substring(0, Divider(before)));
            view.Handle(InputEvent.Pointer(4, 3, MouseAction.Wheel, wheelDelta: -1));
            string after = Draw(view, 100, 10);
            Assert.DoesNotContain("Section 1 ", Rows(after)[1].Substring(0, Divider(after)) + " ");
            Assert.Contains("Section 4", Rows(after)[1].Substring(0, Divider(after)));
        }
        [Fact]
        public void RelatedCommandsOpenTheirOwnHelpAndBackReturns() {
            string? opened = null;
            DocumentView view = View(Help(), name => { opened = name; return new HelpView(new HelpTopic(name) { Synopsis = "The other command." }); });
            Draw(view);
            Type(view, "4]");
            Press(view, ConsoleKey.Enter);
            string other = Draw(view);
            Assert.Equal("Get-Other", opened);
            Assert.Contains("The other command.", other);
            Assert.Contains("back/forward", other);

            Press(view, ConsoleKey.Backspace);
            Assert.Contains("https://example.com/other", Draw(view));
        }

        [Fact]
        public void PaletteListsSectionsAndParametersAndOpensTheChosenOne() {
            DocumentView view = View(Help());
            Draw(view);
            Press(view, ConsoleKey.K, KeyModifiers.Control);
            string palette = Draw(view);
            Assert.Contains("-Path", palette); Assert.Contains("Parameter", palette); Assert.Contains("Syntax", palette);
            Type(view, "-Force");
            Assert.Contains("Includes hidden things.", Draw(view));
            Press(view, ConsoleKey.Enter);
            string chosen = Draw(view);
            Assert.StartsWith("Parameters › -Force", Pinned(chosen));
            Assert.Contains("Position: named", chosen);
        }

        [Fact]
        public void TabStripIsAFocusStopThatSwitchesTabsWithArrowsAndNumberKeys() {
            var first = new TextInput("First");
            var tabs = new Tabs().Add("General", first).Add("Advanced", new TextInput("Second")).Add("Logging", TextBlock.Plain("log output"));
            using var app = new AppController(tabs, new AppState(), Context, 60);
            app.PrepareFrame(80, 12);
            Assert.Same(first, app.Focus.Current);
            Assert.Contains("ctrl+pgup/pgdn tabs", app.PrepareFrame(160, 12).ToPlainText());

            app.Handle(InputEvent.Press(ConsoleKey.Tab, KeyModifiers.Shift), true); app.Refresh(null);
            string strip = app.PrepareFrame(80, 12).ToPlainText();
            Assert.Contains("←→ tabs", strip); Assert.Contains("1-3 open tab", strip);
            app.Handle(InputEvent.Press(ConsoleKey.RightArrow), true); app.Refresh(null);
            Assert.Equal(1, tabs.SelectedIndex);
            app.Handle(InputEvent.Character('3'), true); app.Refresh(null);
            Assert.Equal(2, tabs.SelectedIndex);
            Assert.Contains("log output", app.PrepareFrame(80, 12).ToPlainText());
        }

        [Fact]
        public void NarrowTabStripScrollsToKeepTheActiveLabelInView() {
            var tabs = new Tabs().Add("General", TextBlock.Plain("a")).Add("Advanced settings", TextBlock.Plain("b")).Add("Logging", TextBlock.Plain("c"));
            var context = new RenderContext(TerminalProfile.Fixed(24, 4, ColorDepth.None, GlyphTier.Ascii), Theme.Dark);
            tabs.SelectedIndex = 2;
            string[] rows = FrameComposer.Compose(tabs, 24, 4, context).ToPlainText().Split('\n');
            Assert.StartsWith("<", rows[0]);
            int at = rows[0].IndexOf(" Logging", StringComparison.Ordinal);
            Assert.Equal(1, at);
            Assert.Equal("=========", rows[1].Substring(at, 9));
        }

        [Fact]
        public void NamedTabOpensAnotherDocumentAndReportsItsSectionBeforeRedraw() {
            var start = new MarkdownView().Heading(RichText.Plain("Start"))
                .Paragraph(new RichTextBuilder().AppendLink("Read the manual", "guide.md").Build());
            start.OpenDocument = path => path == "guide.md" ? Guide() : null;
            var viewer = new DocumentViewer("manual", new[] { new DocumentViewerPart("Overview", start) }) { Height = 14 };
            using var app = new AppController(new Rows(viewer), new AppState(), Context, 60);
            app.PrepareFrame(100, 24);
            app.Refresh(null);
            app.Handle(InputEvent.Character(']'), true);
            app.PrepareFrame(100, 24);
            app.Handle(InputEvent.Press(ConsoleKey.Enter), true);
            Assert.Equal("Guide", viewer.SectionTitle);
            Assert.Contains("Read this first.", app.PrepareFrame(100, 24).ToPlainText());
        }

        [Fact]
        public void EmbeddedViewerFollowsLinksAcrossTabsAndLeavesAppFocusTraversalAvailable() {
            var quickStart = new MarkdownView()
                .Heading(RichText.Plain("Welcome"))
                .Paragraph(new RichTextBuilder().AppendLink("Install steps", "#install").Build());
            var viewer = new DocumentViewer("runbook", new[] {
                new DocumentViewerPart("Overview", quickStart), new DocumentViewerPart("Procedures", Guide())
            }) { Height = 14 };
            var changes = new System.Collections.Generic.List<object?>();
            viewer.Changed += (_, change) => changes.Add(change.Value);
            var next = new TextInput("Endpoint");
            var state = new AppState();
            using var app = new AppController(new Rows(viewer, next), state, Context, 60);

            string Send(InputEvent input) {
                app.Handle(input, true);
                app.Refresh(null);
                return app.PrepareFrame(100, 24).ToPlainText();
            }

            app.PrepareFrame(100, 24);
            app.Refresh(null);
            Assert.Contains("search", app.PrepareFrame(100, 24).ToPlainText());
            Assert.Equal("Welcome", state["runbook"]);
            Send(InputEvent.Character(']'));
            string installed = Send(InputEvent.Press(ConsoleKey.Enter));
            Assert.Contains("Procedures › Guide › Install", installed);
            Assert.Equal("Install", state["runbook"]);
            Send(InputEvent.Press(ConsoleKey.LeftArrow, KeyModifiers.Alt));
            Assert.Equal("Welcome", state["runbook"]);
            Send(InputEvent.Press(ConsoleKey.RightArrow, KeyModifiers.Alt));
            Assert.Equal("Install", state["runbook"]);
            Assert.Contains("alt+↑↓ switch pane", installed);
            Send(InputEvent.Press(ConsoleKey.DownArrow, KeyModifiers.Alt));
            Assert.Same(viewer, app.Focus.Current);
            Send(InputEvent.Press(ConsoleKey.Tab));
            Assert.Same(next, app.Focus.Current);
            Assert.Equal(new object?[] { "Install", "Welcome", "Install" }, changes);

            Send(InputEvent.Press(ConsoleKey.Tab, KeyModifiers.Shift));
            Send(InputEvent.Press(ConsoleKey.UpArrow, KeyModifiers.Alt));
            Send(InputEvent.Press(ConsoleKey.End));
            string? lastHeading = viewer.SectionTitle;
            Assert.NotEqual("Install", lastHeading);
            Send(InputEvent.Press(ConsoleKey.LeftArrow, KeyModifiers.Alt));
            Assert.Equal("Welcome", viewer.SectionTitle);
            Send(InputEvent.Character('2'));
            Assert.Equal(lastHeading, viewer.SectionTitle);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void LinksPreferTheirOwnTabWhenHeadingsHaveTheSameAnchor(bool embedded) {
            var first = new MarkdownView().Heading(RichText.Plain("Setup"));
            var second = new MarkdownView()
                .Heading(RichText.Plain("Overview"))
                .Paragraph(new RichTextBuilder().AppendLink("Local setup", "#setup").Build())
                .Heading(RichText.Plain("Setup"), 2);
            if (!embedded) {
                var model = new DocumentModel("Runbook");
                model.Parts.Add(DocumentModel.From(first, "Server", Context, false)!.Parts[0]);
                model.Parts.Add(DocumentModel.From(second, "Client", Context, false)!.Parts[0]);
                var pager = new DocumentView(first, "Runbook", model, PromptLabels.Default);
                Draw(pager);
                Type(pager, "2");
                Draw(pager);
                Type(pager, "]");
                Press(pager, ConsoleKey.Enter);
                Assert.Contains("Client › Overview › Setup", Draw(pager));
                return;
            }
            var viewer = new DocumentViewer("doc", new[] {
                new DocumentViewerPart("Server", first), new DocumentViewerPart("Client", second)
            });
            using var app = new AppController(viewer, new AppState(), Context, 60);
            app.PrepareFrame(100, 24);
            app.Handle(InputEvent.Character('2'), true);
            app.PrepareFrame(100, 24);
            app.Handle(InputEvent.Character(']'), true);
            app.Handle(InputEvent.Press(ConsoleKey.Enter), true);
            string frame = app.PrepareFrame(100, 24).ToPlainText();
            Assert.Contains("Client › Overview › Setup", frame);
            Assert.Equal("Setup", viewer.SectionTitle);
        }

        [Fact]
        public void EmbeddedFindKeepsControlFAndUsesThreeEscapesToExit() {
            var viewer = new DocumentViewer("Runbook", Guide());
            var state = new AppState();
            var options = new ConsoleAppOptions();
            int appSearches = 0;
            var controlF = new KeyChord(ConsoleKey.F, KeyModifiers.Control);
            options.KeyBindings.Add(new KeyBinding("App search", () => appSearches++, controlF));
            using var app = new AppController(viewer, state, Context, 60, options);
            app.PrepareFrame(100, 24);

            SendEmbedded(app, InputEvent.Character('/'));
            Assert.Contains("of 20", SendEmbedded(app, InputEvent.Paste("windows line")));
            Assert.Contains("of 20", SendEmbedded(app, InputEvent.Press(ConsoleKey.F, KeyModifiers.Control)));
            Assert.Equal(0, appSearches);
            Assert.DoesNotContain("of 20", SendEmbedded(app, InputEvent.Press(ConsoleKey.Escape)));
            Assert.False(state.ExitRequested);
            Assert.Contains("of 20", SendEmbedded(app, InputEvent.Character('/')));
            SendEmbedded(app, InputEvent.Press(ConsoleKey.Escape));
            SendEmbedded(app, InputEvent.Press(ConsoleKey.Escape));
            Assert.False(state.ExitRequested);
            Assert.DoesNotContain("of 20", SendEmbedded(app, InputEvent.Character('/')));
            SendEmbedded(app, InputEvent.Paste("install line"));
            SendEmbedded(app, InputEvent.Press(ConsoleKey.Escape));
            SendEmbedded(app, InputEvent.Press(ConsoleKey.Escape));
            SendEmbedded(app, InputEvent.Press(ConsoleKey.Escape));
            Assert.True(state.ExitRequested);
        }

        [Fact]
        public void TabReturnsToTheEmbeddedViewerWithItsFindBarClosed() {
            var viewer = new DocumentViewer("Runbook", Guide()) { Height = 14 };
            var next = new TextInput("Endpoint");
            using var app = new AppController(new Rows(viewer, next), new AppState(), Context, 60);
            app.PrepareFrame(100, 24);

            SendEmbedded(app, InputEvent.Character('/'));
            Assert.Contains("of 20", SendEmbedded(app, InputEvent.Paste("windows line")));
            SendEmbedded(app, InputEvent.Press(ConsoleKey.Tab));
            Assert.Same(next, app.Focus.Current);
            string returned = SendEmbedded(app, InputEvent.Press(ConsoleKey.Tab, KeyModifiers.Shift));
            Assert.Same(viewer, app.Focus.Current);
            Assert.DoesNotContain("of 20", returned);
            Assert.Contains("of 20", SendEmbedded(app, InputEvent.Character('/')));
        }

        [Fact]
        public void EmbeddedWheelUsesTheTextPaneAndLeavesTheTabStripAlone() {
            var viewer = new DocumentViewer("Runbook", new[] {
                new DocumentViewerPart("Procedures", Guide()),
                new DocumentViewerPart("Notes", TextBlock.Plain("Small print"))
            });
            using var app = new AppController(viewer, new AppState(), Context, 60);
            string initial = app.PrepareFrame(100, 24).ToPlainText();
            string[] rows = Rows(initial);
            int strip = Array.FindIndex(rows, row => row.Contains("Procedures") && row.Contains("Notes"));
            int body = Array.FindIndex(rows, row => row.Contains("Read this first."));
            Assert.True(strip >= 0);
            Assert.True(body > strip);

            string outside = SendEmbedded(app, InputEvent.Pointer(25, strip, MouseAction.Wheel, wheelDelta: -120));
            Assert.Contains("Read this first.", outside);
            Assert.Equal("Guide", viewer.SectionTitle);
            int column = rows[body].IndexOf("Read this first.", StringComparison.Ordinal);
            string inside = SendEmbedded(app, InputEvent.Pointer(column, body, MouseAction.Wheel, wheelDelta: -120));
            Assert.DoesNotContain("Read this first.", inside);
            Assert.Equal("Install", viewer.SectionTitle);
        }

        [Fact]
        public void ADialogClosesFindAndReturnsFocusToTheViewer() {
            var viewer = new DocumentViewer("Runbook", Guide());
            var dialogs = new AppDialogs();
            var options = new ConsoleAppOptions { Dialogs = dialogs };
            options.KeyBindings.Add(new KeyBinding("Options", () =>
                dialogs.Show(new FormDialog<bool>("Options", TextBlock.Plain("Dialog body"), _ => true), _ => { }),
                new KeyChord(ConsoleKey.F2)));
            using var app = new AppController(viewer, new AppState(), Context, 60, options);
            app.PrepareFrame(100, 24);

            SendEmbedded(app, InputEvent.Character('/'));
            Assert.Contains("of 20", SendEmbedded(app, InputEvent.Paste("windows line")));
            Assert.Contains("Dialog body", SendEmbedded(app, InputEvent.Press(ConsoleKey.F2)));
            Assert.DoesNotContain("of 20", SendEmbedded(app, InputEvent.Press(ConsoleKey.Escape)));
            Assert.Same(viewer, app.Focus.Current);
        }

        [Fact]
        public void SnapshotBindingsUseTheHeadingFromTheInitialLayout() {
            var topic = new HelpTopic(string.Empty);
            topic.Examples.Add(new HelpExample("Deploy", "Invoke-Deploy"));
            var viewer = new DocumentViewer("Runbook", new HelpView(topic));
            topic.Examples[0] = new HelpExample("Roll back", "Undo-Deploy");

            var summary = new AppBinding(state => TextBlock.Plain("Reading: " + state.Get<string>("Runbook")));
            ConsoleAppOptions options = App.AppTestHarness.Options("Escape", out ScreenCapture capture);
            options.Interactive!.Mode = InteractionMode.Snapshot;
            AppState state = ConsoleApp.Run(new Rows(viewer, summary), options: options);
            Assert.Equal("1. Roll back", state["Runbook"]);
            Assert.Contains("Reading: 1. Roll back", Assert.Single(capture.Frames).ToPlainText());
        }

        [Fact]
        public void ADialogAcceptsTheHeadingItIsDisplayingAfterARebuild() {
            var topic = new HelpTopic(string.Empty);
            topic.Examples.Add(new HelpExample("Deploy", "Invoke-Deploy"));
            var viewer = new DocumentViewer("Runbook", new HelpView(topic));
            var dialog = new FormDialog<string>("Runbook", viewer, state => state.Get<string>("Runbook"));
            var dialogs = new AppDialogs();
            DialogResult<string>? result = null;
            var options = new ConsoleAppOptions { Dialogs = dialogs };
            options.KeyBindings.Add(new KeyBinding("Read", () => dialogs.Show(dialog, answer => result = answer), new KeyChord(ConsoleKey.F2)));
            using var app = new AppController(new TextInput("Endpoint"), new AppState(), Context, 60, options);

            app.PrepareFrame(100, 24);
            Assert.Contains("1. Deploy", SendEmbedded(app, InputEvent.Press(ConsoleKey.F2)));
            topic.Examples[0] = new HelpExample("Roll back", "Undo-Deploy");
            var context = new RenderContext(Context.Profile, Theme.Light);
            Assert.Contains("1. Roll back", FrameComposer.Compose(app.Root, 100, 24, context).ToPlainText());
            app.Handle(InputEvent.Press(ConsoleKey.Enter, KeyModifiers.Control), true);

            Assert.NotNull(result);
            Assert.Equal("1. Roll back", result!.Value);
        }

        [Fact]
        public void AModelRebuildPublishesTheHeadingOnTheAppThread() {
            var topic = new HelpTopic(string.Empty);
            topic.Examples.Add(new HelpExample("Deploy", "Invoke-Deploy"));
            var viewer = new DocumentViewer("Runbook", new HelpView(topic));
            var state = new AppState();
            var changes = new System.Collections.Generic.List<object?>();
            viewer.Changed += (_, change) => changes.Add(change.Value);
            using var app = new AppController(viewer, state, Context, 60);
            app.PrepareFrame(100, 24);
            Assert.Equal("1. Deploy", state["Runbook"]);

            // A new theme rebuilds the model on the renderer. Only the app dispatch publishes values.
            topic.Examples[0] = new HelpExample("Roll back", "Undo-Deploy");
            var context = new RenderContext(Context.Profile, Theme.Light);
            string rebuilt = FrameComposer.Compose(app.Root, 100, 24, context).ToPlainText();
            Assert.Contains("1. Roll back", rebuilt);
            Assert.Equal("1. Roll back", viewer.SectionTitle);
            Assert.Empty(changes);
            app.Refresh(null);
            Assert.Equal("1. Roll back", viewer.CurrentValue);
            Assert.Equal("1. Roll back", state["Runbook"]);
            Assert.Equal(new object?[] { "1. Roll back" }, changes);
        }

        [Theory]
        [InlineData("")]
        [InlineData("  ")]
        public void DocumentPartsRequireANonBlankTitle(string title) {
            Assert.Throws<ArgumentException>("title", () => new DocumentViewerPart(title, TextBlock.Plain("Notes")));
        }

        private static string SendEmbedded(AppController app, InputEvent input) {
            app.Handle(input, true);
            app.Refresh(null);
            return app.PrepareFrame(100, 24).ToPlainText();
        }

        [Fact]
        public void GrowingAndShrinkingTheEmbeddedViewportKeepTheCurrentSectionAcrossTabs() {
            var widget = new MarkdownView().Heading(RichText.Plain("Start"));
            for (int i = 0; i < 10; i++) { widget.Paragraph(RichText.Plain("Setup step " + i)); }
            widget.Heading(RichText.Plain("Recovery"), 2);
            for (int i = 0; i < 10; i++) { widget.Paragraph(RichText.Plain("Recovery step " + i)); }
            var viewer = new DocumentViewer("doc", new[] {
                new DocumentViewerPart("Overview", new MarkdownView().Heading(RichText.Plain("Summary"))),
                new DocumentViewerPart("Procedures", widget)
            }) { Height = 50 };
            var state = new AppState();
            using var app = new AppController(viewer, state, Context, 60);
            app.PrepareFrame(100, 10);
            app.Handle(InputEvent.Character('2'), true);
            app.PrepareFrame(100, 10);
            app.Handle(InputEvent.Press(ConsoleKey.End), true);
            Assert.Equal("Recovery", state["doc"]);
            app.Handle(InputEvent.Character('1'), true);
            app.Handle(InputEvent.Resized(110, 40), true);
            app.Handle(InputEvent.Character('2'), true);
            string resized = app.PrepareFrame(110, 40).ToPlainText();
            Assert.Contains("Start › Recovery", resized);
            Assert.Equal("Recovery", state["doc"]);
            app.Handle(InputEvent.Resized(110, 10), true);
            string narrowed = app.PrepareFrame(110, 10).ToPlainText();
            Assert.Contains("Start › Recovery", narrowed);
            Assert.Equal("Recovery", state["doc"]);
        }

        // A guide long enough to scroll: Install with a nested Windows section, then Usage with a link back to Install.
        private static MarkdownView Guide() {
            var guide = new MarkdownView();
            guide.Heading(RichText.Plain("Guide"), 1);
            guide.Paragraph(RichText.Plain("Read this first."));
            guide.Heading(RichText.Plain("Install"), 2);
            for (int i = 0; i < 20; i++) { guide.Paragraph(RichText.Plain("install line " + i)); }
            guide.Heading(RichText.Plain("Windows"), 3);
            for (int i = 0; i < 20; i++) { guide.Paragraph(RichText.Plain("windows line " + i)); }
            guide.Heading(RichText.Plain("Usage"), 2);
            guide.Paragraph(new RichTextBuilder().Append("Go to ").AppendLink("Install", "#install").Build());
            return guide;
        }

        private static HelpView Help() {
            var topic = new HelpTopic("Get-Thing") { Synopsis = "Gets things from a store.", Module = "Demo", Version = "1.2.0", SupportsWhatIf = true };
            var syntax = new HelpSyntax("Get-Thing");
            syntax.Parameters.Add(new HelpSyntaxParameter("Path") { Type = "string[]", Required = true });
            topic.Syntax.Add(syntax);
            topic.Description.Add("Reads things.");
            topic.Parameters.Add(new HelpParameter("Path") { Type = "string[]", Required = true, Default = ".", Description = "Where things are.\nWildcards work." });
            topic.Parameters.Add(new HelpParameter("Force") { Description = "Includes hidden things." });
            topic.Examples.Add(new HelpExample("List things", "Get-Thing -Path .") { Remarks = "Lists every thing in the folder." });
            topic.Examples.Add(new HelpExample("Remove a thing", "Get-Thing -Path a | Remove-Thing") { Remarks = "Removes one." });
            topic.Links.Add(new HelpLink("Get-Other", "https://example.com/other"));
            return new HelpView(topic);
        }

        [Theory]
        [InlineData(false, 10)]
        [InlineData(false, 30)]
        [InlineData(true, 10)]
        [InlineData(true, 30)]
        public void MarkdownTitleShowsOnceInLowAndTallViewers(bool empty, int height) {
            var view = new MarkdownView { Title = new TextBlock("TOP") };
            if (!empty) { view.Heading(RichText.Plain("One")).Paragraph(RichText.Plain("text")); }
            view.OpenDocument = _ => null;
            string shown = Draw(View(view), height: height);
            Assert.Equal(2, shown.Split(new[] { "TOP" }, StringSplitOptions.None).Length);
            var embedded = new DocumentViewer("doc", view) { Height = height };
            string frame = FrameComposer.Compose(embedded, 100, height, Context).ToPlainText();
            Assert.Equal(2, frame.Split(new[] { "TOP" }, StringSplitOptions.None).Length);
        }

        [Theory]
        [InlineData(4, "body")]
        [InlineData(5, "body", "one")]
        [InlineData(10, "body", "one", "two")]
        public void LowViewerShowsTheWholeTitleOnlyWhenTheDocumentKeepsARow(int height, params string[] expected) {
            var view = new MarkdownView { Title = new TextBlock("one\ntwo") };
            view.Paragraph(RichText.Plain("body")).Heading(RichText.Plain("Section"));
            string shown = Draw(View(view), height: height);
            Assert.Equal(expected, new[] { "body", "one", "two" }.Where(shown.Contains));
        }

        private static DocumentView View(Layout.IWidget content, Func<string, Layout.IWidget?>? open = null) =>
            new DocumentView(content, "Document", DocumentModel.From(content, "Document", Context, open != null)!, new PromptLabels(), open: open);

        private static string Draw(InteractiveView view, int width = 100, int height = 30) => DrawFrame(view, width, height).ToPlainText();

        private static CellBuffer DrawFrame(InteractiveView view, int width = 100, int height = 30) =>
            FrameComposer.Compose(view.BuildFrame(new ViewFrame(Context, width, height, false, TimeSpan.Zero)), width, height, Context);

        // The row of the current find match, which is drawn reversed (the other matches are underlined).
        private static int CurrentMatchRow(CellBuffer frame) {
            for (int y = 0; y < frame.Height; y++) {
                string row = frame.GetRowText(y);
                int at = row.IndexOf("install line", StringComparison.Ordinal);
                if (at >= 0 && (frame[at, y].Style.Decoration & TextDecoration.Reverse) != 0) { return y; }
            }
            return -1;
        }
        private static string[] Rows(string frame) => frame.Split('\n');

        private static string Row(string frame, string text) => Rows(frame).First(row => row.Contains(text));

        // The divider is the first vertical line of the body.
        private static int Divider(string frame) => Rows(frame).Select(row => row.IndexOfAny(new[] { '│', '|' })).First(at => at > 0);

        // The pinned row is the document pane's first row: the row under the strip (or title) with text after the divider.
        private static string Pinned(string frame) {
            string[] rows = Rows(frame);
            int divider = Divider(frame);
            string row = rows.First(line => line.Length > divider && (line[divider] == '│' || line[divider] == '|'));
            return row.Substring(divider + 1);
        }

        // The outline row marked as the current section.
        private static string Selected(string frame) => Rows(frame).First(row => row.StartsWith("▌", StringComparison.Ordinal) || row.StartsWith("›", StringComparison.Ordinal)).Substring(1, Divider(frame) - 1).Trim();

        private static void Press(InteractiveView view, ConsoleKey key, KeyModifiers modifiers = KeyModifiers.None) => view.Handle(InputEvent.Press(key, modifiers));

        private static void Type(InteractiveView view, string text) { foreach (char c in text) { view.Handle(InputEvent.Character(c)); } }

        private static void Click(InteractiveView view, int column, int row) {
            view.Handle(InputEvent.Pointer(column, row, MouseAction.Down, button: 1));
            view.Handle(InputEvent.Pointer(column, row, MouseAction.Up, button: 1));
        }
    }
}
