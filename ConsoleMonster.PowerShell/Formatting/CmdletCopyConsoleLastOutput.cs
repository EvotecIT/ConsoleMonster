using System;
using System.Globalization;
using System.Management.Automation;
using ConsoleMonster.Interactive;
using ConsoleMonster.Output;
using ConsoleMonster.PowerShell.Display;
using ConsoleMonster.Sessions;

namespace ConsoleMonster.PowerShell {
    /// <summary>Copies what the last command showed to the clipboard as plain text, without running it again.</summary>
    /// <remarks>
    /// <para>Enable-ConsoleFormatting keeps what the last command showed at the prompt: ConsoleMonster's views as they were drawn, PowerShell's own tables, and errors. This command copies it in the same order, without colours, trailing spaces and surrounding blank lines, ready for a ticket or a chat. Copying shows one line that says how much was copied and leaves the last output as it is.</para>
    /// <para>What is not copied
    /// ------------------</para>
    /// <para>Text that goes to the terminal without passing through the pipeline: warnings, Write-Host, Write-ConsoleText and native programs that write to the terminal themselves. Pass a native program's text through the pipeline to keep it, for example git status | Write-Output, or start a session with Invoke-ConsoleShell, where everything the terminal showed is copied. Get-ConsoleLastOutput explains what is kept and for how long; -LastOutputLimit of Enable-ConsoleFormatting also limits the objects PowerShell draws itself.</para>
    /// <para>Where it goes
    /// -------------</para>
    /// <para>The clipboard of this computer: the Windows clipboard, pbcopy on macOS, and wl-copy or xclip on Linux. Over SSH the text is sent to your terminal, which puts it on the clipboard of the computer you sit at if it supports OSC 52 and allows it. The terminal does not confirm this.</para>
    /// </remarks>
    /// <example>
    ///   <para>Copy the table and the error of the previous command</para>
    ///   <code>
    /// Enable-ConsoleFormatting
    /// Get-Item ./README.md, ./missing.txt
    /// Copy-ConsoleLastOutput</code>
    /// </example>
    /// <example>
    ///   <para>Copy with a key while you type the next command</para>
    ///   <code>Enable-ConsoleFormatting -LastOutputCopyKey F7</code>
    /// </example>
    [Cmdlet(VerbsCommon.Copy, "ConsoleLastOutput", HelpUri = "https://consolemonster.dev/powershell/commands/copy-consolelastoutput/")]
    [OutputType(typeof(void))]
    public sealed class CmdletCopyConsoleLastOutput : NoPipelineInputCmdlet {
        /// <inheritdoc />
        protected override void EndProcessing() {
            try { Copy(); } finally { ShellOutputClient.Current?.Mark(ShellTranscript.Resume); }
        }

        private void Copy() {
            if (!(CmdletGetConsoleLastOutput.ReadText(this, true) is string[] lines)) { return; }
            // The last output is what the console showed, so it goes back there, also while a recording takes other output.
            if (!InteractiveClipboard.TryCopy(ConsoleTarget.Instance, string.Join(Environment.NewLine, lines), out string? error)) {
                WriteError(new ErrorRecord(new InvalidOperationException(error), "ClipboardUnavailable", ErrorCategory.ResourceUnavailable, null));
                return;
            }
            HostOutput.WriteMarkup(this, "[muted]Copied " + lines.Length.ToString("N0", CultureInfo.CurrentCulture) + (lines.Length == 1 ? " line" : " lines") + ".[/]");
        }
    }
}
