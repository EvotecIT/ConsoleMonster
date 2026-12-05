using System.Management.Automation;
using ConsoleMonster.Interactive;

namespace ConsoleMonster.PowerShell {
    /// <summary>Creates a named select input for Show-ConsoleApp.</summary>
    /// <remarks><para>Choices use the shared prompt conversion and retain original objects as values. Keep the input in the stable outer layout. Disabled choices cannot be selected.</para></remarks>
    /// <example><para>Choose initial values.</para><code>
    /// $selectOptions = @{
    ///     Key = 'Environment'
    ///     Choices = @('Production', 'Staging')
    ///     Value = 'Staging'
    /// }
    /// New-ConsoleSelect @selectOptions</code></example>
    /// <example>
    /// <para>Compose an inventory select</para>
    /// <code>
    /// $servers = @([pscustomobject]@{ Name = 'web01' }, [pscustomobject]@{ Name = 'web02' })
    /// Show-ConsoleApp -Content {
    ///     $selectOptions = @{
    ///         Key = 'server'
    ///         Choices = $servers
    ///         Display = 'Name'
    ///     }
    ///     New-ConsoleSelect @selectOptions
    /// }</code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see New-ConsoleSelect in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'task-menu' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'setup-basic' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleSelect", HelpUri = "https://consolemonster.dev/powershell/commands/new-consoleselect/")]
    [OutputType(typeof(Select), typeof(MultiSelect))]
    public sealed class CmdletNewConsoleSelect : AppChoiceCmdlet {
        /// <summary><para type="description">Initial selected value from the supplied choices. Omit to retain the core default selection.</para></summary>
        [Parameter]
        [AllowNull]
        [AllowEmptyCollection]
        public object? Value { get; set; }

        /// <summary><para type="description">Allows multiple selected values.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter Multiple { get; set; }
        /// <summary><para type="description">Shows single-choice items with radio indicators.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter Radio { get; set; }

        /// <summary><para type="description">Shows one row with the current choice; Enter, Space, Down or a click opens the list over the content below.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter Dropdown { get; set; }

        /// <summary><para type="description">Visible choice rows; omitted retains the control default.</para></summary>
        [Parameter, ValidateRange(1, int.MaxValue)] public int? PageSize { get; set; }

        /// <summary><para type="description">The state key shared with linked controls (New-ConsoleDataGrid, New-ConsoleChartView, another select): the highlighted choice's position. A position it cannot show is ignored.</para></summary>
        [Parameter] public string? LinkKey { get; set; }

        /// <summary><para type="description">Enables the find bar on / and Ctrl+F. Enter and Shift+Enter move through matches. Escape closes the bar and typing resumes the choice filter and hotkeys.</para></summary>
        [Parameter, PSDefaultValue(Help = "$false")]
        public SwitchParameter Find { get; set; }
        /// <inheritdoc />
        protected override void EndProcessing() {
            var options = new SelectInputOptions { Key = Key, Multiple = Multiple.IsPresent, PageSize = PageSize, Radio = Radio.IsPresent, Dropdown = Dropdown.IsPresent, Find = Find.IsPresent, LinkKey = LinkKey };
            foreach (Choice choice in BuildChoices()) { options.Choices.Add(choice); }
            if (MyInvocation.BoundParameters.ContainsKey(nameof(Value))) {
                options.Value = Multiple.IsPresent && Value != null ? LanguagePrimitives.ConvertTo<object[]>(Value) : Value;
            }
            Emit(AppInput.Select(options));
        }
    }
}
