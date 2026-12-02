using System;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Reflection;
using System.Runtime.InteropServices;
using ConsoleMonster.Capabilities;

namespace ConsoleMonster.PowerShell.Display;

/// <summary>Conservative host routing shared by embedded default display consumers.</summary>
internal static class DefaultDisplayHostGate {
    /// <summary>Returns false when transcript state cannot be positively read as inactive.</summary>
    public static bool IsTranscriptInactive(object? hostUserInterface) {
        if (hostUserInterface == null) { return false; }
        try {
            PropertyInfo? property = hostUserInterface.GetType().GetProperty("IsTranscribing", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return property != null && property.PropertyType == typeof(bool) && property.GetIndexParameters().Length == 0
                && property.GetValue(hostUserInterface, null) is bool active && !active;
        } catch (Exception) { return false; }
    }
    /// <summary>Accepts only an automatic local ConsoleHost sink with known inactive recording.</summary>
    public static bool CanRender(PSCmdlet sink, bool topLevel, bool transcript, TerminalProfile profile) => Reason(sink, topLevel, transcript, profile) == null;
    /// <summary>Why default views stay native for this sink, or null when they can render. Used for the verbose explanation.</summary>
    public static string? Reason(PSCmdlet sink, bool topLevel, bool transcript, TerminalProfile profile) {
        if (sink == null) { return "there is no output sink"; }
        if (Environment.GetEnvironmentVariable("CONSOLEMONSTER_DEFAULT_VIEWS") == "0") { return "CONSOLEMONSTER_DEFAULT_VIEWS is 0"; }
        if (!topLevel) { return "the output is not the host's own output for a submitted command (an explicit Out-Default in a script stays native)"; }
        if (sink.Host?.Name != "ConsoleHost") { return "the host is '" + sink.Host?.Name + "', not the PowerShell console host"; }
        if (transcript || !IsTranscriptInactive(sink.Host?.UI)) { return "a transcript is recording, or its state cannot be read"; }
        if (Runspace.DefaultRunspace == null || Runspace.DefaultRunspace.ConnectionInfo != null) { return "the runspace is remote"; }
        foreach (string name in new[] { "CI", "TF_BUILD", "GITHUB_ACTIONS", "GITLAB_CI", "CODEX_CI" }) {
            string? value = Environment.GetEnvironmentVariable(name);
            if (!string.IsNullOrEmpty(value) && value != "0" && !value.Equals("false", StringComparison.OrdinalIgnoreCase)) { return "the " + name + " environment variable marks a CI run"; }
        }
        if (profile == null) { return "the terminal profile is unknown"; }
        if (profile.IsOutputRedirected) { return "output is redirected"; }
        if (profile.IsContinuousIntegration) { return "the terminal profile is a CI log"; }
        if (profile.Kind == TerminalKind.VisualStudioCode) { return "the VS Code output pane is not a console"; }
        if (!SupportsPhysicalProfile(profile)) { return "standard output is not a console"; }
        try {
            if (Console.IsOutputRedirected || Console.IsErrorRedirected) { return "output or errors are redirected"; }
            if (!Terminal.IsConsole(Terminal.Target)) { return "ConsoleMonster's output target is not the console"; }
            if (sink.SessionState.PSVariable.GetValue("PSSenderInfo") != null) { return "the session is remote"; }
        } catch (Exception) { return "the console state cannot be read"; }
        return null;
    }
    /// <summary>Checks profile safety independently of colour mode; real runspace/host checks still apply.</summary>
    public static bool SupportsPhysicalProfile(TerminalProfile profile) => profile != null
        && !profile.IsOutputRedirected && !profile.IsContinuousIntegration && profile.Kind != TerminalKind.VisualStudioCode
        // IsConsoleHandle describes GetConsoleMode on Windows; a Unix tty never sets it.
        // Read the actual stdout route so an overridden profile cannot turn a pipe into a tty.
        && (profile.IsConsoleHandle || IsUnixTerminal());

    private static bool IsUnixTerminal() {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && !RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) { return false; }
        try { return !Console.IsOutputRedirected; } catch (Exception) { return false; }
    }
}
