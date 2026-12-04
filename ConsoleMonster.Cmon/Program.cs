using System;
using System.IO;
using System.Text;
using ConsoleMonster.CLI.Prompt;

namespace ConsoleMonster.Cmon {
    internal static class Program {
        private static int Main(string[] args) {
            // Shells read the prompt as UTF-8 bytes. Writing the stream directly leaves the console's code page alone,
            // which the shell that started this process shares.
            var encoding = new UTF8Encoding(false);
            using var output = new StreamWriter(Console.OpenStandardOutput(), encoding) { NewLine = "\n" };
            using var error = new StreamWriter(Console.OpenStandardError(), encoding) { NewLine = "\n" };
            string executable = Environment.ProcessPath ?? "cmon";
            return CmonApp.Run(args, output, error, executable);
        }
    }
}
