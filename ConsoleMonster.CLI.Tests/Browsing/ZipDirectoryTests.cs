using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using ConsoleMonster.CLI.Browsing;
using ConsoleMonster.Tests.FileSystem;
using Xunit;

namespace ConsoleMonster.CLI.Tests.Browsing {
    public sealed class ZipDirectoryTests {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ForgedSmallCountCannotHideAnOversizedCentralDirectory(bool zip64) {
            using var temp = new TempFolder();
            string path = temp.Combine("forged.zip");
            using (var stream = File.Create(path))
            using (var output = new BinaryWriter(stream)) {
                // Compact central records. The forged end record claims just one file.
                for (int i = 0; i < 10001; i++) {
                    output.Write(0x02014b50);
                    output.Write(new byte[42]);
                }
                WriteEnd(output, 0, (uint)stream.Position, 1, zip64);
            }
            var error = Assert.Throws<InvalidDataException>(() => {
                using var source = new ZipSource(path, CancellationToken.None);
            });
            Assert.Contains("10000", error.Message);
        }

        [Fact]
        public void SmallZip64ArchiveCanBeListedAndRead() {
            using var temp = new TempFolder();
            string path = temp.Combine("small.zip");
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) {
                using var entry = zip.CreateEntry("hello").Open();
                entry.WriteByte(42);
            }
            using (var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite))
            using (var reader = new BinaryReader(stream))
            using (var output = new BinaryWriter(stream)) {
                stream.Position = stream.Length - 10;
                uint size = reader.ReadUInt32();
                uint offset = reader.ReadUInt32();
                stream.Position = stream.Length - 22;
                WriteEnd(output, offset, size, 1, true);
            }
            using var source = new ZipSource(path, CancellationToken.None);
            Assert.Equal("hello", Assert.Single(source.List("", CancellationToken.None)).Name);
            Assert.Equal(new byte[] { 42 }, source.Read("hello", CancellationToken.None));
        }

        private static void WriteEnd(BinaryWriter writer, uint offset, uint size, ushort count, bool zip64) {
            if (zip64) {
                writer.Write(0x06064b50);
                writer.Write(44L);
                writer.Write(0x002d002d);
                writer.Write(0L);
                writer.Write((long)count);
                writer.Write((long)count);
                writer.Write((long)size);
                writer.Write((long)offset);
                writer.Write(0x07064b50);
                writer.Write(0);
                writer.Write((long)offset + size);
                writer.Write(1);
            }
            writer.Write(0x06054b50);
            writer.Write(0);
            writer.Write(zip64 ? ushort.MaxValue : count);
            writer.Write(zip64 ? ushort.MaxValue : count);
            writer.Write(zip64 ? uint.MaxValue : size);
            writer.Write(zip64 ? uint.MaxValue : offset);
            writer.Write((ushort)0);
        }
    }
}
