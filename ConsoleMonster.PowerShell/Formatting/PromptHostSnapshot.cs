using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;
using System.Management.Automation.Runspaces;
using System.Runtime.InteropServices;
using System.Security.Principal;
using ConsoleMonster.Prompts;
using ConsoleMonster.Capabilities;

namespace ConsoleMonster.PowerShell {
    internal sealed class PromptHostSnapshot {
        private static readonly string[] Variables = { "VIRTUAL_ENV", "CONDA_DEFAULT_ENV", "PYENV_VERSION", "AWS_PROFILE", "AWS_DEFAULT_PROFILE",
            "AWS_CONFIG_FILE", "CLOUDSDK_CONFIG", "CLOUDSDK_CORE_PROJECT", "CLOUDSDK_ACTIVE_CONFIG_NAME", "AZURE_CONFIG_DIR", "KUBECONFIG",
            "SSH_CONNECTION", "SSH_CLIENT", "SSH_TTY", "LOGNAME", "APPDATA", "RUSTUP_TOOLCHAIN" };
        private static readonly bool Elevated = IsElevated();
        private readonly SessionState _session;
        private readonly Runspace? _runspace;
        private string? _lastApplication;
        private bool _native;

        internal PromptHostSnapshot(SessionState session, Runspace? runspace) {
            _session = session;
            _runspace = runspace;
        }

        internal PromptContext Capture(PromptConfiguration configuration, PromptEngine segments, bool succeeded) {
            PathInfo location = _session.Path.CurrentLocation;
            TerminalProfile profile = Terminal.GetCurrentProfile();
            PSObject? history = null;
            int jobs = 0;
            if ((configuration.ShellIntegration && PromptShellIntegration.Supports(profile))
                || configuration.Left.Concat(configuration.Right).Any(name => name == "status" || name == "duration" || name == "jobs")) {
                using var query = System.Management.Automation.PowerShell.Create(RunspaceMode.CurrentRunspace);
                query.AddCommand("Microsoft.PowerShell.Core\\Get-History").AddParameter("Count", 1);
                bool wantJobs = configuration.Left.Contains("jobs") || configuration.Right.Contains("jobs");
                if (wantJobs) { query.AddStatement().AddCommand("Microsoft.PowerShell.Core\\Get-Job").AddParameter("State", JobState.Running); }
                foreach (PSObject item in query.Invoke()) {
                    if (item.BaseObject is Job) { jobs++; }
                    else { history = item; }
                }
            }
            TimeSpan duration = TimeSpan.Zero;
            long historyId = 0;
            int? exitCode = null;
            if (history != null) {
                historyId = Convert.ToInt64(history.Properties["Id"]?.Value);
                if (history.Properties["StartExecutionTime"]?.Value is DateTime start
                    && history.Properties["EndExecutionTime"]?.Value is DateTime finish && finish >= start) { duration = finish - start; }
                if (history.Properties["CommandLine"]?.Value is string line && WasNative(line)
                    && _session.PSVariable.GetValue("global:LASTEXITCODE") is int code) { exitCode = code; }
            }
            ErrorRecord? error = !succeeded && _session.PSVariable.GetValue("global:Error") is IList errors && errors.Count > 0
                ? errors[0] as ErrorRecord : null;
            if (error?.InvocationInfo?.HistoryId != historyId) { error = null; }
            var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string variable in Variables) {
                if (Environment.GetEnvironmentVariable(variable) is string value) { environment[variable] = value; }
            }
            if (configuration.Hints || configuration.Left.Contains("azure") || configuration.Right.Contains("azure")
                || configuration.Transient?.Contains("azure") == true) {
                string? activeSubscription = ActiveAzureSubscription();
                if (activeSubscription != null) { environment["AZURE_POWERSHELL_SUBSCRIPTION"] = activeSubscription; }
            }
            var version = _session.PSVariable.GetValue("PSVersionTable") as IDictionary;
            if (profile.Glyphs == GlyphTier.Full && ConsoleSettings.Get("Glyphs").Value == "Auto") { profile = profile.WithGlyphs(GlyphTier.Basic); }
            return new PromptContext(location.Path, profile, Terminal.Theme, DateTimeOffset.Now,
                location.ProviderPath, location.Provider.Name, Convert.ToString(_session.PSVariable.GetValue("HOME")), succeeded,
                exitCode, error?.CategoryInfo.Category.ToString(), error?.Exception.GetType().FullName,
                error?.CategoryInfo.TargetName, duration, historyId, Environment.UserName, Environment.MachineName, Elevated,
                environment.ContainsKey("SSH_CONNECTION") || environment.ContainsKey("SSH_CLIENT") || environment.ContainsKey("SSH_TTY"),
                Convert.ToInt32(_session.PSVariable.GetValue("nestedPromptLevel")), _runspace?.Debugger?.InBreakpoint == true, jobs,
                Convert.ToString(version?["PSEdition"]), Version.TryParse(Convert.ToString(version?["PSVersion"]), out Version? shellVersion) ? shellVersion : null,
                environment, environment.TryGetValue("LOGNAME", out string? user) ? user : null, segments.IsGitWorkTree(location.ProviderPath));
        }

        private string? ActiveAzureSubscription() {
            CommandInfo? command = _session.InvokeCommand.GetCommands("Get-AzContext", CommandTypes.Cmdlet, nameIsPattern: true)
                .FirstOrDefault(candidate => candidate.ModuleName == "Az.Accounts");
            if (command == null) { return null; }
            using var query = System.Management.Automation.PowerShell.Create(RunspaceMode.CurrentRunspace);
            try {
                // The default Get-AzContext reads the loaded session's local context and needs no sign-in.
                PSObject? context = query.AddCommand("Az.Accounts\\Get-AzContext").AddParameter("ErrorAction", ActionPreference.Ignore).Invoke().FirstOrDefault();
                object? subscription = context?.Properties["Subscription"]?.Value;
                return subscription == null ? null : PSObject.AsPSObject(subscription).Properties["Name"]?.Value as string;
            } catch (RuntimeException) { return null; }
        }

        private bool WasNative(string commandLine) {
            if (!string.Equals(_lastApplication, commandLine, StringComparison.Ordinal)) {
                ScriptBlockAst syntax = Parser.ParseInput(commandLine, out _, out _);
                _native = syntax.EndBlock?.Statements.LastOrDefault() is PipelineAst pipeline
                    && pipeline.PipelineElements.LastOrDefault() is CommandAst command
                    && command.GetCommandName() is string name
                    && _session.InvokeCommand.GetCommand(name, CommandTypes.All)?.CommandType == CommandTypes.Application;
                _lastApplication = commandLine;
            }
            return _native;
        }

        private static bool IsElevated() {
#if NET8_0_OR_GREATER
            if (OperatingSystem.IsWindows()) { return IsWindowsElevated(); }
#else
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) { return IsWindowsElevated(); }
#endif
            return geteuid() == 0;
        }

#if NET8_0_OR_GREATER
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
        private static bool IsWindowsElevated() {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        [DllImport("libc")]
        private static extern uint geteuid();
    }
}
