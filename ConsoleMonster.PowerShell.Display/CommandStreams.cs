using System;
using System.Collections.Generic;
using System.Management.Automation;
using System.Reflection;

namespace ConsoleMonster.PowerShell.Display {
    /// <summary>
    /// Where the output of a cmdlet goes: a redirection (<c>&gt;</c>, <c>*&gt;</c>, <c>6&gt;</c>), also one written after the
    /// function or script block that calls it. PowerShell gives a cmdlet no public way to ask, so this reads the pipes of its
    /// command runtime, which have the same names in Windows PowerShell 5.1 and PowerShell 7. When they cannot be read, the
    /// output counts as not redirected.
    /// </summary>
    internal static class CommandStreams {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly HashSet<string> TextCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Out-File", "Out-String", "Set-Content", "Add-Content" };

        /// <summary>Whether host output (the information stream) goes to a file, a variable or another stream.</summary>
        internal static bool HostRedirected(PSCmdlet cmdlet) => Read(cmdlet.CommandRuntime, "InformationOutputPipe") != null;

        /// <summary>Whether <c>6&gt;&amp;1</c> joined host output with the output of the command.</summary>
        internal static bool HostJoinsOutput(PSCmdlet cmdlet) => Read(cmdlet.CommandRuntime, "InformationOutputPipe") is object pipe
            && ReferenceEquals(pipe, Read(cmdlet.CommandRuntime, "OutputPipe"));

        /// <summary>
        /// Whether only host output was sent to a file, such as with <c>6&gt;</c>: a Show command then draws into that file,
        /// whatever happens to the output of the code around it.
        /// </summary>
        internal static bool OnlyHostRedirected(PSCmdlet cmdlet) => HostRedirected(cmdlet) && !HostJoinsOutput(cmdlet)
            && (HostGoesToFile(cmdlet) || !ToFile(cmdlet, "OutputPipe"));

        /// <summary>Whether a file receives host output: PowerShell writes each record there as a line of its own.</summary>
        internal static bool HostGoesToFile(PSCmdlet cmdlet) => ToFile(cmdlet, "InformationOutputPipe");

        private static bool ToFile(PSCmdlet cmdlet, string pipe) => Read(Read(cmdlet.CommandRuntime, pipe), "PipelineProcessor") != null;

        /// <summary>
        /// Whether the output is saved as text: redirected to a file with <c>&gt;</c>, or followed by a command that writes text
        /// after the function or script block this cmdlet runs in.
        /// </summary>
        internal static bool OutputSavedAsText(PSCmdlet cmdlet) {
            object? pipe = Read(cmdlet.CommandRuntime, "OutputPipe");
            return Read(pipe, "PipelineProcessor") != null || Next(pipe) is string next && TextCommands.Contains(next);
        }

        /// <summary>Whether the output goes straight to PowerShell's own display.</summary>
        internal static bool OutputOnScreen(PSCmdlet cmdlet) =>
            string.Equals(Next(Read(cmdlet.CommandRuntime, "OutputPipe")), "Out-Default", StringComparison.OrdinalIgnoreCase);

        private static string? Next(object? pipe) => Read(Read(Read(pipe, "DownstreamCmdlet"), "CommandInfo"), "Name") as string;

        private static object? Read(object? source, string name) {
            try {
                return source?.GetType().GetProperty(name, Flags)?.GetValue(source, null);
            } catch (Exception) {
                return null;
            }
        }
    }
}
