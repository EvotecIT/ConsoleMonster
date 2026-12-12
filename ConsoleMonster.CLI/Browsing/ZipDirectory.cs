using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;

namespace ConsoleMonster.CLI.Browsing {
    // ZipArchive.Entries materializes the whole central directory on first access.
    // Validate the same immutable bytes we will give it, including actual headers
    // when the declared count is too small. Offsets follow PKWARE APPNOTE §4.3.
    internal static class ZipDirectory {
        private const int EndSize = 22;
        private const int HeaderSize = 46;
        private const int MetadataLimit = 8 * 1024 * 1024;

        internal static MemoryStream Snapshot(string path, CancellationToken token) {
            using var input = RegularFile.Open(path);
            long length = input.Length;
            if (length > 64 * 1024 * 1024) { throw new InvalidDataException("ZIP files must be at most 64 MiB."); }
            byte[] data = new byte[(int)length];
            for (int i = 0; i < data.Length; i += 65536) {
                token.ThrowIfCancellationRequested();
                input.ReadExactly(data.AsSpan(i, Math.Min(65536, data.Length - i)));
            }
            Validate(data, token);
            return new MemoryStream(data, writable: false);
        }

        private static void Validate(ReadOnlySpan<byte> data, CancellationToken token) {
            if (data.Length < EndSize) { throw Invalid(); }
            int first = Math.Max(0, data.Length - EndSize - ushort.MaxValue);
            int match = data[first..^(EndSize - 4)].LastIndexOf("PK\u0005\u0006"u8);
            if (match < 0) { throw Invalid(); }
            int end = first + match;
            var record = data[end..];
            if (U16(record, 20) != record.Length - EndSize || U32(record, 4) != 0 ||
                U16(record, 8) != U16(record, 10)) { throw Invalid(); }

            ulong count = U16(record, 10);
            ulong size = U32(record, 12);
            ulong offset = U32(record, 16);
            if (end >= 20 && U32(data, end - 20) == 0x07064b50) {
                var locator = data[(end - 20)..end];
                if (end < 76 || U32(locator, 4) != 0 || U32(locator, 16) != 1) { throw Invalid(); }
                ulong position = U64(locator, 8);
                if (position > (ulong)(end - 76)) { throw Invalid(); }
                var large = data[(int)position..(end - 20)];
                if (U32(large, 0) != 0x06064b50 || U64(large, 4) != (ulong)large.Length - 12 ||
                    U64(large, 16) != 0 || U64(large, 24) != U64(large, 32)) { throw Invalid(); }
                // Classic readers may prefer any non-sentinel value. Require agreement.
                count = Resolve(count, ushort.MaxValue, U64(large, 32));
                size = Resolve(size, uint.MaxValue, U64(large, 40));
                offset = Resolve(offset, uint.MaxValue, U64(large, 48));
                end = (int)position;
            }
            if (count > BrowseEntry.EntryLimit) { throw TooMany(); }
            if (size > MetadataLimit) { throw new InvalidDataException("ZIP directory metadata exceeds 8 MiB."); }
            if (offset > (ulong)end || offset + size != (ulong)end) { throw Invalid(); }

            int actual = 0;
            var remaining = data[(int)offset..end];
            while (!remaining.IsEmpty) {
                token.ThrowIfCancellationRequested();
                if (++actual > BrowseEntry.EntryLimit) { throw TooMany(); }
                if (remaining.Length < HeaderSize || U32(remaining, 0) != 0x02014b50) { throw Invalid(); }
                int length = HeaderSize + U16(remaining, 28) + U16(remaining, 30) + U16(remaining, 32);
                if (length > remaining.Length) { throw Invalid(); }
                remaining = remaining[length..];
            }
            if ((ulong)actual != count) { throw Invalid(); }
        }

        private static ulong Resolve(ulong classic, ulong sentinel, ulong large) =>
            classic == sentinel || classic == large ? large : throw Invalid();

        private static ushort U16(ReadOnlySpan<byte> data, int index) => BinaryPrimitives.ReadUInt16LittleEndian(data[index..]);
        private static uint U32(ReadOnlySpan<byte> data, int index) => BinaryPrimitives.ReadUInt32LittleEndian(data[index..]);
        private static ulong U64(ReadOnlySpan<byte> data, int index) => BinaryPrimitives.ReadUInt64LittleEndian(data[index..]);
        private static InvalidDataException Invalid() => new("Invalid or unsupported ZIP central directory.");
        private static InvalidDataException TooMany() => new("ZIP exceeds 10000 entries.");
    }
}
