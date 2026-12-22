using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Apps.Commander;
using ConsoleMonster.FileSystem;
using Xunit;

namespace ConsoleMonster.Tests.FileSystem {
    /// <summary>File operations against names, locks, attributes and streams that only Windows volumes have.</summary>
    public sealed class FileOperationWindowsTests {
        [WindowsTheory]
        [InlineData("report.")]
        [InlineData("report ")]
        [InlineData("nul")]
        [InlineData("con.txt")]
        public async Task NamesThatWindowsTrimsNeverReachTheirNeighbour(string name) {
            using TempFolder temp = new TempFolder();
            string neighbour = temp.File("left/report", "neighbour");
            string exact = Exact(temp.Combine("left", name));
            string right = temp.Folder("right");
            File.WriteAllText(exact, "exact");
            using var panel = new CommanderPanel(temp.Combine("left"));
            string listed = panel.Entries.Single(entry => entry.Name == name).FullPath;
            Assert.Equal("exact", File.ReadAllText(listed)); // Preview, view and edit open this path.

            FileOperationResult copied = await FileOperation.Copy(new[] { temp.Combine("left") }, right).RunAsync();
            Assert.True(copied.Succeeded, string.Join("; ", copied.Errors));
            Assert.Equal("neighbour", File.ReadAllText(temp.Combine("right", "left", "report")));
            Assert.Equal("exact", File.ReadAllText(Exact(temp.Combine("right", "left", name))));

            var trash = new RecordingTrash();
            await FileOperation.Delete(new[] { listed }, new FileOperationOptions { Trash = trash }).RunAsync();
            Assert.Equal("exact", Assert.Single(trash.Contents));

            FileOperationResult moved = await FileOperation.Move(new[] { listed }, right).RunAsync();
            Assert.True(moved.Succeeded, string.Join("; ", moved.Errors));
            Assert.Equal("exact", File.ReadAllText(Exact(temp.Combine("right", name))));
            Assert.False(File.Exists(exact));

            // An unprefixed path names the entry just as literally, inside a folder with the same kind of name.
            string folder = temp.Combine("right", "sub" + name);
            Directory.CreateDirectory(Exact(folder));
            string inside = Path.Combine(folder, name);
            File.WriteAllText(Exact(inside), "inside");
            string near = temp.File("right/subreport/report", "near");
            FileOperationResult deleted = await FileOperation.DeletePermanently(new[] { temp.Combine("right", name), folder }).RunAsync();
            Assert.True(deleted.Succeeded, string.Join("; ", deleted.Errors));
            Assert.False(File.Exists(Exact(temp.Combine("right", name))));
            Assert.False(Directory.Exists(Exact(folder)));
            Assert.Equal("near", File.ReadAllText(near));
            Assert.Equal("neighbour", File.ReadAllText(neighbour));
        }

        [WindowsFact]
        public async Task Move_AFolderWithAnOpenFileStaysWholeAndCanBeRetried() {
            using TempFolder temp = new TempFolder();
            string source = temp.Folder("proj"), target = temp.Combine("proj2");
            temp.File("proj/a.txt", "a");
            string open = temp.File("proj/b.txt", "b");
            temp.File("proj/c.txt", "c");
            FileOperationResult failed;
            using (new FileStream(open, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) {
                failed = await FileOperation.Move(new[] { source }, target).RunAsync();
            }
            Assert.Equal(source, Assert.Single(failed.Errors).Source);
            Assert.False(Directory.Exists(target));
            Assert.Equal(3, Directory.GetFiles(source).Length);

            FileOperationResult retried = await failed.RetryFailed()!.RunAsync();
            Assert.True(retried.Succeeded, string.Join("; ", retried.Errors));
            Assert.False(Directory.Exists(source));
            Assert.Equal(3, Directory.GetFiles(target).Length);
        }

        [WindowsFact]
        public async Task Copy_ReadsAFileAnotherProcessIsWriting() {
            using TempFolder temp = new TempFolder();
            string log = temp.File("app.log", "first line");
            using var writer = new FileStream(log, FileMode.Append, FileAccess.Write, FileShare.Read);
            FileOperationResult result = await FileOperation.Copy(new[] { log }, temp.Folder("dst")).RunAsync();
            Assert.True(result.Succeeded, string.Join("; ", result.Errors));
            Assert.Equal("first line", File.ReadAllText(temp.Combine("dst", "app.log")));
            using FileStream viewed = RegularFile.Open(log);
            Assert.Equal(10, viewed.Length);
        }

        [WindowsFact]
        public async Task DeletePermanently_RemovesReadOnlyFolders() {
            using TempFolder temp = new TempFolder();
            string folder = temp.Folder("tree");
            temp.File("tree/sub/file.txt");
            File.SetAttributes(temp.Combine("tree", "sub"), FileAttributes.Directory | FileAttributes.ReadOnly);
            File.SetAttributes(folder, FileAttributes.Directory | FileAttributes.ReadOnly);
            FileOperationResult result = await FileOperation.DeletePermanently(new[] { folder }).RunAsync();
            Assert.True(result.Succeeded, string.Join("; ", result.Errors));
            Assert.False(Directory.Exists(folder));
        }

        [WindowsFact]
        public async Task Copy_KeepsAlternateDataStreamsAndReportsOnesItCannotRead() {
            using TempFolder temp = new TempFolder();
            string file = temp.File("src/a.txt", "main", new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
            DateTime modified = File.GetLastWriteTimeUtc(file);
            File.WriteAllText(file + ":note", "kept");
            File.WriteAllText(temp.Combine("src") + ":folder", "kept too");
            File.SetLastWriteTimeUtc(file, modified);
            FileOperationResult result = await FileOperation.Copy(new[] { temp.Combine("src") }, temp.Combine("dst")).RunAsync();
            Assert.True(result.Succeeded, string.Join("; ", result.Errors));
            Assert.Empty(result.Warnings);
            Assert.Equal("main", File.ReadAllText(temp.Combine("dst", "a.txt")));
            Assert.Equal("kept", File.ReadAllText(temp.Combine("dst", "a.txt") + ":note"));
            Assert.Equal("kept too", File.ReadAllText(temp.Combine("dst") + ":folder"));
            Assert.Equal(modified, File.GetLastWriteTimeUtc(temp.Combine("dst", "a.txt")));

            using var held = new FileStream(file + ":note", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            FileOperationResult partial = await FileOperation.Copy(new[] { file }, temp.Combine("other.txt")).RunAsync();
            Assert.True(partial.Succeeded, string.Join("; ", partial.Errors));
            Assert.Contains("note", Assert.Single(partial.Warnings));
            Assert.Contains("1 warning", partial.ToString());
        }

        [WindowsFact]
        public async Task Move_MergingFoldersKeepsASourceFolderWithItsOwnStreams() {
            using TempFolder temp = new TempFolder();
            string source = temp.Folder("src/sub"), target = temp.Folder("dst/sub");
            temp.File("src/sub/a.txt");
            File.WriteAllText(source + ":same", "same");
            File.WriteAllText(target + ":same", "same");
            File.WriteAllText(source + ":other", "source");
            File.WriteAllText(target + ":other", "target");
            File.WriteAllText(source + ":unique", "only here");

            FileOperationResult result = await FileOperation.Move(new[] { source }, temp.Combine("dst")).RunAsync();
            Assert.Empty(result.Errors);
            Assert.EndsWith(": other, unique.", Assert.Single(result.Warnings));
            Assert.True(File.Exists(Path.Combine(target, "a.txt")));
            Assert.Empty(Directory.GetFileSystemEntries(source));
            Assert.Equal("only here", File.ReadAllText(source + ":unique"));
            Assert.Equal("target", File.ReadAllText(target + ":other"));
            Assert.False(File.Exists(target + ":unique"));

            // With identical streams at the destination there is nothing left to lose.
            File.WriteAllText(target + ":other", "source");
            File.WriteAllText(target + ":unique", "only here");
            result = await FileOperation.Move(new[] { source }, temp.Combine("dst")).RunAsync();
            Assert.True(result.Succeeded, string.Join("; ", result.Errors));
            Assert.False(Directory.Exists(source));
        }

        [WindowsFact]
        public async Task Move_RetryOfSingleItemsSurvivesALockedFolderStream() {
            using TempFolder temp = new TempFolder();
            string source = temp.Folder("src/sub"), target = temp.Folder("dst/sub");
            string busy = temp.File("src/sub/busy.txt", "busy");
            File.WriteAllText(source + ":note", "kept");
            FileOperationResult result;
            using (new FileStream(busy, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
                result = await FileOperation.Move(new[] { source }, temp.Combine("dst")).RunAsync();
            }
            Assert.Equal(busy, Assert.Single(result.Errors).Source);

            Directory.Delete(target, true);
            temp.File("src/sub/later.txt");
            using (new FileStream(source + ":note", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
                result = await result.RetryFailed()!.RunAsync();
            }
            Assert.Empty(result.Errors);
            Assert.Equal("busy", File.ReadAllText(Path.Combine(target, "busy.txt")));
            Assert.True(File.Exists(Path.Combine(source, "later.txt")));
            Assert.Equal("kept", File.ReadAllText(source + ":note"));
        }

        [WindowsFact]
        public void NamedStreams_StayClosedToWritersWhileTheyCount() {
            using TempFolder temp = new TempFolder();
            string source = temp.Folder("source"), target = temp.Folder("target");
            File.WriteAllText(source + ":note", "kept");
            File.WriteAllText(target + ":note", "kept");
            using (OpenSources streams = new OpenSources()) {
                Assert.Null(NamedStreams.Missing(source, target, new byte[4096], FileShare.Read | FileShare.Delete, streams));
                Assert.Throws<IOException>(() => File.WriteAllText(target + ":note", "changed"));
            }
            File.WriteAllText(target + ":note", "changed");
        }

        [WindowsFact]
        public async Task TypedNamesFollowWindowsRulesInsideAFolderWithAnExactName() {
            using TempFolder temp = new TempFolder();
            string folder = Exact(temp.Combine("odd."));
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "file");
            File.WriteAllText(file, "text");
            Assert.True((await FileOperation.Copy(new[] { file }, "new.").RunAsync()).Succeeded);
            Assert.True((await FileOperation.Copy(new[] { file }, @"..\sibling. \new. ").RunAsync()).Succeeded);
            Assert.Equal(new[] { "file", "new" }, Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(name => name));
            Assert.Equal("text", File.ReadAllText(temp.Combine("sibling", "new")));
            Assert.Equal(new[] { "odd.", "sibling" }, Directory.GetDirectories(temp.Path).Select(Path.GetFileName).OrderBy(name => name));
            Assert.Equal(Path.Combine(folder, "made"), FileOperation.Typed(folder, "made."));
        }

        [WindowsFact]
        public async Task Move_AcrossVolumesNeverDropsALateWrite() {
            using TempFolder temp = new TempFolder();
            string elsewhere = Path.Combine(AppContext.BaseDirectory, "cm-volume-" + Guid.NewGuid().ToString("N"));
            if (string.Equals(Path.GetPathRoot(elsewhere), Path.GetPathRoot(temp.Path), StringComparison.OrdinalIgnoreCase)) { return; }
            Directory.CreateDirectory(elsewhere);
            try {
                for (int index = 0; index < 30; index++) {
                    string source = temp.File(index + ".log", "start"), target = Path.Combine(elsewhere, index + ".log");
                    int added = 0;
                    using var stop = new CancellationTokenSource();
                    using var ready = new ManualResetEventSlim();
                    Task writer = Task.Run(() => {
                        ready.Set();
                        // The copy is complete once it has its name, and the source is still there until the move deletes it.
                        while (!File.Exists(target) && !stop.IsCancellationRequested) { }
                        while (File.Exists(source) && !stop.IsCancellationRequested) {
                            try {
                                using var log = new FileStream(source, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                                log.Seek(0, SeekOrigin.End);
                                log.WriteByte(65);
                                added++;
                            } catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
                        }
                    });
                    ready.Wait();
                    FileOperationResult result = await FileOperation.Move(new[] { source }, elsewhere).RunAsync();
                    stop.Cancel();
                    await writer;
                    Assert.True(result.Succeeded, string.Join("; ", result.Errors));
                    Assert.False(File.Exists(source));
                    Assert.Equal(0, added);
                    Assert.Equal("start", File.ReadAllText(target));
                }
            } finally { Directory.Delete(elsewhere, true); }
        }

        [WindowsFact]
        public void FolderSync_KeepsADestinationThatIsBeingWritten() {
            using TempFolder temp = new TempFolder();
            temp.File("left/a.log", "new");
            string target = temp.File("right/a.log", "old");
            FolderSync.Change change = Assert.Single(FolderSync.Compare(temp.Combine("left"), temp.Combine("right"), CancellationToken.None));
            using (new FileStream(target, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) {
                Assert.Throws<IOException>(() => FolderSync.Apply(change, CancellationToken.None));
            }
            Assert.Equal("old", File.ReadAllText(target));
            Assert.Single(Directory.GetFiles(temp.Combine("right")));
        }

        [WindowsFact]
        public async Task Move_AcrossVolumesKeepsStreamsAndLeavesWhatItCannotCopyWhole() {
            using TempFolder temp = new TempFolder();
            string elsewhere = Path.Combine(AppContext.BaseDirectory, "cm-volume-" + Guid.NewGuid().ToString("N"));
            // Hosted runners build on one drive and keep temp files on another. A single-drive machine has nothing to test.
            if (string.Equals(Path.GetPathRoot(elsewhere), Path.GetPathRoot(temp.Path), StringComparison.OrdinalIgnoreCase)) { return; }
            Directory.CreateDirectory(elsewhere);
            try {
                string moved = temp.File("moved.txt", "main");
                File.WriteAllText(moved + ":note", "kept");
                string locked = temp.File("locked.txt", "main");
                File.WriteAllText(locked + ":note", "kept");
                string growing = temp.File("growing.log", "line");
                string folder = temp.Folder("folder"), held = temp.Folder("held");
                temp.File("folder/a.txt");
                File.WriteAllText(folder + ":note", "kept");
                temp.File("held/a.txt");
                File.WriteAllText(held + ":note", "kept");
                FileOperationResult result;
                using (new FileStream(held + ":note", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                using (new FileStream(locked + ":note", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                using (new FileStream(growing, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) {
                    result = await FileOperation.Move(new[] { moved, locked, growing, folder, held }, elsewhere).RunAsync();
                }
                Assert.Equal(new[] { locked, growing, held }, result.Errors.Select(error => error.Source));
                Assert.Equal("kept", File.ReadAllText(Path.Combine(elsewhere, "moved.txt") + ":note"));
                Assert.False(File.Exists(moved));
                Assert.Equal("kept", File.ReadAllText(locked + ":note"));
                Assert.Equal("line", File.ReadAllText(growing));
                Assert.Single(Directory.GetFiles(elsewhere));
                Assert.Equal("kept", File.ReadAllText(Path.Combine(elsewhere, "folder") + ":note"));
                Assert.False(Directory.Exists(folder));
                Assert.True(File.Exists(Path.Combine(held, "a.txt")));
                Assert.False(Directory.Exists(Path.Combine(elsewhere, "held")));
                result = await result.RetryFailed()!.RunAsync();
                Assert.True(result.Succeeded, string.Join("; ", result.Errors));
                Assert.Equal("kept", File.ReadAllText(Path.Combine(elsewhere, "held") + ":note"));
            } finally { Directory.Delete(elsewhere, true); }
        }

        [WindowsFact]
        public void FolderSync_CopiesTheFileWithTheExactName() {
            using TempFolder temp = new TempFolder();
            temp.File("left/report", "neighbour");
            File.WriteAllText(Exact(temp.Combine("left", "report.")), "exact");
            string right = temp.Folder("right");
            foreach (var change in FolderSync.Compare(temp.Combine("left"), right, CancellationToken.None)) {
                FolderSync.Apply(change, CancellationToken.None);
            }
            Assert.Equal("neighbour", File.ReadAllText(temp.Combine("right", "report")));
            Assert.Equal("exact", File.ReadAllText(Exact(temp.Combine("right", "report."))));
        }

        private static string Exact(string path) => @"\\?\" + path;

        // Reads what it is given and leaves it in place, so nothing reaches the real recycle bin.
        private sealed class RecordingTrash : ITrash {
            internal List<string> Contents { get; } = new List<string>();
            public string Name => "Test trash";
            public bool IsAvailable => true;
            public string? MoveToTrash(string path) { Contents.Add(File.ReadAllText(path)); return null; }
        }

        private sealed class WindowsFactAttribute : FactAttribute {
            public WindowsFactAttribute() { if (!OperatingSystem.IsWindows()) { Skip = "Windows file system behaviour."; } }
        }

        private sealed class WindowsTheoryAttribute : TheoryAttribute {
            public WindowsTheoryAttribute() { if (!OperatingSystem.IsWindows()) { Skip = "Windows file system behaviour."; } }
        }
    }
}
