using System;
using System.IO;
using System.Linq;
using System.Threading;
using ConsoleMonster.Apps.Commander;
using ConsoleMonster.Tests.FileSystem;
using Xunit;

namespace ConsoleMonster.Tests.Apps.Commander {
    public sealed class FolderSyncTests {
        [Fact]
        public void AppliesOnlySelectedContentAndNeverDeletesDestinationOnlyFiles() {
            using var temp = new TempFolder();
            string left = temp.Folder("left"), right = temp.Folder("right");
            temp.File("left/child/one.txt", "copy");
            temp.File("left/child/two.txt", "omit");
            temp.File("left/existing.txt", "update");
            temp.File("left/equal.txt");
            temp.File("right/equal.txt");
            string existing = temp.File(OperatingSystem.IsWindows() ? "right/EXISTING.txt" : "right/existing.txt", "before");
            using var writer = OperatingSystem.IsWindows() ? null :
                File.Open(existing, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            string keep = temp.File("right/local.txt", "keep");
            var changes = FolderSync.Compare(left, right, CancellationToken.None);
            Assert.DoesNotContain(changes, c => c.Name == "equal.txt");
            Assert.NotNull(changes.Single(c => c.Name == "local.txt").Disabled);
            Assert.False(Directory.Exists(temp.Combine("right", "child")));
            Assert.Equal("before", File.ReadAllText(existing));
            FolderSync.Apply(changes.Single(c => c.Name == "child/one.txt"), CancellationToken.None);
            string? backup = FolderSync.Apply(changes.Single(c => c.Name == "existing.txt"), CancellationToken.None);
            Assert.Equal("copy", File.ReadAllText(temp.Combine("right", "child", "one.txt")));
            Assert.False(File.Exists(temp.Combine("right", "child", "two.txt")));
            Assert.Equal("update", File.ReadAllText(existing));
            Assert.Equal("keep", File.ReadAllText(keep));
            Assert.Equal(backup, Assert.Single(Directory.GetFiles(right, ".cmon-sync-*", SearchOption.AllDirectories)));
            Assert.Contains(Path.GetFileName(existing), Path.GetFileName(backup!));
            Assert.Equal("before", File.ReadAllText(backup!));
            if (writer != null) {
                writer.WriteByte((byte)'!');
                writer.Flush();
                Assert.Equal("before!", File.ReadAllText(backup!));
                Assert.Equal("update", File.ReadAllText(existing));
            }
            Assert.Throws<IOException>(() => FolderSync.Compare(left, temp.Combine("left", "child"), CancellationToken.None));
        }

        [Fact]
        public void CopiesKeepTheirTimeAndEarlierBackupsAreNotOffered() {
            using var temp = new TempFolder();
            string left = temp.Folder("left"), right = temp.Folder("right");
            var modified = new DateTime(2021, 2, 3, 4, 5, 6, DateTimeKind.Utc);
            temp.File("left/new.txt", "new", modified);
            temp.File("left/changed.txt", "after", modified);
            temp.File("right/changed.txt", "before");
            foreach (var change in FolderSync.Compare(left, right, CancellationToken.None)) {
                FolderSync.Apply(change, CancellationToken.None);
            }
            Assert.Equal(modified, File.GetLastWriteTimeUtc(temp.Combine("right", "new.txt")));
            Assert.Equal(modified, File.GetLastWriteTimeUtc(temp.Combine("right", "changed.txt")));
            Assert.Single(Directory.GetFiles(right, ".cmon-sync-*"));
            // The replaced file's backup is neither a new file in one direction nor an extra one in the other.
            Assert.Empty(FolderSync.Compare(right, left, CancellationToken.None));
            Assert.Empty(FolderSync.Compare(left, right, CancellationToken.None));
            // A name that only starts like a backup is the user's own.
            string own = ".cmon-sync-0123456789abcdef0123456789abcdef.txt";
            temp.File("right/" + own);
            Assert.Equal(own, Assert.Single(FolderSync.Compare(right, left, CancellationToken.None)).Name);
        }

        [Fact]
        public void ComparisonDoesNotAuthorizeChangesMadeAfterReview() {
            using var temp = new TempFolder();
            string left = temp.Folder("left"), right = temp.Folder("right");
            string source = temp.File("left/a", "first");
            temp.File("left/b", "first");
            temp.File("left/c");
            string target = temp.File("right/b", "prior");
            var changes = FolderSync.Compare(left, right, CancellationToken.None);
            File.WriteAllText(source, "later");
            File.WriteAllText(target, "other");
            string added = temp.File("right/c", "added");
            foreach (var change in changes) {
                Assert.ThrowsAny<IOException>(() => FolderSync.Apply(change, CancellationToken.None));
            }
            Assert.False(File.Exists(temp.Combine("right", "a")));
            Assert.Equal("other", File.ReadAllText(target));
            Assert.Equal("added", File.ReadAllText(added));
            Assert.Empty(Directory.GetFiles(right, ".cmon-sync-*"));
        }

        [Fact]
        public void ALinkedDestinationParentIsBlockedDuringComparisonAndAgainAtPublication() {
            using var temp = new TempFolder();
            string left = temp.Folder("left"), right = temp.Folder("right");
            temp.File("left/nested/file.txt");
            string outside = temp.Folder("outside");
            string link = temp.Combine("right", "nested");
            var copy = FolderSync.Compare(left, right, CancellationToken.None).Single(c => c.Name == "nested/file.txt");
            FileOperationSafetyTests.LinkDirectory(link, outside);
            try {
                Assert.ThrowsAny<IOException>(() => FolderSync.Apply(copy, CancellationToken.None));
                var blocked = FolderSync.Compare(left, right, CancellationToken.None);
                Assert.NotNull(blocked.Single(c => c.Name == "nested/file.txt").Disabled);
                Assert.Empty(Directory.GetFileSystemEntries(outside));
            } finally { Directory.Delete(link); }
        }
    }
}
