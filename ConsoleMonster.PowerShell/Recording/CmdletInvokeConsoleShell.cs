using System;
using System.Management.Automation;
using System.Threading;
using ConsoleMonster.Interactive;
using ConsoleMonster.PowerShell.Display;
using ConsoleMonster.Sessions;

namespace ConsoleMonster.PowerShell {
    /// <summary>Starts a PowerShell session that keeps everything the last command showed, so you can copy it as text.</summary>
    /// <remarks>
    /// <para>Copy-ConsoleLastOutput and Get-ConsoleLastOutput -AsText normally return what passed through PowerShell. In this session they return what the terminal showed, so warnings, Write-Host and programs such as git and dotnet are included. Type exit to return to the session you came from.</para>
    /// <para>What is kept
    /// ------------</para>
    /// <para>The text of the last command that showed anything, as it looked when the command ended: a progress line that was redrawn counts once, text that was erased is gone, and a line that wrapped at the edge is one line again. Full-screen programs such as vim leave nothing. A command that replaces your prompt may keep the upper lines of the new prompt once. Your input is not kept, except where the terminal echoes it to a running program. The text stays in memory, is replaced when another command shows something and is gone when the session ends. Nothing is written to disk. Use Invoke-ConsoleRecording to record a session to a file.</para>
    /// <para>The session
    /// -----------</para>
    /// <para>It is a new process of the same PowerShell in the current folder. It runs your profile, but does not see variables, functions or modules of the session you came from. To start every terminal this way, add the command to the terminal's own settings rather than to your profile, which the new session runs as well. $LASTEXITCODE holds the session's exit code afterwards.</para>
    /// <para>What it needs
    /// -------------</para>
    /// <para>A terminal and PSReadLine, which PowerShell loads itself in a terminal. Windows needs Windows 10 version 1809 or later.</para>
    /// </remarks>
    /// <example>
    ///   <para>Copy the output of a native program</para>
    ///   <code>
    /// Invoke-ConsoleShell
    /// git status
    /// Copy-ConsoleLastOutput</code>
    /// </example>
    /// <example>
    ///   <para>Keep longer output</para>
    ///   <code>Invoke-ConsoleShell -LineLimit 50000</code>
    /// </example>
    [Cmdlet(VerbsLifecycle.Invoke, "ConsoleShell", HelpUri = "https://consolemonster.dev/powershell/commands/invoke-consoleshell/")]
    [OutputType(typeof(void))]
    public sealed class CmdletInvokeConsoleShell : NoPipelineInputCmdlet {
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();

        /// <summary><para type="description">How many lines to keep of one command's output, counted as rows of the terminal. Of longer output the last lines are kept.</para></summary>
        [Parameter]
        [ValidateRange(100, 1000000)]
        [PSDefaultValue(Help = "10000")]
        public int LineLimit { get; set; } = 10000;

        /// <summary><para type="description">Starts the session without your profile.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoProfile { get; set; }

        /// <inheritdoc />
        protected override void EndProcessing() {
            try {
                if (ShellOutputClient.Current != null) {
                    ThrowTerminatingError(new ErrorRecord(new InvalidOperationException("This is already a recorded shell. Type exit to leave it."), "AlreadyInRecordedShell", ErrorCategory.InvalidOperation, null));
                }
                if (Console.IsInputRedirected || Console.IsOutputRedirected || Host.Name != "ConsoleHost") {
                    ThrowTerminatingError(new ErrorRecord(new InvalidOperationException("A recorded shell needs a terminal with PowerShell's own console host."), "TerminalRequired", ErrorCategory.InvalidOperation, null));
                }
                SessionRecordingOptions options = new SessionRecordingOptions {
                    Shell = System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName,
                    WorkingDirectory = SessionState.Path.CurrentFileSystemLocation.ProviderPath
                };
                options.Arguments.Add("-NoLogo");
                if (NoProfile.IsPresent) { options.Arguments.Add("-NoProfile"); }
                options.Arguments.Add("-NoExit");
                options.Arguments.Add("-Command");
                options.Arguments.Add("Import-Module " + CommandLine.QuotePowerShell(PSModuleImport.PathFor(this))
                    + "; [ConsoleMonster.PowerShell.CmdletInvokeConsoleShell]::Connect($ExecutionContext.SessionState, $Host)");
                string? title = Title(null);
                try { SessionState.PSVariable.Set("global:LASTEXITCODE", RecordedShell.Run(options, LineLimit, _stop.Token)); }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
                catch (Exception error) when (error is InvalidOperationException || error is System.IO.IOException || error is PlatformNotSupportedException || error is System.ComponentModel.Win32Exception) {
                    ThrowTerminatingError(new ErrorRecord(error, "RecordedShellFailed", ErrorCategory.OpenError, options.Shell));
                }
                finally { Title(title); }
            } finally { _stop.Dispose(); }
        }

        // Returns the window's title and sets a new one when there is one.
        private string? Title(string? value) {
            try {
                string title = Host.UI.RawUI.WindowTitle;
                if (!string.IsNullOrEmpty(value)) { Host.UI.RawUI.WindowTitle = value; }
                return title;
            } catch (Exception error) when (error is System.IO.IOException || error is NotSupportedException || error is NotImplementedException) { return null; }
        }

        /// <summary>Called by the new session once its profile has run.</summary>
        /// <param name="session">The session's global state.</param>
        /// <param name="host">The session's host.</param>
        public static void Connect(SessionState session, System.Management.Automation.Host.PSHost host) {
            if (session == null) { throw new ArgumentNullException(nameof(session)); }
            if (host == null) { throw new ArgumentNullException(nameof(host)); }
            ShellOutputClient? shell;
            try { shell = ShellOutputClient.Connect(); }
            catch (Exception error) when (error is System.IO.IOException || error is UnauthorizedAccessException) {
                host.UI.WriteWarningLine("This session keeps no output. " + error.Message);
                return;
            }
            if (shell == null) { return; }
            if (!RecordedShellMarks.Install(shell, session)) {
                ShellOutputClient.Disconnect();
                host.UI.WriteWarningLine("PSReadLine is not loaded, so this session cannot tell commands apart and keeps no output.");
                return;
            }
            host.UI.WriteLine("Recorded shell: Copy-ConsoleLastOutput copies everything the last command showed. Type exit to leave.");
        }

        /// <inheritdoc />
        protected override void StopProcessing() {
            try { _stop.Cancel(); } catch (ObjectDisposedException) { }
        }
    }
}
