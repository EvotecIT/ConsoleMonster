using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using ConsoleMonster.Tests.FileSystem;
using Xunit;

namespace ConsoleMonster.CLI.Tests.Browsing {
    public sealed class BrowseTests {
        [Fact]
        public async Task RedirectedZipListsImplicitFoldersAndPreviewsNestedMarkdownInMemory() {
            using var temp = new TempFolder();
            string path = temp.Combine("release.zip");
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) {
                using (var dash = new StreamWriter(zip.CreateEntry("docs/-").Open())) { dash.Write("**literal**"); }
                zip.CreateEntry("notes/");
                zip.CreateEntry("app.bin");
                using var content = new StreamWriter(zip.CreateEntry("docs/Start here.md").Open());
                content.Write("# Guide\n\n**Installation**");
            }
            var list = await CmonProcess.Run("", "browse", path);
            Assert.Equal(0, list.Code);
            Assert.Equal(new[] { "docs/", "notes/", "app.bin" }, list.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
            var preview = await CmonProcess.Run("", "browse", path, "--path", "docs/Start here.md");
            Assert.Equal(0, preview.Code);
            Assert.Contains("Installation", preview.Output);
            Assert.DoesNotContain("**", preview.Output);
            var dashPreview = await CmonProcess.Run("", "browse", path, "--path", "docs/-");
            Assert.Contains("**literal**", dashPreview.Output);
            Assert.Equal(new[] { path }, Directory.GetFileSystemEntries(temp.Path));
        }

        [Fact]
        public async Task ZipRejectsTraversalAndLimitsUncompressedPreviewBytes() {
            using var temp = new TempFolder();
            string path = temp.Combine("bad.zip");
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) { zip.CreateEntry("../test.txt"); }
            var unsafePath = await CmonProcess.Run("", "browse", path);
            Assert.NotEqual(0, unsafePath.Code);
            Assert.Contains("relative path", unsafePath.Error);
            Assert.Empty(unsafePath.Output);

            string large = temp.Combine("large.zip");
            using (var zip = ZipFile.Open(large, ZipArchiveMode.Create)) {
                using var content = zip.CreateEntry("large.txt").Open();
                content.Write(new byte[4 * 1024 * 1024 + 1]);
            }
            var limit = await CmonProcess.Run("", "browse", large, "--path", "large.txt");
            Assert.NotEqual(0, limit.Code);
            Assert.Contains("4 MiB", limit.Error);
            Assert.Empty(limit.Output);
        }
    }
}
