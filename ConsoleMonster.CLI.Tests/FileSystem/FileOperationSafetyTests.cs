using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.FileSystem;
using Xunit;
#if NET8_0_OR_GREATER
using System.Security.AccessControl;
using System.Security.Principal;
#endif

namespace ConsoleMonster.Tests.FileSystem {
    public sealed class FileOperationSafetyTests {
#if NET8_0_OR_GREATER
        [Fact]
        public async Task Copy_RejectsDestinationInsideTheSourceThroughADirectoryAlias() {
            using TempFolder temp = new TempFolder();
            string source = temp.Folder("tree");
            temp.File("tree/keep.txt", "original");
            string alias = temp.Combine("alias");
            LinkDirectory(alias, source);
            using CancellationTokenSource stop = new CancellationTokenSource();
            // Keep a broken recursive copy bounded while still observing its first attempted write.
            var options = new FileOperationOptions { Progress = new CallbackProgress(_ => {
                if (Directory.Exists(temp.Combine("tree", "nested"))) { stop.Cancel(); }
            }) };
            FileOperationResult result = await FileOperation.Copy(new[] { source }, temp.Combine("alias", "nested"), options).RunAsync(stop.Token);
            Assert.Equal(FileOperationErrorKind.IntoItself, Assert.Single(result.Errors).Kind);
            Assert.False(Directory.Exists(temp.Combine("tree", "nested")));
            Assert.Equal("original", File.ReadAllText(temp.Combine("tree", "keep.txt")));
        }

        [Fact]
        public async Task Copy_AValidLongBasenameDoesNotOverflowItsStagingName() {
            using TempFolder temp = new TempFolder();
            string name = new string('a', 236) + ".txt";
            string source = temp.File("source/" + name, "complete");
            string destination = temp.Folder("destination");
            FileOperationResult result = await FileOperation.Copy(new[] { source }, destination).RunAsync();
            Assert.True(result.Succeeded, string.Join("; ", result.Errors));
            Assert.Equal("complete", File.ReadAllText(Path.Combine(destination, name)));
            Assert.Single(Directory.GetFiles(destination));
        }

        [WindowsFact]
        public async Task Copy_LinkCreationFailurePreservesTheExistingDestination() {
            using TempFolder temp = new TempFolder();
            string source = temp.Combine("source-link");
            LinkDirectory(source, temp.Folder("linked-folder"));
            string destination = temp.Folder("destination");
            string target = temp.File("destination/source-link", "previous destination");
            var directory = new DirectoryInfo(destination);
            DirectorySecurity original = directory.GetAccessControl();
            DirectorySecurity denied = directory.GetAccessControl();
            denied.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
                FileSystemRights.CreateDirectories | FileSystemRights.CreateFiles, AccessControlType.Deny));
            try {
                directory.SetAccessControl(denied);
                FileOperationResult result = await FileOperation.Copy(new[] { source }, destination,
                    new FileOperationOptions { ConflictPolicy = FileConflictPolicy.Overwrite }).RunAsync();
                Assert.False(result.Succeeded);
                Assert.True(File.Exists(target), "A failed replacement removed the previous destination.");
                Assert.Equal("previous destination", File.ReadAllText(target));
                Assert.True(Directory.Exists(source));
            } finally { directory.SetAccessControl(original); }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public async Task Retry_FinishesFailedChildrenAndRemovesOnlyEmptyParents(bool move, bool newSibling) {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) { return; }
            using TempFolder temp = new TempFolder();
            string source = temp.Folder("source");
            string locked = temp.File("source/sub/locked.txt", "keep");
            string destination = temp.Folder("destination");
            temp.Folder("destination/source/sub"); // Force a merge, so Move reaches the locked child.
            FileOperation operation = move ? FileOperation.Move(new[] { source }, destination) : FileOperation.DeletePermanently(new[] { source });
            FileOperationResult failed;
            using (FileStream held = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { failed = await operation.RunAsync(); }
            Assert.Single(failed.Errors);
            FileOperation retry = failed.RetryFailed()!;
            Assert.Equal(new[] { source }, retry.Sources);
            if (newSibling) {
                temp.File("source/sub/new.txt", "unrelated");
                // A missing destination would normally let Move rename the entire source.
                Directory.Delete(temp.Combine("destination/source/sub"));
            }
            FileOperationResult completed = await retry.RunAsync();
            Assert.True(completed.Succeeded, string.Join("; ", completed.Errors));
            Assert.False(File.Exists(locked));
            if (move) { Assert.Equal("keep", File.ReadAllText(temp.Combine("destination/source/sub/locked.txt"))); }
            if (newSibling) {
                Assert.Equal("unrelated", File.ReadAllText(temp.Combine("source/sub/new.txt")));
                Assert.False(File.Exists(temp.Combine("destination/source/sub/new.txt")));
            } else {
                Assert.False(Directory.Exists(source));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Transfer_RejectsALinkInANestedMergeDestination(bool move) {
            using TempFolder temp = new TempFolder();
            string source = temp.Folder("source");
            string note = temp.File("source/sub/note.txt", "keep");
            string destination = temp.Folder("destination");
            temp.Folder("destination/source");
            string other = temp.Folder("other");
            LinkDirectory(temp.Combine("destination/source/sub"), other);
            FileOperation operation = move ? FileOperation.Move(new[] { source }, destination) : FileOperation.Copy(new[] { source }, destination);
            FileOperationResult result = await operation.RunAsync();
            Assert.Equal(temp.Combine("source", "sub"), Assert.Single(result.Errors).Source);
            Assert.Empty(Directory.GetFileSystemEntries(other));
            Assert.Equal("keep", File.ReadAllText(note));
        }

        [Fact]
        public async Task Copy_UnixFileStaysPrivateUntilPublishedWithSourceMode() {
            if (OperatingSystem.IsWindows()) { return; }
            using TempFolder temp = new TempFolder();
            string source = temp.File("script", "echo hello");
            UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            File.SetUnixFileMode(source, mode);
            string destination = temp.Folder("destination");
            bool observed = false;
            var options = new FileOperationOptions { ProgressInterval = TimeSpan.Zero, Progress = new CallbackProgress(progress => {
                if (progress.CurrentItemBytesDone == 0 || OperatingSystem.IsWindows()) { return; }
                observed = true;
                string staged = Assert.Single(Directory.GetFiles(destination));
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(staged));
            }) };
            FileOperationResult result = await FileOperation.Copy(new[] { source }, destination, options).RunAsync();
            Assert.True(result.Succeeded, string.Join("; ", result.Errors));
            Assert.True(observed);
            Assert.Equal(mode, File.GetUnixFileMode(Path.Combine(destination, "script")));
        }

        [Fact]
        public async Task Copy_PrivateUnixDirectoryKeepsItsModeBeforeAndAfterWriting() {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) { return; }
            using TempFolder temp = new TempFolder();
            string source = temp.Folder("private");
            temp.File("private/readable.txt", "protected by parent");
            UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            File.SetUnixFileMode(source, mode);
            string target = temp.Combine("copy");
            bool observed = false;
            var options = new FileOperationOptions { ProgressInterval = TimeSpan.Zero, Progress = new CallbackProgress(progress => {
                if (progress.CurrentItemBytesDone > 0) { observed = true; Assert.Equal(mode, File.GetUnixFileMode(target)); }
            }) };
            FileOperationResult result = await FileOperation.Copy(new[] { source }, target, options).RunAsync();
            Assert.True(result.Succeeded, string.Join("; ", result.Errors));
            Assert.True(observed);
            Assert.Equal(mode, File.GetUnixFileMode(target));
            Assert.Equal("protected by parent", File.ReadAllText(Path.Combine(target, "readable.txt")));
        }

        [Fact]
        public async Task Move_DistinctCaseSensitiveEntriesUsesTheConflictPolicy() {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) { return; }
            using TempFolder temp = new TempFolder();
            string source = temp.File("draft.txt", "source");
            string target = temp.File("Draft.txt", "target");
            Assert.Equal(2, Directory.GetFiles(temp.Path).Length);
            FileOperationResult result = await FileOperation.Move(new[] { source }, target, new FileOperationOptions { ConflictPolicy = FileConflictPolicy.Skip }).RunAsync();
            Assert.True(result.Succeeded);
            Assert.Equal(1, result.Skipped);
            Assert.Equal("source", File.ReadAllText(source));
            Assert.Equal("target", File.ReadAllText(target));
            Assert.Equal(2, Directory.GetFiles(temp.Path).Length);
        }

        [Fact]
        public async Task Move_AcrossVolumesNeverDropsWhatAWriterAdds() {
            // Linux locks are advisory, so a writer can append while the file is being moved.
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux) || !Directory.Exists("/dev/shm")
                || Path.GetTempPath().StartsWith("/dev/shm", StringComparison.Ordinal)) { return; }
            using TempFolder temp = new TempFolder();
            string source = temp.File("app.log", new string('a', 5000));
            string elsewhere = Path.Combine("/dev/shm", "cm-volume-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(elsewhere);
            try {
                bool appended = false;
                var options = new FileOperationOptions { ProgressInterval = TimeSpan.Zero, Progress = new CallbackProgress(progress => {
                    if (appended || progress.CurrentItemBytesDone == 0) { return; }
                    appended = true;
                    using var writer = new FileStream(source, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    writer.Write(new byte[100]);
                }) };
                FileOperationResult result = await FileOperation.Move(new[] { source }, elsewhere, options).RunAsync();
                Assert.True(appended);
                Assert.True(result.Succeeded, string.Join("; ", result.Errors));
                Assert.Equal(5100, new FileInfo(Path.Combine(elsewhere, "app.log")).Length);
            } finally { Directory.Delete(elsewhere, true); }
        }

        internal static void LinkDirectory(string link, string target) {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) { Directory.CreateSymbolicLink(link, target); return; }
            // Junction creation does not require symbolic-link elevation; every path belongs to this fixture.
            using Process process = Process.Start(new ProcessStartInfo("cmd.exe", "/d /c mklink /J \"" + link + "\" \"" + target + "\"") {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            })!;
            if (!process.WaitForExit(5000)) { process.Kill(true); process.WaitForExit(); throw new TimeoutException("Fixture junction creation timed out."); }
            Assert.Equal(0, process.ExitCode);
        }

        private sealed class WindowsFactAttribute : FactAttribute {
            public WindowsFactAttribute() { if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) { Skip = "Requires a task-owned Windows directory ACL and junction."; } }
        }

        private sealed class CallbackProgress(Action<FileOperationProgress> callback) : IProgress<FileOperationProgress> {
            public void Report(FileOperationProgress value) => callback(value);
        }
#endif
    }
}
