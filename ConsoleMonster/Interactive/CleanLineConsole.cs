using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Rendering;

namespace ConsoleMonster.Interactive {
    // Titles, choices, defaults and messages are often data, so escape sequences and control characters are removed before
    // they reach a console that would act on them. A line that joins several of them cleans each one first.
    internal sealed class CleanLineConsole : ILineConsole {
        private readonly ILineConsole _console;

        internal CleanLineConsole(ILineConsole console) { _console = console; }

        public void Write(string text) => _console.Write(TextSanitizer.CleanOutput(text));

        public void WriteLine(string text) => _console.WriteLine(TextSanitizer.CleanOutput(text));

        public string? ReadLine() => _console.ReadLine();

        public string? ReadSecret() => _console.ReadSecret();

        public int? Choose(string caption, string message, IReadOnlyList<string> choices, int defaultIndex) =>
            _console.Choose(TextSanitizer.CleanOutput(caption), TextSanitizer.CleanOutput(message), choices.Select(TextSanitizer.CleanOutput).ToArray(), defaultIndex);
    }
}
