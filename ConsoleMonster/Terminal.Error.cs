using System;
using System.IO;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Layout;
using ConsoleMonster.Output;

namespace ConsoleMonster {
    public static partial class Terminal {
        /// <summary>
        /// A target for standard error with the same capability decisions as standard output: when standard error is
        /// redirected it gets the redirected profile (<see cref="TerminalProfile.WithRedirectedOutput"/>: no colour, word
        /// status markers, whole lines); on a terminal it keeps the console's colours and glyphs and writes append-only
        /// lines. Use it with <see cref="Use"/> for a block of output, or call <see cref="WriteError"/>.
        /// </summary>
        public static ITerminalTarget ErrorTarget => ErrorTargetFor(Console.Error, Console.IsErrorRedirected, GetConsoleProfile(), Theme);

        internal static ITerminalTarget ErrorTargetFor(TextWriter writer, bool redirected, TerminalProfile console, Styling.ITheme theme) {
            TerminalProfile profile = redirected ? console.WithRedirectedOutput() : console.Mode == OutputMode.Interactive ? console.WithMode(OutputMode.Stream) : console;
            return new WriterTarget(writer, profile) { Theme = theme };
        }

        /// <summary>Writes a widget once to standard error (see <see cref="ErrorTarget"/>), for warnings and errors that must not mix with data on standard output.</summary>
        /// <param name="widget">The widget, such as a status list or an exception view.</param>
        public static void WriteError(IWidget widget) {
            if (widget == null) { throw new ArgumentNullException(nameof(widget)); }
            ITerminalTarget target = ErrorTarget;
            Write(widget, GetTargetProfile(target), target.Writer, target.Theme);
        }

        /// <summary>Writes one line of markup to standard error (see <see cref="ErrorTarget"/>).</summary>
        /// <param name="markup">The markup, for example <c>[warn]Development build[/]</c>.</param>
        public static void WriteErrorMarkupLine(string markup) {
            if (markup == null) { throw new ArgumentNullException(nameof(markup)); }
            ITerminalTarget target = ErrorTarget;
            WriteMarkup(markup, true, GetTargetProfile(target), target.Writer);
        }
    }
}
