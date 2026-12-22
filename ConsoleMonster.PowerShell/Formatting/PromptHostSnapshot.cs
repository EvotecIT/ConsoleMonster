using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Runtime.InteropServices;
using System.Security.Principal;
using ConsoleMonster.Prompts;
using ConsoleMonster.Capabilities;
using Microsoft.PowerShell.Commands;

namespace ConsoleMonster.PowerShell {
    internal sealed class PromptHostSnapshot {
        private static readonly string[] Variables = { "VIRTUAL_ENV", "CONDA_DEFAULT_ENV", "PYENV_VERSION", "AWS_PROFILE", "AWS_DEFAULT_PROFILE",
            "AWS_CONFIG_FILE", "CLOUDSDK_CONFIG", "CLOUDSDK_CORE_PROJECT", "CLOUDSDK_ACTIVE_CONFIG_NAME", "AZURE_CONFIG_DIR", "KUBECONFIG",
            "SSH_CONNECTION", "SSH_CLIENT", "SSH_TTY", "LOGNAME", "APPDATA", "RUSTUP_TOOLCHAIN",
            "JAVA_HOME", "JENV_VERSION", "RBENV_VERSION", "TF_WORKSPACE", "TF_DATA_DIR", "DOCKER_HOST", "DOCKER_CONTEXT", "DOCKER_CONFIG" };
        private static readonly bool Elevated = IsElevated();
        private readonly SessionState _session;
        private readonly Runspace? _runspace;
        private readonly PromptRunspaceState _state;
        private object? _lastExitValue;
        private long _lastHistoryId;
        private int? _nativeExit;

        internal PromptHostSnapshot(SessionState session, Runspace? runspace, object engine) {
            _session = session;
            _runspace = runspace;
            _state = new PromptRunspaceState(runspace, engine);
            _lastExitValue = _session.PSVariable.GetValue("global:LASTEXITCODE");
        }

        internal CmdletInfo? ReadLine => _state.LoadedCmdlet("PSReadLine", "Get-PSReadLineOption");

        internal bool IsNested => Nesting > 0 || Debugging;
        private int Nesting => Convert.ToInt32(_session.PSVariable.GetValue("nestedPromptLevel"));
        internal bool Debugging => _runspace?.Debugger?.InBreakpoint == true;

        internal PromptContext Capture(PromptConfiguration configuration, PromptEngine segments, bool succeeded) {
            PathInfo location = _session.Path.CurrentLocation;
            TerminalProfile profile = Terminal.GetCurrentProfile();
            var active = configuration.Left.Concat(configuration.Right).Concat(configuration.Transient ?? Array.Empty<string>());
            int jobs = active.Contains("jobs") ? _state.RunningJobs() : 0;
            HistoryInfo? history = _state.History();
            long historyId = history?.Id ?? 0;
            TimeSpan duration = history != null && history.EndExecutionTime >= history.StartExecutionTime
                ? history.EndExecutionTime - history.StartExecutionTime : TimeSpan.Zero;
            object? exitValue = _session.PSVariable.GetValue("global:LASTEXITCODE");
            if (historyId != _lastHistoryId) {
                // The native processor writes a new boxed exit value even when the numeric code repeats.
                _nativeExit = !ReferenceEquals(exitValue, _lastExitValue) && exitValue is int code ? code : (int?)null;
                _lastHistoryId = historyId;
            }
            _lastExitValue = exitValue;
            ErrorRecord? error = !succeeded && _session.PSVariable.GetValue("global:Error") is IList errors && errors.Count > 0
                ? errors[0] as ErrorRecord : null;
            if (error?.InvocationInfo?.HistoryId != historyId) { error = null; }
            var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string variable in Variables) {
                if (Environment.GetEnvironmentVariable(variable) is string value) { environment[variable] = value; }
            }
            if (configuration.Hints || active.Contains("azure")) {
                string? activeSubscription = _state.AzureSubscription();
                if (activeSubscription != null) { environment["AZURE_POWERSHELL_SUBSCRIPTION"] = activeSubscription; }
            }
            var version = _session.PSVariable.GetValue("PSVersionTable") as IDictionary;
            // Powerline symbols only where the font is known to have them; half blocks elsewhere (TerminalProfile.PowerlineGlyphs).
            profile = PowerlineGlyphs.ForPrompt(profile, ConsoleSettings.Get("Glyphs").Value);
            return new PromptContext(location.Path, profile, Terminal.Theme, DateTimeOffset.Now,
                location.ProviderPath, location.Provider.Name, Convert.ToString(_session.PSVariable.GetValue("HOME")), succeeded,
                _nativeExit, error?.CategoryInfo.Category.ToString(), error?.Exception.GetType().FullName,
                error?.CategoryInfo.TargetName, duration, historyId, Environment.UserName, Environment.MachineName, Elevated,
                environment.ContainsKey("SSH_CONNECTION") || environment.ContainsKey("SSH_CLIENT") || environment.ContainsKey("SSH_TTY"),
                Nesting, Debugging, jobs,
                Convert.ToString(version?["PSEdition"]), Version.TryParse(Convert.ToString(version?["PSVersion"]), out Version? shellVersion) ? shellVersion : null,
                environment, environment.TryGetValue("LOGNAME", out string? user) ? user : null, segments.IsGitWorkTree(location.ProviderPath));
        }

        private static bool IsElevated() {
#if NET10_0_OR_GREATER
            if (OperatingSystem.IsWindows()) { return IsWindowsElevated(); }
#else
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) { return IsWindowsElevated(); }
#endif
            return geteuid() == 0;
        }

#if NET10_0_OR_GREATER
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
