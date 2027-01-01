using System;
using System.Management.Automation;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

using ConsoleMonster.Output;
using ConsoleMonster.PowerShell.Display;

namespace ConsoleMonster.PowerShell {
    /// <summary>Shows one status line that updates in place, with an optional spinner, clock and elapsed time.</summary>
    /// <remarks><para>Each call replaces the line (Write-Color style pieces, colours, -Markup, -Decoration and -Role as in Write-ConsoleText). -Spinner, -ShowTimestamp and -ShowElapsed keep refreshing about ten times a second between calls. -Complete writes the final line (with -Status Pass, Fail or Warn for a marker) and moves on. The refresh stops by itself when other output or the prompt moves the cursor, so it never draws over them. In redirected output, CI, transcripts, jobs and other non-console hosts each call writes a normal line instead (unchanged repeats are skipped).</para></remarks>
    /// <example>
    /// <para>Show progress through a sample inventory</para>
    /// <code>
    /// $servers = 'web01', 'web02', 'sql01'
    /// foreach ($server in $servers) {
    ///     Show-ConsoleStatusLine -Spinner -ShowElapsed -Text 'Checking ', $server -Color 'Gray', 'Cyan'
    ///     Start-Sleep -Milliseconds 100
    /// }
    /// Show-ConsoleStatusLine -ShowElapsed -Complete -Text @("Checked $($servers.Count) servers") -Status 'Pass'</code>
    /// </example>
    /// <example>
    /// <para>Show a waiting line with a clock</para>
    /// <code>
    /// Show-ConsoleStatusLine -ShowTimestamp -ShowElapsed -Text 'Waiting' -Color 'Green'; Start-Sleep -Seconds 1
    /// Show-ConsoleStatusLine -Complete -Text 'Done' -Status 'Pass'</code>
    /// </example>
    [Cmdlet(VerbsCommon.Show, "ConsoleStatusLine", HelpUri = "https://consolemonster.dev/powershell/commands/show-consolestatusline/")]
    public sealed class CmdletShowConsoleStatusLine : NoPipelineInputCmdlet {
        private static string? _lastFallback;

        /// <summary><para type="description">Text pieces, shown literally (strings, or rich text from New-ConsoleText).</para></summary>
        [Parameter(Position = 0)]

        [AllowEmptyString]
        [AllowNull]
        public object[]? Text { get; set; }

        /// <summary><para type="description">Foreground colour per piece.</para></summary>
        [Parameter]

        [Alias("ForegroundColor")]
        public object[]? Color { get; set; }

        /// <summary><para type="description">Background colour per piece.</para></summary>
        [Parameter]

        public object[]? BackgroundColor { get; set; }

        /// <summary><para type="description">Markup added after the pieces.</para></summary>
        [Parameter]
        public string? Markup { get; set; }

        /// <summary><para type="description">Decorations: Bold, Dim, Italic, Underline, Strikethrough, Invert.</para></summary>
        [Parameter]
        public string[]? Decoration { get; set; }

        /// <summary><para type="description">A theme role for pieces without their own colour.</para></summary>
        [Parameter]

        public ThemeToken? Role { get; set; }

        /// <summary><para type="description">A status marker before the text (Pass, Fail, Warn, Info, Running...).</para></summary>
        [Parameter]
        [Binding.StatusKindTransformation]
        [ArgumentCompleter(typeof(Binding.StatusKindCompleter))]
        public StatusKind? Status { get; set; }

        /// <summary><para type="description">Shows a spinner while the status is open.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Spinner { get; set; }

        /// <summary><para type="description">Shows the time of day, refreshed every second.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter ShowTimestamp { get; set; }

        /// <summary><para type="description">Shows the time since the status line started.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter ShowElapsed { get; set; }

        /// <summary><para type="description">The clock format (default HH:mm:ss).</para></summary>
        [Parameter]

        [PSDefaultValue(Help = "HH:mm:ss")]
        public string TimestampFormat { get; set; } = "HH:mm:ss";

        /// <summary><para type="description">Writes the final version of the line and ends it.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Complete { get; set; }

        /// <inheritdoc />
        protected override void ProcessWithoutPipelineInput() {
            RichText content = PSRichText.Build(Text, Color, BackgroundColor, Markup, Decoration, null, Role, null);
            TerminalProfile profile = Terminal.GetCurrentProfile();
            bool inPlace = !HostOutput.UseHost(this, profile) && profile.Mode == OutputMode.Interactive && profile.SupportsVirtualTerminal;
            if (inPlace) {
                StatusLine.Show(profile, content, Status, Spinner.IsPresent, ShowTimestamp.IsPresent, ShowElapsed.IsPresent, TimestampFormat, Complete.IsPresent);
                return;
            }
            // Append-only hosts: one line per change; the spinner and the refresh do not apply.
            string key = content.PlainText + "|" + Status + "|" + Complete.IsPresent;
            if (!Complete.IsPresent && string.Equals(key, _lastFallback, StringComparison.Ordinal)) {
                return;
            }
            _lastFallback = Complete.IsPresent ? null : key;
            DateTime started = DateTime.Now;
            HostOutput.WriteLines(this, (context, width) => new[] { StatusLine.Compose(context, content, Status, false, ShowTimestamp.IsPresent, false, TimestampFormat, started, 0, true) }, true);
        }
    }
}
