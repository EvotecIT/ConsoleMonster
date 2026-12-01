using System;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Reflection;
using Microsoft.PowerShell.Commands;

namespace ConsoleMonster.PowerShell {
    /// <summary>Reads the current runspace's existing state without resolving commands or importing modules.</summary>
    internal sealed class PromptRunspaceState {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly object[] LastEntry = { 0L, 1L, new SwitchParameter(true) };
        private static readonly object?[] Running = { JobState.Running, null, false, false, false, null };
        private readonly object? _history;
        private readonly MethodInfo? _getHistory;
        private readonly object? _repository;
        private readonly PropertyInfo? _jobs;
        private readonly object? _jobManager;
        private readonly MethodInfo? _getAdapterJobs;
        private readonly object? _modules;
        private readonly MethodInfo? _getModules;

        internal PromptRunspaceState(Runspace? runspace, object engine) {
            _history = Read(runspace, "History");
            _getHistory = Method(_history, "GetEntries", typeof(long), typeof(long), typeof(SwitchParameter));
            _repository = Read(runspace, "JobRepository");
            _jobs = _repository?.GetType().GetProperty("Jobs", Members);
            _jobManager = Read(runspace, "JobManager");
            _getAdapterJobs = Method(_jobManager, "GetJobsByState", typeof(JobState), typeof(Cmdlet), typeof(bool), typeof(bool), typeof(bool), typeof(string[]));
            _modules = Read(engine, "Modules");
            _getModules = Method(_modules, "GetModules", typeof(string[]), typeof(bool));
        }

        internal HistoryInfo? History() => (Invoke(_getHistory, _history, LastEntry) as HistoryInfo[])?.FirstOrDefault();

        internal int RunningJobs() {
            int ordinary = (_jobs?.GetValue(_repository, null) as IEnumerable<Job>)?.Count(job => job.JobStateInfo.State == JobState.Running) ?? 0;
            return ordinary + ((Invoke(_getAdapterJobs, _jobManager, Running) as ICollection<Job2>)?.Count ?? 0);
        }

        internal CmdletInfo? LoadedCmdlet(string moduleName, string commandName) {
            var loaded = Invoke(_getModules, _modules, new object[] { new[] { moduleName }, false }) as IEnumerable<PSModuleInfo>;
            return loaded?.Select(module => module.ExportedCmdlets.TryGetValue(commandName, out CmdletInfo? cmdlet) ? cmdlet : null)
                .FirstOrDefault(cmdlet => cmdlet != null);
        }

        internal string? AzureSubscription() {
            CmdletInfo? command = LoadedCmdlet("Az.Accounts", "Get-AzContext");
            if (command == null) { return null; }
            using var query = System.Management.Automation.PowerShell.Create(RunspaceMode.CurrentRunspace);
            try {
                PSObject? context = query.AddCommand(command).AddParameter("ErrorAction", ActionPreference.Ignore).Invoke().FirstOrDefault();
                object? subscription = context?.Properties["Subscription"]?.Value;
                return subscription == null ? null : PSObject.AsPSObject(subscription).Properties["Name"]?.Value as string;
            } catch (RuntimeException) { return null; }
        }

        private static object? Read(object? target, string name) => target?.GetType().GetProperty(name, Members)?.GetValue(target, null);
        private static MethodInfo? Method(object? target, string name, params Type[] types) =>
            target?.GetType().GetMethod(name, Members, null, types, null);

        private static object? Invoke(MethodInfo? method, object? target, object?[] args) {
            try { return method?.Invoke(target, args); }
            catch (TargetInvocationException) { return null; }
        }
    }
}
