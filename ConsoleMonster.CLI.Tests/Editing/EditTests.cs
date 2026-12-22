using System;
using System.IO;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.CLI.Editing;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Styling;
using ConsoleMonster.Tests.FileSystem;
using Xunit;

namespace ConsoleMonster.Tests.Editing {
    public sealed class EditTests {
        private static InputEvent Ctrl(ConsoleKey key) => InputEvent.Press(key, KeyModifiers.Control);

        private static EditView Start(string path) {
            var view = new EditView(new EditFile(path), new PromptLabels());
            using var screen = new RecordingSurface(78, 16, false);
            InteractionLoop.Draw(view, screen, new RenderContext(TerminalProfile.Fixed(78, 16), Theme.Dark), 0, TimeSpan.Zero);
            Assert.Contains(Path.GetFileName(path), screen.LastText());
            return view;
        }

        [Fact]
        public void SaveAndCloseWorksWithFunctionKeysWhenControlSIsUnavailable() {
            using var folder = new TempFolder();
            string path = folder.File("scratch.txt", "hello");
            EditView view = Start(path);
            view.Handle(InputEvent.Paste("a "));
            view.Handle(InputEvent.Press(ConsoleKey.Escape));
            view.Handle(InputEvent.Press(ConsoleKey.F2));
            Assert.True(view.IsDone);
            Assert.Equal("a hello", File.ReadAllText(path));
        }

        [Fact]
        public void JumpCountsLogicalLinesAndAcceptsTheEmptyFinalLine() {
            using var folder = new TempFolder();
            string source = new string('a', 150) + "\nsecond\n";
            string path = folder.File("lines.txt", source);
            EditView view = Start(path);
            view.Handle(Ctrl(ConsoleKey.G));
            view.Handle(InputEvent.Paste("1"));
            view.Handle(InputEvent.Paste("2x"));
            view.Handle(InputEvent.Press(ConsoleKey.Enter));
            view.Handle(InputEvent.Paste("4"));
            view.Handle(InputEvent.Press(ConsoleKey.Enter));
            view.Handle(InputEvent.Character('2'));
            view.Handle(InputEvent.Press(ConsoleKey.Enter));
            view.Handle(InputEvent.Paste("new "));
            view.Handle(Ctrl(ConsoleKey.G));
            view.Handle(InputEvent.Paste("3"));
            view.Handle(InputEvent.Press(ConsoleKey.Enter));
            view.Handle(InputEvent.Paste("last"));
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.Equal(source.Replace("second", "new second") + "last", File.ReadAllText(path));
            Assert.Throws<ArgumentException>(() => new EditView(new EditFile(path), new PromptLabels(), 4));
        }

        [Fact]
        public void SearchAndEditPreserveTabsBomAndLineEndingsThroughUndoAndSave() {
            using var folder = new TempFolder();
            string path = folder.Combine("task.ps1");
            var encoding = new UnicodeEncoding(true, true);
            File.WriteAllText(path, "\tα\r\nbeta →\r\n", encoding);
            EditView view = Start(path);
            view.Handle(Ctrl(ConsoleKey.F));
            view.Handle(InputEvent.Paste("beta"));
            view.Handle(InputEvent.Press(ConsoleKey.Escape));
            view.Handle(InputEvent.Paste("γ\t\n"));
            view.Handle(Ctrl(ConsoleKey.Z));
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.Equal("\tα\r\nbeta →\r\n", File.ReadAllText(path));
            view.Handle(Ctrl(ConsoleKey.Y));
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.False(view.IsDone);
            view.Handle(InputEvent.Press(ConsoleKey.Escape));
            Assert.True(view.IsDone);
            string expected = "\tα\r\nγ\t\r\nbeta →\r\n";
            byte[] expectedBytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(expected)];
            Assert.Equal(expectedBytes, File.ReadAllBytes(path));
        }

        [Fact]
        public void ReplaceUsesTheChosenMatchAndAllIsOneUndoableEdit() {
            using var folder = new TempFolder();
            string path = folder.File("notes.txt", "foo\tFoo\r\nfoo");
            EditView view = Start(path);
            view.Handle(InputEvent.Press(ConsoleKey.F6));
            view.Handle(InputEvent.Paste("foo"));
            view.Handle(InputEvent.Press(ConsoleKey.F3));
            view.Handle(InputEvent.Press(ConsoleKey.Enter));
            view.Handle(InputEvent.Press(ConsoleKey.Enter)); // Empty replacement deletes just the current match.
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.Equal("foo\t\r\nfoo", File.ReadAllText(path));

            view.Handle(Ctrl(ConsoleKey.H));
            view.Handle(InputEvent.Paste("foo"));
            view.Handle(InputEvent.Press(ConsoleKey.Tab));
            view.Handle(InputEvent.Paste("foo$1 "));
            view.Handle(InputEvent.Press(ConsoleKey.F4));
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.Equal("foo$1 \t\r\nfoo$1 ", File.ReadAllText(path));
            view.Handle(Ctrl(ConsoleKey.Z));
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.Equal("foo\t\r\nfoo", File.ReadAllText(path));
            view.Handle(Ctrl(ConsoleKey.Y));
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.Equal("foo$1 \t\r\nfoo$1 ", File.ReadAllText(path));
        }

        [Fact]
        public void OversizedReplaceAllLeavesTheBufferAndPriorUndoIntact() {
            using var folder = new TempFolder();
            string source = new string('a', 1024);
            string path = folder.File("notes.txt", source);
            EditView view = Start(path);
            view.Handle(InputEvent.Character('!'));
            view.Handle(Ctrl(ConsoleKey.H));
            view.Handle(InputEvent.Character('a'));
            view.Handle(InputEvent.Press(ConsoleKey.Enter));
            view.Handle(InputEvent.Paste(new string('b', 257)));
            view.Handle(InputEvent.Press(ConsoleKey.A, KeyModifiers.Alt));
            view.Handle(InputEvent.Press(ConsoleKey.Enter));
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.Contains(new string('b', 257), File.ReadAllText(path));
            view.Handle(Ctrl(ConsoleKey.Z));
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.Equal("!" + source, File.ReadAllText(path));
            view.Handle(Ctrl(ConsoleKey.Z));
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.Equal(source, File.ReadAllText(path));
        }

        [Fact]
        public void RejectedPasteKeepsSelectionAndWordDeletionStopsAtTabs() {
            using var folder = new TempFolder();
            string path = folder.File("row.tsv", "left\tright");
            EditView view = Start(path);
            view.Handle(InputEvent.Press(ConsoleKey.RightArrow, KeyModifiers.Shift));
            view.Handle(InputEvent.Paste("replace\0"));
            Assert.Equal(StatusKind.Fail, view.CurrentToast?.Status);
            view.Handle(InputEvent.Character('L'));
            view.Handle(Ctrl(ConsoleKey.End));
            view.Handle(Ctrl(ConsoleKey.Backspace));
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.Equal("Left\t", File.ReadAllText(path));
        }

        [Fact]
        public void QuittingDirtyEditorRequiresExplicitDiscardOrSave() {
            using var folder = new TempFolder();
            string path = folder.File("draft.txt", "original");
            EditView view = Start(path);
            view.Handle(InputEvent.Paste("edit"));
            view.Handle(Ctrl(ConsoleKey.C));
            Assert.False(view.IsDone);
            view.Handle(InputEvent.Press(ConsoleKey.Escape));
            Assert.False(view.IsDone);
            view.Handle(InputEvent.Press(ConsoleKey.F10));
            view.Handle(Ctrl(ConsoleKey.D));
            Assert.True(view.IsDone);
            Assert.Equal("original", File.ReadAllText(path));
        }

        [Fact]
        public void ConcurrentEditWithSameSizeAndTimestampKeepsBothTheExternalFileAndEditorOpen() {
            using var folder = new TempFolder();
            string path = folder.File("file.txt", "before");
            DateTime stamp = File.GetLastWriteTimeUtc(path);
            EditView view = Start(path);
            File.WriteAllText(path, "change");
            File.SetLastWriteTimeUtc(path, stamp);
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.Equal(StatusKind.Fail, view.CurrentToast?.Status);
            view.Handle(InputEvent.Character('x'));
            view.Handle(InputEvent.Press(ConsoleKey.Escape));
            view.Handle(Ctrl(ConsoleKey.S));
            Assert.False(view.IsDone);
            Assert.Equal(StatusKind.Fail, view.CurrentToast?.Status);
            Assert.Equal("change", File.ReadAllText(path));
            Assert.Single(Directory.GetFiles(folder.Path));
        }

        [Fact]
        public void NewFileCannotOverwriteANameClaimedSinceOpening() {
            using var folder = new TempFolder();
            string path = folder.Combine("new.txt");
            var first = new EditFile(path);
            var second = new EditFile(path);
            Assert.Null(first.Save("one"));
            Assert.ThrowsAny<IOException>(() => second.Save("two"));
            Assert.Null(first.Save("three"));
            Assert.Null(first.Save("four"));
            Assert.Equal(Encoding.UTF8.GetBytes("four"), File.ReadAllBytes(path));
            Assert.Single(Directory.GetFiles(folder.Path));
        }

        [Fact]
        public void ChangedOrUnreadableBackupsProduceWarningsAndAreRetained() {
            using var folder = new TempFolder();
            string backup = folder.File("file.previous", "change");
            var before = Encoding.UTF8.GetBytes("before");
            Assert.Contains(backup, EditFile.CheckBackup(backup, before) ?? "");
            Assert.Equal("change", File.ReadAllText(backup));

            if (!OperatingSystem.IsWindows()) { return; }
            File.WriteAllBytes(backup, before);
            using (var locked = File.Open(backup, FileMode.Open, FileAccess.Read, FileShare.None)) {
                Assert.Contains(backup, EditFile.CheckBackup(backup, before) ?? "");
            }
            Assert.Equal(before, File.ReadAllBytes(backup));
            // A writer that hasn't written yet can still add to the backup, so matching bytes don't make it disposable.
            using (var writer = new FileStream(backup, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) {
                Assert.Contains(backup, EditFile.CheckBackup(backup, before) ?? "");
            }
            Assert.True(File.Exists(backup));
        }

        [Fact]
        public void UnixExchangeRetainsTheVersionPresentAtPublication() {
            if (!(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())) { return; }
            using var folder = new TempFolder();
            string target = folder.File("target", "original");
            string stage = folder.File("stage", "our edit");
            File.Move(folder.File("concurrent", "other edit"), target, true);
            RegularFile.Exchange(stage, target);
            Assert.Equal("our edit", File.ReadAllText(target));
            Assert.Contains(stage, EditFile.CheckBackup(stage, Encoding.UTF8.GetBytes("original")) ?? "");
            Assert.Equal("other edit", File.ReadAllText(stage));
        }

        [Fact]
        public void ReplacingAnExecutableRetainsItsPrivateUnixMode() {
            if (OperatingSystem.IsWindows()) { return; }
            using var folder = new TempFolder();
            string path = folder.File("run.sh");
            const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            File.SetUnixFileMode(path, mode);
            new EditFile(path).Save("updated");
            Assert.Equal(mode, File.GetUnixFileMode(path));
        }

        [Fact]
        public void RefusesInputsThatWouldNotRoundTrip() {
            using var folder = new TempFolder();
            string path = folder.Combine("unsupported");
            foreach (byte[] bytes in new[] { new byte[] { 0xff }, new byte[] { 0 }, Encoding.UTF8.GetBytes("one\rtwo\n"), new byte[EditFile.Limit + 1] }) {
                File.WriteAllBytes(path, bytes);
                Assert.Throws<InvalidDataException>(() => new EditFile(path));
            }
        }
    }
}
