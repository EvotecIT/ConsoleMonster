using System;
using System.Globalization;
using System.IO;
using System.Management.Automation;
using ConsoleMonster.Sessions;

namespace ConsoleMonster.PowerShell {
    /// <summary>Returns the objects the last command displayed, without running it again.</summary>
    /// <remarks>
    /// <para>Enable-ConsoleFormatting keeps the original objects of the last command that displayed any, so you can sort, filter or browse them after they were shown. Pipe them to Show-ConsoleGrid or Show-ConsoleObject to open them, or to any other command.</para>
    /// <para>What is kept
    /// ------------</para>
    /// <para>Only objects shown at a local console prompt are kept, while the Output feature is on. A long view leaves rows out (+N more); they were sent to the prompt too, so they are kept. Objects styled by Format-Table, Format-List and Format-Wide are kept as they were before formatting. With the FormatCommands feature excluded those commands are PowerShell's own and count as commands that only draw a view. Errors, warnings, output that is assigned, redirected or captured, and the text of native programs that write to the terminal themselves are not. Commands that display nothing leave the previous objects in place, and so do commands that only draw a view, such as Show-ConsoleTable without -PassThru and Show-ConsoleGrid -OutputMode None. When you display these objects at the prompt again, the ones you display become the last output. A command stopped with Ctrl+C keeps the objects it had sent to the prompt, also when they were not drawn yet.</para>
    /// <para>How long it is kept
    /// ------------------</para>
    /// <para>The first 1000 objects are kept and the rest are counted; a warning says when some are missing. Enable-ConsoleFormatting -LastOutputLimit changes the limit and -Exclude LastOutput keeps nothing. The objects are released when another command displays its first object, when Disable-ConsoleFormatting turns the feature off, when the module is removed and when the session ends. They are the same objects, not copies, so a changed or disposed object is returned in its current state.</para>
    /// <para>As text
    /// -------</para>
    /// <para>-AsText returns what the command showed instead: one string with the views as they were drawn, PowerShell's own tables, and errors, in order and without colours. Views keep the width they were drawn at. What PowerShell draws itself is formatted again at the current width, so a changed object shows its current values. Text that goes to the terminal without passing through the pipeline is missing: warnings, Write-Host and native programs that write to the terminal themselves. In a session started with Invoke-ConsoleShell, -AsText returns everything the terminal showed instead, these included. A command that only reported errors or only drew a view counts here, although it leaves the objects as they were. Copy-ConsoleLastOutput puts the same text on the clipboard.</para>
    /// </remarks>
    /// <example>
    ///   <para>Browse the objects of the previous command in the grid</para>
    ///   <code>
    /// Enable-ConsoleFormatting
    /// Get-Process
    /// Get-ConsoleLastOutput | Show-ConsoleGrid -OutputMode None</code>
    /// </example>
    /// <example>
    ///   <para>Filter what was just displayed</para>
    ///   <code>Get-ConsoleLastOutput | Where-Object WorkingSet64 -gt 200MB | Sort-Object WorkingSet64 -Descending</code>
    /// </example>
    /// <example>
    ///   <para>Explore the members of the displayed objects</para>
    ///   <code>Get-ConsoleLastOutput | Show-ConsoleObject</code>
    /// </example>
    /// <example>
    ///   <para>Save what the previous command showed, errors included</para>
    ///   <code>Get-ConsoleLastOutput -AsText | Set-Content ./output.txt</code>
    /// </example>
    [Cmdlet(VerbsCommon.Get, "ConsoleLastOutput", HelpUri = "https://consolemonster.dev/powershell/commands/get-consolelastoutput/")]
    [OutputType(typeof(object))]
    public sealed class CmdletGetConsoleLastOutput : NoPipelineInputCmdlet {
        /// <summary><para type="description">Returns what the command showed as one plain string, errors included, instead of the objects.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter AsText { get; set; }

        /// <inheritdoc />
        protected override void EndProcessing() {
            if (AsText.IsPresent) {
                if (ReadText(this, false) is string[] lines) { WriteObject(string.Join(Environment.NewLine, lines)); }
                return;
            }
            if (!IsKept(this)) { return; }
            LastOutputStore output = FormattingSessionState.Current.LastOutput;
            // Displaying these objects replaces the list, so everything is read before the first one is written.
            PSObject[] items = output.Snapshot();
            long total = output.Total;
            if (items.Length == 0) {
                WriteWarning("No command has displayed objects since Enable-ConsoleFormatting.");
                return;
            }
            if (total > items.Length) {
                WriteWarning("Kept the first " + items.Length.ToString("N0", CultureInfo.CurrentCulture) + " of " + total.ToString("N0", CultureInfo.CurrentCulture)
                    + " displayed objects. Use Enable-ConsoleFormatting -LastOutputLimit to keep more.");
            }
            foreach (PSObject item in items) { WriteObject(item, false); }
        }

        private static bool IsKept(PSCmdlet cmdlet) {
            if ((ConsoleFormatting.Features & ConsoleFormattingFeature.LastOutput) != 0) { return true; }
            cmdlet.WriteError(new ErrorRecord(new InvalidOperationException("The last output is not kept in this session. Run Enable-ConsoleFormatting, then the command again."),
                "LastOutputNotEnabled", ErrorCategory.InvalidOperation, null));
            return false;
        }

        /// <summary>What the last command showed, or null after a warning or an error when there is nothing.</summary>
        /// <param name="cmdlet">The command that asks.</param>
        /// <param name="copy">Whether the command only copies the text, so its own message is not output.</param>
        internal static string[]? ReadText(PSCmdlet cmdlet, bool copy) {
            if (ShellOutputClient.Current is ShellOutputClient shell) { return ReadShell(cmdlet, shell, copy); }
            if (!IsKept(cmdlet)) { return null; }
            ShownOutput? shown = FormattingSessionState.Current.LastOutput.Shown;
            string[] lines = shown?.ToLines(cmdlet.Host) ?? Array.Empty<string>();
            if (lines.Length == 0) {
                cmdlet.WriteWarning("No command has shown anything since Enable-ConsoleFormatting.");
                return null;
            }
            if (shown!.Cut) {
                cmdlet.WriteWarning("The output was longer than what is kept, so its end is missing. Use Enable-ConsoleFormatting -LastOutputLimit to keep more objects.");
            }
            return lines;
        }

        // A recorded shell has everything the terminal showed, also what never passed through PowerShell.
        private static string[]? ReadShell(PSCmdlet cmdlet, ShellOutputClient shell, bool copy) {
            ShellOutput? output;
            try { output = shell.Read(copy); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) {
                cmdlet.WriteError(new ErrorRecord(error, "RecordedShellUnavailable", ErrorCategory.ConnectionError, null));
                return null;
            }
            if (output == null) {
                cmdlet.WriteWarning("No command has shown anything in this recorded shell.");
                return null;
            }
            if (output.Cut) {
                cmdlet.WriteWarning("The output was longer than what is kept, so its start is missing. Use Invoke-ConsoleShell -LineLimit to keep more lines.");
            }
            return output.Text.Split('\n');
        }
    }
}
