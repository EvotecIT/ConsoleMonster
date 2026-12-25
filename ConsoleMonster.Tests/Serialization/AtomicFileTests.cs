using System;
using System.IO;
using System.Security.AccessControl;
using ConsoleMonster.Serialization;
using Xunit;

namespace ConsoleMonster.Tests.Serialization {
    public sealed class AtomicFileTests : IDisposable {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "cm-" + Guid.NewGuid().ToString("N").Substring(0, 8));

        public AtomicFileTests() { Directory.CreateDirectory(_folder); }

        public void Dispose() { Directory.Delete(_folder, true); }

        [Fact]
        public void ReplacesAFileWithALongNameAndLeavesNothingBeside() {
            // File systems end a name at 255 characters, and .NET Framework a whole path at 259.
            string path = Path.Combine(_folder, new string('x', Math.Min(250, 255 - _folder.Length)));
            AtomicFile.WriteAllText(path, "old");
            AtomicFile.WriteAllText(path, "new");
            Assert.Equal("new", File.ReadAllText(path));
            Assert.Equal(new[] { path }, Directory.GetFiles(_folder));
        }

#if NET
        [Fact]
        public void KeepsThePermissionsOfTheFileItReplaces() {
            string path = Path.Combine(_folder, "private");
            File.WriteAllText(path, "old");
            if (OperatingSystem.IsWindows()) {
                FileSecurity own = new FileInfo(path).GetAccessControl();
                own.SetAccessRuleProtection(true, true);
                new FileInfo(path).SetAccessControl(own);
                AtomicFile.WriteAllText(path, "new");
                Assert.True(new FileInfo(path).GetAccessControl().AreAccessRulesProtected);
            } else {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                AtomicFile.WriteAllText(path, "new");
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            }
        }

        [Fact]
        public void ReplacesALinkAndLeavesItsTargetAlone() {
            if (OperatingSystem.IsWindows()) { return; } // Creating a link there needs a privilege.
            string target = Path.Combine(_folder, "target"), link = Path.Combine(_folder, "link");
            File.WriteAllText(target, "original");
            File.CreateSymbolicLink(link, target);
            AtomicFile.WriteAllText(link, "new");
            Assert.Null(new FileInfo(link).LinkTarget);
            Assert.Equal("new", File.ReadAllText(link));
            Assert.Equal("original", File.ReadAllText(target));
        }
#endif
    }
}
