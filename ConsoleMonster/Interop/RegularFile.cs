using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ConsoleMonster {
    // Open first with O_NONBLOCK, then inspect that descriptor. A path-only check
    // leaves a window where a FIFO could replace the file before a blocking open.
    internal static class RegularFile {
        // Reading shares with writers by default, so a log that another program has open can still be viewed.
        internal static FileStream Open(string path, bool followLinks = false, FileShare share = FileShare.ReadWrite | FileShare.Delete, int bufferSize = 4096) {
#if NET10_0_OR_GREATER
            if (OperatingSystem.IsWindows()) {
                return new FileStream(path, FileMode.Open, FileAccess.Read, share, bufferSize);
            }
            bool mac = OperatingSystem.IsMacOS();
            if (!mac && !OperatingSystem.IsLinux()) { throw new IOException("Regular file checks are unavailable on this platform."); }
            // O_RDONLY | O_CLOEXEC | O_NONBLOCK | O_NOCTTY, optionally O_NOFOLLOW.
            int flags = mac ? 0x01000000 | 4 | 0x20000 : 0x80000 | 0x800 | 0x100;
            if (!followLinks) {
                flags |= mac ? 0x100 : RuntimeInformation.ProcessArchitecture is Architecture.Arm64 or Architecture.Arm ? 0x8000 : 0x20000;
            }
            int fd = OpenFile(path, flags);
            if (fd < 0) {
                int error = Marshal.GetLastPInvokeError();
                if (error == 2) { throw new FileNotFoundException("File not found: " + path, path); }
                if (error == 20) { throw new DirectoryNotFoundException("Not a directory: " + path); }
                if (error == 13) { throw new UnauthorizedAccessException("Access denied: " + path); }
                throw Failure(path);
            }
            var handle = new SafeFileHandle((IntPtr)fd, ownsHandle: true);
            try {
                int mode;
                if (mac) {
                    int result = RuntimeInformation.ProcessArchitecture == Architecture.X64
                        ? IntelStat(fd, out DarwinStat stat) : AppleStat(fd, out stat);
                    if (result != 0) { throw Failure(path); }
                    mode = stat.Mode;
                } else {
                    // AT_EMPTY_PATH, STATX_TYPE. The statx layout is common to Linux architectures.
                    if (Statx(fd, "", 0x1000, 1, out LinuxStat stat) != 0) { throw Failure(path); }
                    mode = stat.Mode;
                }
                if ((mode & 0xf000) != 0x8000) { throw new IOException("Choose a regular file: " + path); }
                // Match FileStream's advisory sharing. Unsupported locks on network
                // filesystems are best effort, but never read through an exclusive writer.
                const int sharedNonBlocking = 1 | 4;
                if (Flock(fd, sharedNonBlocking) != 0 && Marshal.GetLastPInvokeError() == (mac ? 35 : 11)) {
                    throw new IOException("File is in use: " + path);
                }
                return new FileStream(handle, FileAccess.Read, bufferSize);
            } catch (EntryPointNotFoundException ex) {
                handle.Dispose();
                throw new IOException("Cannot check the file type on this platform.", ex);
            } catch {
                handle.Dispose();
                throw;
            }
#else
            return new FileStream(path, FileMode.Open, FileAccess.Read, share, bufferSize);
#endif
        }

#if NET10_0_OR_GREATER
        // On Unix the displaced file must land at the staging name in the same
        // operation. A backup link followed by rename can miss a concurrent writer.
        internal static void Exchange(string stage, string path) {
            try {
                const int currentDirectory = -100;
                int result = OperatingSystem.IsMacOS()
                    ? RenameMac(stage, path, 2) // RENAME_SWAP
                    : RenameLinux(currentDirectory, stage, currentDirectory, path, 2); // RENAME_EXCHANGE
                if (result != 0) { throw Failure(path); }
            } catch (EntryPointNotFoundException ex) {
                throw new IOException("This platform cannot safely exchange files.", ex);
            }
        }

        private static IOException Failure(string path) => new IOException(path + ": " + new Win32Exception(Marshal.GetLastPInvokeError()).Message);

        [StructLayout(LayoutKind.Explicit, Size = 256)]
        private struct LinuxStat { [FieldOffset(28)] public ushort Mode; }

        [StructLayout(LayoutKind.Explicit, Size = 144)]
        private struct DarwinStat { [FieldOffset(4)] public ushort Mode; }

        [DllImport("libc", EntryPoint = "flock", SetLastError = true)]
        private static extern int Flock(int fd, int operation);
        [DllImport("libc", EntryPoint = "open", SetLastError = true)]
        private static extern int OpenFile(string path, int flags);
        [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
        private static extern int Statx(int fd, string path, int flags, uint mask, out LinuxStat stat);
        [DllImport("libc", EntryPoint = "fstat$INODE64", SetLastError = true)]
        private static extern int IntelStat(int fd, out DarwinStat stat);
        [DllImport("libc", EntryPoint = "fstat", SetLastError = true)]
        private static extern int AppleStat(int fd, out DarwinStat stat);
        [DllImport("libc", EntryPoint = "renameat2", SetLastError = true)]
        private static extern int RenameLinux(int oldDirectory, string stage, int newDirectory, string path, uint flags);
        [DllImport("libc", EntryPoint = "renamex_np", SetLastError = true)]
        private static extern int RenameMac(string stage, string path, uint flags);
#endif
    }
}
