using System;
using System.Threading;

namespace ConsoleMonster.Sessions {
    /// <summary>A process with terminal handles. Only the creating recorder owns its lifetime.</summary>
    internal interface IPseudoTerminal : IDisposable {
        int Read(byte[] bytes);
        /// <summary>Writes input. Cancellation also ends a write that waits because the child does not read.</summary>
        void Write(byte[] bytes, CancellationToken cancellation = default);
        void Resize(int width, int height);
        bool HasExited { get; }
        int ExitCode { get; }
        void Stop();
        void Complete();
    }
}
