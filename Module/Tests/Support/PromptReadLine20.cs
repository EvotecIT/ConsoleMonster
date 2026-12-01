using System;
using System.Collections.Generic;

namespace PromptFixture {
    /// <summary>The dispatch entry PSReadLine 2.0 stores for each key.</summary>
    public sealed class KeyHandler {
        public Action<ConsoleKeyInfo?, object> Action;
        public string BriefDescription;
    }

    /// <summary>The PSReadLine 2.0 members the prompt uses: a ConsoleKeyInfo-keyed dispatch table and static handlers.</summary>
    public sealed class PSConsoleReadLine {
        private static readonly PSConsoleReadLine _singleton = new PSConsoleReadLine();
        private readonly Dictionary<ConsoleKeyInfo, KeyHandler> _dispatchTable = new Dictionary<ConsoleKeyInfo, KeyHandler>();

        public static string Buffer = string.Empty;
        public static int NativeCalls;

        public static Dictionary<ConsoleKeyInfo, KeyHandler> Table { get { return _singleton._dispatchTable; } }

        public static ConsoleKeyInfo Key(string chord) {
            return chord == "Enter" ? new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false)
                : new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false);
        }

        public static void SetKeyHandler(string[] key, Action<ConsoleKeyInfo?, object> handler, string briefDescription, string longDescription) {
            foreach (string chord in key) {
                _singleton._dispatchTable[Key(chord)] = new KeyHandler { Action = handler, BriefDescription = briefDescription };
            }
        }

        public static void InvokePrompt(ConsoleKeyInfo? key, object arg) { }

        public static void GetBufferState(out string input, out int cursor) {
            input = Buffer;
            cursor = Buffer.Length;
        }

        public static void AcceptLine(ConsoleKeyInfo? key, object arg) { NativeCalls++; }

        public static void SelfInsert(ConsoleKeyInfo? key, object arg) { NativeCalls++; }
    }
}
