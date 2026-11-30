using System.Management.Automation;
using ConsoleMonster.Capabilities;
using ConsoleMonster.PowerShell.Display;

namespace ConsoleMonster.PowerShell {
    /// <summary>Shows what ConsoleMonster detected about the current terminal.</summary>
    /// <remarks><para>Returns the terminal profile: kind, mode (Interactive, Stream, Plain), colour depth, glyph tier, size, VT support, console font and the reasons behind each decision. -Refresh detects again (after a resize or font change).</para></remarks>
    /// <example>
    ///   <para>Show the profile and the decisions</para>
    ///   <code>Get-ConsoleCapability | Select-Object -ExpandProperty Decisions</code>
    /// </example>
    /// <example>
    /// <para>Inspect the current terminal dimensions and output tiers</para>
    /// <code>
    /// Get-ConsoleCapability | Select-Object Width, Height, Glyphs, ColorDepth | Show-ConsoleTable
    /// </code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see Get-ConsoleCapability in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'everyday-formatting' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'readiness-report' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'welcome-rich' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.Get, "ConsoleCapability", HelpUri = "https://consolemonster.dev/powershell/commands/get-consolecapability/")]
    [OutputType(typeof(TerminalProfile), typeof(string))]
    public sealed class CmdletGetConsoleCapability : NoPipelineInputCmdlet {
        /// <summary><para type="description">Detect again instead of returning the cached profile.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Refresh { get; set; }

        /// <summary><para type="description">Returns the decision lines directly, including any PowerShell host width override.</para></summary>
        [Parameter, PSDefaultValue(Help = "$false")]
        public SwitchParameter Explain { get; set; }

        /// <inheritdoc />
        protected override void ProcessWithoutPipelineInput() {
            if (Refresh.IsPresent) {
                Terminal.Refresh();
            }
            // Report the width cmdlets use: output written through the host follows the host's width unless COLUMNS sets it.
            TerminalProfile profile = Terminal.GetCurrentProfile();
            int width = HostOutput.UseHost(this, profile) ? HostWidth.Resolve(Host, profile) : profile.Width;
            if (width != profile.Width) {
                profile = profile.WithSize(width, profile.Height).WithDecision("width: " + width.ToString(System.Globalization.CultureInfo.InvariantCulture) + " (PowerShell host; COLUMNS sets it for redirected output)");
            }
            if (Explain.IsPresent) { WriteObject(profile.Decisions, true); }
            else { WriteObject(profile); }
        }
    }
}
