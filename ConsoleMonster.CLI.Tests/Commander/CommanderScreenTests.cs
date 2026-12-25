using System;
using System.IO;
using System.Linq;
using System.Threading;
using ConsoleMonster.Apps.Commander;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Commands;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Output;
using ConsoleMonster.Tests.FileSystem;
using Xunit;

namespace ConsoleMonster.Tests.Apps.Commander {
    public sealed class CommanderScreenTests {
        [Fact]
        public void ListingUsesBothArgumentsAndWritesLiteralNamesWithoutOpeningAnApp() {
            using var temp = new TempFolder();
            temp.File("left/[fail]one.md");
            temp.File("right/two.txt");
            using var text = new StringWriter();
            var cli = new CommandApp("cmon") { FilesCommand.Create() };
            cli.Output = new WriterTarget(text);
            Assert.Equal(0, cli.Run(new[] { "fm", temp.Combine("left"), temp.Combine("right"), "--list" }));
            Assert.Contains("[fail]one.md", text.ToString());
            Assert.Contains("two.txt", text.ToString());
            Assert.DoesNotContain('\u001b', text.ToString());
        }

        [Fact]
        public void NarrowViewFollowsTabAndPreservesMarksWhenWidened() {
            using var session = new Session();
            session.Key(ConsoleKey.DownArrow);
            session.Key(ConsoleKey.Insert);
            Assert.Contains("1 marked", session.Frame(60));
            session.Key(ConsoleKey.Tab);
            string narrow = session.Frame(60);
            Assert.Contains("right.txt", narrow);
            Assert.DoesNotContain("left.txt", narrow);
            string wide = session.Frame(108);
            string header = wide.Split('\n')[0];
            Assert.Contains(Path.DirectorySeparatorChar + "left", header);
            Assert.Contains(Path.DirectorySeparatorChar + "right", header);
            Assert.Contains("left.txt", wide);
            Assert.Contains("right.txt", wide);
            Assert.Contains("1 marked", wide);
        }

        [Fact]
        public void JumpUsesTheActivePanelAndWorksWithoutModifiedEnter() {
            using var session = new Session();
            session.Folder.File("left/child folder/item.txt");
            session.Key(ConsoleKey.G, KeyModifiers.Control);
            session.Paste("child folder");
            session.Key(ConsoleKey.Tab);
            session.Key(ConsoleKey.Enter);
            Assert.False(session.Dialogs.Open);
            Assert.Contains("item.txt", session.Frame());
            Assert.Contains("right.txt", session.Frame());
            session.Key(ConsoleKey.G, KeyModifiers.Control);
            session.Paste("missing");
            session.Key(ConsoleKey.Enter, KeyModifiers.Control);
            Assert.Contains("missing", session.Frame());
            Assert.Contains("item.txt", session.Frame());
        }

        [Fact]
        public void PermanentDeletionDefaultsToCancelAndReturnsToThePanel() {
            using var session = new Session();
            session.Key(ConsoleKey.DownArrow);
            session.Key(ConsoleKey.F8, KeyModifiers.Shift);
            Assert.Contains("Delete permanently", session.Frame());
            session.Key(ConsoleKey.Enter);
            Assert.False(session.Dialogs.Open);
            Assert.True(session.Screen.Supports("copy"));
            Assert.Equal("original", File.ReadAllText(session.Folder.Combine("left", "left.txt")));
        }

        [Fact]
        public void ConfirmationsAndHelpShowWholePathsAndLines() {
            using var session = new Session();
            string name = new string('n', 110) + "-end.txt";
            string source = session.Folder.File("left/" + name);
            string target = session.Folder.Combine("right", name);
            void Shows(params string[] expected) {
                // Long text wraps inside the dialog, so join its rows without borders, padding or the panels behind it.
                string frame = session.Frame();
                string text = string.Concat(frame.Split('\n').Select(line => line.Split('│')).Where(cells => cells.Length >= 5)
                    .Select(cells => string.Concat(cells.Skip(2).SkipLast(2)))).Replace(" ", "");
                foreach (string item in expected) { Assert.True(text.Contains(item.Replace(" ", "")), item + "\n" + frame); }
                Assert.DoesNotContain("Paused", frame);
            }
            session.Screen.Start(ConsoleMonster.FileSystem.FileOperation.DeletePermanently(new[] { source }));
            Shows(source, "[ Delete ]");
            session.Key(ConsoleKey.Escape);
            session.Screen.Start(ConsoleMonster.FileSystem.FileOperation.Move(new[] { source }, session.Folder.Combine("right")));
            session.Key(ConsoleKey.Enter, KeyModifiers.Control);
            Shows(source, target);
            session.Key(ConsoleKey.Escape);
            string[] several = Enumerable.Range(0, 5).Select(index => session.Folder.File("left/" + index + ".txt")).ToArray();
            session.Screen.Start(ConsoleMonster.FileSystem.FileOperation.Move(several, session.Folder.Combine("right")));
            session.Key(ConsoleKey.Enter, KeyModifiers.Control);
            Shows("To folder  " + session.Folder.Combine("right"), several[0], several[4]);
            session.Key(ConsoleKey.Escape);
            string[] wrapped = Enumerable.Range(0, 3).Select(index => session.Folder.Combine("left", new string((char)('a' + index), 230))).ToArray();
            foreach (string path in wrapped) { File.WriteAllText(path, ""); }
            session.Screen.Start(ConsoleMonster.FileSystem.FileOperation.DeletePermanently(wrapped));
            Shows(wrapped[0], "[ Cancel ]");
            session.Key(ConsoleKey.Tab);
            session.Key(ConsoleKey.End);
            Shows(wrapped[2]);
            session.Key(ConsoleKey.Escape);
            session.Key(ConsoleKey.F1);
            Shows("Esc cancels it or stops a transfer after the current file.");
            session.Key(ConsoleKey.Escape);
            Assert.True(File.Exists(source));
        }

        [Fact]
        public void CopyWaitsForConfirmationAndConflictChoiceBeforePublishing() {
            using var session = new Session();
            string existing = session.Folder.File("right/left.txt", "previous");
            session.Key(ConsoleKey.DownArrow);
            session.Key(ConsoleKey.F5);
            session.Key(ConsoleKey.Enter);
            Assert.Contains("Copy (1)", session.Frame());
            Assert.True(session.Screen.Supports("copy"));
            session.Key(ConsoleKey.Enter);
            session.WaitUntil(() => session.Dialogs.Open);
            Assert.Contains("File exists", session.Frame());
            Assert.Equal("previous", File.ReadAllText(existing));
            session.Key(ConsoleKey.DownArrow); // Keep both.
            session.Key(ConsoleKey.Enter);
            session.WaitUntil(() => session.Screen.Supports("quit"));
            Assert.Equal("previous", File.ReadAllText(existing));
            Assert.Equal("original", File.ReadAllText(session.Folder.Combine("right", "left (2).txt")));
            Assert.Contains("left (2).txt", session.Frame());
        }

        [Fact]
        public void EnterAloneFindsACommandAndCreatesAFolder() {
            using var session = new Session();
            session.Key(ConsoleKey.F9);
            session.Type("/New folder");
            session.Key(ConsoleKey.Enter); // The row the search led to, not the next match.
            session.Type("made");
            session.Key(ConsoleKey.Enter);
            Assert.Contains("Create folder", session.Frame());
            session.Key(ConsoleKey.Enter);
            session.WaitUntil(() => session.Screen.Supports("quit"));
            Assert.True(Directory.Exists(session.Folder.Combine("left", "made")));
        }

        [Fact]
        public void AWaitingMoveOpensOnCancelBecauseItsDialogCanInterruptTyping() {
            using var session = new Session();
            string target = session.Folder.Combine("right");
            string waiting = session.Folder.File("left/second.txt", "second");
            session.Folder.File("right/left.txt", "keep");
            void Start(ConsoleMonster.FileSystem.FileOperation operation) {
                session.Screen.Start(operation);
                session.Frame();
                session.Key(ConsoleKey.Enter, processEvents: false);
                session.Key(ConsoleKey.Enter, processEvents: false);
            }
            Start(ConsoleMonster.FileSystem.FileOperation.Copy(new[] { session.Folder.Combine("left", "left.txt") }, target));
            Start(ConsoleMonster.FileSystem.FileOperation.Move(new[] { waiting }, target));
            session.WaitUntil(() => session.Dialogs.Open);
            Assert.Contains("File exists", session.Frame());
            session.Key(ConsoleKey.Enter); // Skip.
            session.WaitUntil(() => session.Dialogs.Open);
            Assert.Contains("Move (1)", session.Frame());
            session.Key(ConsoleKey.Enter);
            Assert.False(session.Dialogs.Open);
            Assert.Equal("second", File.ReadAllText(waiting));
        }

        [Fact]
        public void ClickTargetsThePaintedRowEvenWithPendingNavigation() {
            using var session = new Session();
            for (int i = 0; i < 29; i++) { session.Folder.File($"left/row{i:D2}"); }
            session.Key(ConsoleKey.R, KeyModifiers.Control);
            session.Key(ConsoleKey.End);
            string row = session.Frame().Split('\n')[4].Split("row")[1][..2];
            session.NavigateBeforePaint(ConsoleKey.Home);
            session.Pointer(InputEvent.Mouse(8, 4));
            Assert.Contains(">  row" + row, session.Frame().Split('\n')[4]);
        }

        [Fact]
        public void ClicksSwitchPanelsPreviewAndOpenOnlyTheSelectedFolder() {
            using var session = new Session();
            session.Folder.File("right/sub/file.txt", "a sample");
            session.Key(ConsoleKey.R, KeyModifiers.Control);
            session.Pointer(InputEvent.Mouse(75, 3));
            session.Pointer(InputEvent.Mouse(75, 3, pressed: false));
            session.Pointer(InputEvent.Mouse(75, 3));
            Assert.Contains("file.txt", session.Frame());
            session.Pointer(InputEvent.Pointer(75, 3, MouseAction.Wheel, wheelDelta: -1));
            session.Key(ConsoleKey.P, KeyModifiers.Control);
            session.WaitUntil(() => session.Frame().Contains("a sample"));
            Assert.DoesNotContain("left.txt", session.Frame());
            Assert.Contains("file.txt", session.Frame(60));
            session.Key(ConsoleKey.P, KeyModifiers.Control);
            Assert.Contains("left.txt", session.Frame());
            session.Pointer(InputEvent.Mouse(2, 3));
            Assert.Contains("1 marked", session.Frame());
            session.Pointer(InputEvent.Mouse(2, 25));
            session.Pointer(InputEvent.Mouse(2, 25, pressed: false));
            Assert.Contains("Commander help", session.Frame());
        }

        [Fact]
        public void RestoredStateHasBookmarksAndSeparatePanelHistories() {
            using var temp = new TempFolder();
            string left = temp.Folder("base");
            string right = temp.Folder("other");
            string child = temp.Folder("base/next");
            string path = temp.Combine("panel-state");
            using (var original = new CommanderModel(left, right)) {
                original.Bookmarks.Add(right);
                Assert.True(original.Left.Navigate(child));
                original.State.Save(path);
            }
            using var restored = new CommanderModel(CommanderState.Load(path));
            Assert.Equal(right, Assert.Single(restored.Bookmarks));
            Assert.Equal(child, restored.Left.Folder);
            restored.Left.GoBack();
            Assert.Equal(left, restored.Left.Folder);
            Assert.False(restored.Right.CanGoBack);
        }

        [Fact]
        public void ConfirmedTransfersRunInOrderAndAWaitingCopyCanBeRemoved() {
            using var session = new Session();
            string target = session.Folder.Combine("right");
            string existing = session.Folder.File("right/left.txt", "keep");
            void Copy(string name) {
                session.Screen.Start(ConsoleMonster.FileSystem.FileOperation.Copy(
                    new[] { session.Folder.Combine("left", name) }, target));
                session.Frame();
                session.Key(ConsoleKey.Enter, KeyModifiers.Control, false);
                session.Key(ConsoleKey.Enter, KeyModifiers.Control, false);
            }
            session.Folder.File("left/second.txt", "second");
            session.Folder.File("left/third.txt", "third");
            // Leave the active transfer waiting for its conflict decision while adding two more.
            Copy("left.txt");
            Copy("second.txt");
            Copy("third.txt");
            session.Key(ConsoleKey.Q, KeyModifiers.Alt, false);
            Assert.Contains("Cancel a transfer", session.Frame());
            session.Key(ConsoleKey.DownArrow, processEvents: false);
            session.Key(ConsoleKey.Enter, KeyModifiers.Control);
            session.WaitUntil(() => session.Dialogs.Open);
            Assert.Contains("File exists", session.Frame());
            session.Key(ConsoleKey.Enter, KeyModifiers.Control); // Skip.
            session.WaitUntil(() => session.Screen.Supports("quit"));
            Assert.Equal("keep", File.ReadAllText(existing));
            Assert.False(File.Exists(Path.Combine(target, "second.txt")));
            Assert.Equal("third", File.ReadAllText(Path.Combine(target, "third.txt")));
        }

        private sealed class Session : IDisposable {
            internal TempFolder Folder { get; } = new TempFolder();
            internal CommanderScreen Screen { get; }
            internal AppDialogs Dialogs { get; }
            private readonly CommanderModel _model;
            private readonly AppController _app;

            internal Session() {
                Folder.File("left/left.txt", "original");
                Folder.File("right/right.txt");
                _model = new CommanderModel(Folder.Combine("left"), Folder.Combine("right"));
                Screen = new CommanderScreen(_model, CancellationToken.None);
                var options = Screen.Options();
                Dialogs = options.Dialogs!;
                _app = new AppController(Screen, new AppState(), Terminal.CreateContext(TerminalProfile.Fixed(120, 26)), 60, options);
                Frame();
            }

            internal string Frame(int width = 120) => _app.PrepareFrame(width, 26).ToPlainText();

            internal void NavigateBeforePaint(ConsoleKey key) => _app.Handle(InputEvent.Press(key), false);

            internal void Pointer(InputEvent input) {
                _app.Handle(input, true);
                _app.Refresh(null, processEvents: true);
                Frame();
            }

            internal void Paste(string text) {
                _app.Handle(InputEvent.Paste(text), false);
                Frame();
            }

            internal void Type(string text) {
                foreach (char letter in text) { _app.Handle(InputEvent.Character(letter), false); }
                Frame();
            }

            internal void Key(ConsoleKey key, KeyModifiers modifiers = KeyModifiers.None, bool processEvents = true) {
                _app.Handle(InputEvent.Press(key, modifiers), false);
                _app.Refresh(null, processEvents);
                Frame();
            }

            internal void WaitUntil(Func<bool> ready) {
                Assert.True(SpinWait.SpinUntil(() => {
                    _app.Refresh(null, processEvents: true);
                    return ready();
                }, TimeSpan.FromSeconds(5)), Frame());
            }

            public void Dispose() {
                _app.Dispose();
                Screen.Dispose();
                _model.Dispose();
                Folder.Dispose();
            }
        }
    }
}
