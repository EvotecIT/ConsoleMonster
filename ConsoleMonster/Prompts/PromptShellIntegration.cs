using System;
using System.Globalization;
using ConsoleMonster.Capabilities;

namespace ConsoleMonster.Prompts {
    internal static class PromptShellIntegration {
        private const string Osc = "\u001b]";
        private const string End = "\u001b\\";

        internal static bool Supports(TerminalProfile profile) {
            if (profile.Mode != OutputMode.Interactive || !profile.SupportsVirtualTerminal || profile.IsAccessible) { return false; }
            switch (profile.Kind) {
                case TerminalKind.WindowsTerminal: case TerminalKind.VisualStudioCode: case TerminalKind.ITerm2:
                case TerminalKind.WezTerm: case TerminalKind.Kitty: case TerminalKind.Ghostty: return true;
                default: return false;
            }
        }

        internal static string Start(PromptContext context, bool previousCommand) {
            string marks = previousCommand
                ? Osc + "133;D;" + (context.ExitCode ?? (context.Succeeded ? 0 : 1)).ToString(CultureInfo.InvariantCulture) + End
                : string.Empty;
            string? directory = context.IsFileSystem ? FileUrl(context.ProviderPath, context.Host) : null;
            if (directory != null) {
                marks += Osc + "7;" + directory + End;
                if (context.Terminal.Kind == TerminalKind.WindowsTerminal) {
                    var path = new System.Text.StringBuilder();
                    foreach (char character in context.ProviderPath) { if (!char.IsControl(character) && character != '"') { path.Append(character); } }
                    marks += Osc + "9;9;\"" + path + "\"" + End;
                }
            }
            return marks + Osc + "133;A" + End;
        }

        internal static string? FileUrl(string path, string? host = null) {
            if (path.Length == 0) { return null; }
            if (path[0] == '/' && !path.StartsWith("//", StringComparison.Ordinal)) {
                string escaped = string.Join("/", Array.ConvertAll(path.Split('/'), Uri.EscapeDataString));
                return "file://" + (Uri.CheckHostName(host ?? string.Empty) != UriHostNameType.Unknown ? host : string.Empty) + escaped;
            }
            if (!Uri.TryCreate(path, UriKind.Absolute, out Uri? file) || !file.IsFile) { return null; }
            return string.IsNullOrEmpty(file.Host) && Uri.CheckHostName(host ?? string.Empty) != UriHostNameType.Unknown
                ? new UriBuilder(file) { Host = host! }.Uri.AbsoluteUri : file.AbsoluteUri;
        }

        internal static string Input => Osc + "133;B" + End;
        internal static string Output => Osc + "133;C" + End;
    }
}
