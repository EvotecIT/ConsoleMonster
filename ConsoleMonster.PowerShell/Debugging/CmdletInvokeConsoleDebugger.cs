using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using System.Threading;
using ConsoleMonster.Interactive;

namespace ConsoleMonster.PowerShell {
    /// <summary>Debugs a PowerShell script in a full-screen terminal view.</summary>
    /// <remarks>
    /// <para>Invoke-ConsoleDebugger runs a script file or script block and stops before its first statement. The screen shows the source with the line about to run, the variables of the selected stack frame, the call stack, the breakpoints and the script's output. It needs only a terminal, so it works over SSH and on Server Core.</para>
    /// <para>Keys
    /// ----</para>
    /// <para>The function keys are the ones Visual Studio Code uses, and the letters are for terminals that keep function keys to themselves. F5 or c continues, F10 or v steps over, F11 or s steps into, Shift+F11 or o steps out, and Shift+F5 or q stops the script. F9 or b sets a breakpoint, Shift+F9 or B gives it a condition, F6 or p pauses a running script, and F7 or e stops where an error is thrown. A colon goes to the expression line, which runs PowerShell in the scope where the script stopped. Escape leaves.</para>
    /// <para>Where the script runs
    /// ---------------------</para>
    /// <para>The script runs in a session of its own, in the current folder. It loads modules as usual but does not see variables, functions or aliases defined in your session, and cannot change them. Pass what it needs with Parameters or ArgumentList. Read-Host, Get-Credential and mandatory parameters ask in a dialog.</para>
    /// <para>Without a terminal
    /// ------------------</para>
    /// <para>Redirected output, CI and non-interactive sessions print the source once with its breakpoints marked. The script does not run, and a warning says so. Scripted input, such as a test supplies, counts as a terminal, so the script can run there.</para>
    /// </remarks>
    /// <example>
    /// <para>Debug a script with parameters</para>
    /// <code>Invoke-ConsoleDebugger ./deploy.ps1 -Parameters @{ Server = 'web01'; Retries = 3 }</code>
    /// </example>
    /// <example>
    /// <para>Run to a line, and stop where an error is thrown</para>
    /// <code>Invoke-ConsoleDebugger ./deploy.ps1 -Breakpoint 42 -NoInitialStop -StopOnError</code>
    /// </example>
    /// <example>
    /// <para>Debug a script block and keep its output</para>
    /// <code>
    /// $totals = Invoke-ConsoleDebugger -PassThru -ArgumentList 5 -ScriptBlock {
    ///     param($Count)
    ///     foreach ($i in 1..$Count) { $i * $i }
    /// }</code>
    /// </example>
    [Cmdlet(VerbsLifecycle.Invoke, "ConsoleDebugger", DefaultParameterSetName = "File", HelpUri = "https://consolemonster.dev/powershell/commands/invoke-consoledebugger/")]
    [OutputType(typeof(PSObject))]
    public sealed class CmdletInvokeConsoleDebugger : NoPipelineInputCmdlet {
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();

        /// <summary><para type="description">The script file to debug.</para></summary>
        [Parameter(Mandatory = true, Position = 0, ParameterSetName = "File")]
        [ValidateNotNullOrEmpty]
        public string ScriptPath { get; set; } = null!;

        /// <summary><para type="description">The script block to debug. A block from a saved script shows that whole file.</para></summary>
        [Parameter(Mandatory = true, Position = 0, ParameterSetName = "ScriptBlock")]
        public ScriptBlock ScriptBlock { get; set; } = null!;

        /// <summary><para type="description">The script's parameters, by name. Values keep their type.</para></summary>
        [Parameter]
        public Hashtable? Parameters { get; set; }

        /// <summary><para type="description">Arguments passed to the script by position.</para></summary>
        [Parameter]
        public object[]? ArgumentList { get; set; }

        /// <summary><para type="description">Lines to stop at. A line that never runs, such as a comment, moves to the next one that does. Add conditions on the screen.</para></summary>
        [Parameter]
        [ValidateRange(1, int.MaxValue)]
        public int[]? Breakpoint { get; set; }

        /// <summary><para type="description">Runs until a breakpoint, an error with StopOnError, or a pause, instead of stopping before the first statement.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoInitialStop { get; set; }

        /// <summary><para type="description">Stops where an error is thrown, also when the script catches it. F7 or e changes it on the screen.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter StopOnError { get; set; }

        /// <summary><para type="description">Returns what the script wrote to the pipeline, after the debugger closes. Only the last run counts, up to the point where it ended.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter PassThru { get; set; }

        /// <summary><para type="description">Disables optional terminal mouse reporting while retaining keyboard operation.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoMouse { get; set; }

        /// <inheritdoc />
        protected override void EndProcessing() {
            try { Debug(); } finally { _stop.Dispose(); }
        }

        private void Debug() {
            using (DebugTarget target = Target()) {
                DebugBreakpoint[] breakpoints = Breakpoints(target);
                InteractiveOptions interactive = PSInteractive.Options(this, null);
                if (ConsoleApp.IsSnapshot(interactive)) {
                    interactive.PrintSnapshot(DebuggerScreen.Listing(target, breakpoints));
                    WriteWarning("The script was not run, because debugging needs an interactive terminal.");
                    return;
                }
                DebugSessionOptions options = new DebugSessionOptions {
                    Parameters = Parameters, Arguments = ArgumentList, StopAtStart = !NoInitialStop.IsPresent, PassThru = PassThru.IsPresent,
                    Folder = SessionState.Path.CurrentFileSystemLocation.ProviderPath, MaskSecrets = SecretMasking.Enabled(this)
                };
                DebuggerScreen screen = new DebuggerScreen(target, options, breakpoints, StopOnError.IsPresent, Host);
                const string unfinished = "The script has not finished: it is in a call that cannot be interrupted, and ends when that call returns.";
                try { screen.Run(interactive, !NoMouse.IsPresent, _stop.Token); }
                catch (OperationCanceledException) {
                    // A stopped command has no warning stream any more; the host still shows what it is given.
                    // Not an exception filter: that would run before the screen knows whether the script ended.
                    if (screen.Abandoned) { Host.UI.WriteWarningLine(unfinished); }
                    throw;
                }
                if (screen.Abandoned) { WriteWarning(unfinished + (PassThru.IsPresent ? " PassThru returns only what it wrote so far." : "")); }
                if (screen.Session.State == DebugState.Failed && screen.Session.Failure != null) { WriteError(screen.Session.Failure); }
                if (PassThru.IsPresent) { WriteObject(screen.Session.Results, true); }
            }
        }

        private DebugTarget Target() {
            if (ParameterSetName == "ScriptBlock") { return DebugTarget.ForBlock(ScriptBlock); }
            string path = SessionState.Path.GetUnresolvedProviderPathFromPSPath(ScriptPath, out ProviderInfo provider, out _);
            if (provider.Name != "FileSystem" || !System.IO.File.Exists(path)) {
                ThrowTerminatingError(new ErrorRecord(new System.IO.FileNotFoundException("The script '" + ScriptPath + "' does not exist.", path), "ScriptNotFound", ErrorCategory.ObjectNotFound, ScriptPath));
            }
            if (!string.Equals(System.IO.Path.GetExtension(path), ".ps1", StringComparison.OrdinalIgnoreCase)) {
                ThrowTerminatingError(new ErrorRecord(new PSArgumentException("Only .ps1 files can be debugged."), "ScriptNotSupported", ErrorCategory.InvalidArgument, ScriptPath));
            }
            return DebugTarget.File(path);
        }

        private DebugBreakpoint[] Breakpoints(DebugTarget target) {
            if (Breakpoint == null || Breakpoint.Length == 0) { return Array.Empty<DebugBreakpoint>(); }
            SortedSet<int> lines = DebugTarget.StatementLines(target.Text);
            List<int> found = new List<int>();
            foreach (int line in Breakpoint) {
                int statement = DebugTarget.Snap(lines, line);
                if (statement == 0) { WriteWarning("Nothing runs on or after line " + line.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", so it has no breakpoint."); }
                else { found.Add(statement); }
            }
            return found.Distinct().Select(line => new DebugBreakpoint(target.Path, line)).ToArray();
        }

        /// <inheritdoc />
        protected override void StopProcessing() {
            try { _stop.Cancel(); } catch (ObjectDisposedException) { }
        }
    }
}
