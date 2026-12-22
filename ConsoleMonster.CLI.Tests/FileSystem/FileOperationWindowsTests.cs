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
        public void NamedStreams_FinishOnlyTheirOwnUnchangedCopies() {
            using TempFolder temp = new TempFolder();
            string source = temp.File("source.txt"), target = temp.File("target.txt");
            File.WriteAllText(source + ":note", "complete");
            File.WriteAllText(target + ":note", "comp");
            var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? Copy(out bool failed, FileShare share = FileShare.Read) {
                using var sources = new OpenSources();
                return NamedStreams.Copy(source, target, new byte[4], share, sources, own, out failed);
            }

            Assert.Contains("note", Copy(out bool failed));
            Assert.False(failed);
            Assert.Equal("comp", File.ReadAllText(target + ":note"));

            File.Delete(target + ":note");
            using (var locked = new FileStream(source + ":note", FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) {
                // The first read works and the next one fails, after the copy was started.
                locked.Lock(4, 4);
                Assert.Contains("note", Copy(out failed, FileShare.ReadWrite));
                Assert.True(failed);
            }
            Assert.False(File.Exists(target + ":note"));
            Assert.Empty(own);

            File.WriteAllText(target + ":note", "comp");
            own.Add(target + ":note");
            Assert.Null(Copy(out failed));
            Assert.Equal("complete", File.ReadAllText(target + ":note"));

            // Someone replaced the copy after the last attempt.
            File.WriteAllText(target + ":note", "cost");
            Assert.Contains("changed", Copy(out failed));
            Assert.True(failed);
            Assert.Equal("cost", File.ReadAllText(target + ":note"));
        }

        [WindowsFact]
        public async Task Move_MergingFoldersKeepsTheSourceWhenAStreamCannotBeCopied() {
            using TempFolder temp = new TempFolder();
            string source = temp.Folder("src/sub"), target = temp.Folder("dst/sub");
            temp.File("src/sub/a.txt");
            File.WriteAllText(source + ":shared", "source");
            File.WriteAllText(target + ":shared", "target");
            File.WriteAllText(source + ":unique", "only here");
            FileOperationResult failed;
            using (new FileStream(source + ":unique", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
                failed = await FileOperation.Move(new[] { source }, temp.Combine("dst")).RunAsync();
            }
            Assert.Equal(source, Assert.Single(failed.Errors).Source);
            Assert.True(File.Exists(Path.Combine(source, "a.txt")));

            FileOperationResult retried = await failed.RetryFailed()!.RunAsync();
            Assert.True(retried.Succeeded, string.Join("; ", retried.Errors));
            Assert.False(Directory.Exists(source));
            Assert.Equal("only here", File.ReadAllText(target + ":unique"));
            Assert.Equal("target", File.ReadAllText(target + ":shared"));
            Assert.Contains("shared", Assert.Single(retried.Warnings));
        }

        [WindowsFact]
        public async Task Move_MergingFoldersNeverDropsALateStreamChange() {
            using TempFolder temp = new TempFolder();
            string source = temp.Folder("src/sub"), target = temp.Folder("dst/sub");
            string file = temp.File("src/sub/a.txt", "source");
            temp.File("dst/sub/a.txt", "target");
            File.WriteAllText(source + ":note", "first");
            bool refused = false;
            var options = new FileOperationOptions { ResolveConflict = (_, _) => {
                try { File.WriteAllText(source + ":note", "second"); } catch (IOException) { refused = true; }
                return Task.FromResult(FileConflictResolution.Overwrite);
            } };
            FileOperationResult failed;
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                failed = await FileOperation.Move(new[] { source }, temp.Combine("dst"), options).RunAsync();
            }
            Assert.True(refused);
            Assert.Equal(file, Assert.Single(failed.Errors).Source);

            // Between the attempts the stream can change. Retry must not delete the only copy of that change.
            File.WriteAllText(source + ":note", "second");
            FileOperationResult retried = await failed.RetryFailed()!.RunAsync();
            Assert.Contains("changed", Assert.Single(retried.Errors).Message);
            Assert.Equal("second", File.ReadAllText(source + ":note"));

            File.WriteAllText(source + ":note", "first and more");
            retried = await retried.RetryFailed()!.RunAsync();
            Assert.True(retried.Succeeded, string.Join("; ", retried.Errors));
            Assert.False(Directory.Exists(source));
            Assert.Equal("first and more", File.ReadAllText(target + ":note"));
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
                FileOperationResult result;
                using (new FileStream(locked + ":note", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                using (new FileStream(growing, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) {
                    result = await FileOperation.Move(new[] { moved, locked, growing }, elsewhere).RunAsync();
                }
                Assert.Equal(new[] { locked, growing }, result.Errors.Select(error => error.Source));
                Assert.Equal("kept", File.ReadAllText(Path.Combine(elsewhere, "moved.txt") + ":note"));
                Assert.False(File.Exists(moved));
                Assert.Equal("kept", File.ReadAllText(locked + ":note"));
                Assert.Equal("line", File.ReadAllText(growing));
                Assert.Single(Directory.GetFiles(elsewhere));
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
