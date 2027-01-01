using System.Collections;
using System.Management.Automation;
using System.Collections.Generic;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>Creates an aligned key/value list from a hashtable, an object's properties or Key/Value records pairs.</summary>
    /// <remarks><para>Pairs come from a hashtable (use [ordered] to keep order), from an object's properties, or from a script block of Key/Value records calls when a pair needs a status marker, markup or a presenter. Keys are muted and aligned; values wrap. Values are shown literally unless -Markup is used. In a live dashboard, update pairs with Update-Console.</para></remarks>
    /// <example>
    ///   <para>A summary block</para>
    ///   <code>New-ConsoleKeyValue -InputObject ([ordered] @{ Domain = 'evotec.xyz'; Records = 14; DNSSEC = 'not signed' }) | Show-Console</code>
    /// </example>
    /// <example>
    ///   <para>Pairs with status marks</para>
    ///   <code>
    /// New-ConsoleKeyValue -Content {
    ///     [pscustomobject]@{ Key = 'Version'; Value = '0.0.4 [muted]→[/] [bold]2.0.0[/]'; Markup = $true }
    ///     [pscustomobject]@{ Key = 'Signing'; Value = 'skipped'; Status = 'Skip' }
    ///     [pscustomobject]@{ Key = 'Tests'; Value = '1 skipped on PowerShell 7'; Status = 'Warn' }
    /// } | Show-Console</code>
    /// </example>
    /// <example>
    ///   <para>A hashtable and pairs together</para>
    ///   <code>
    /// New-ConsoleKeyValue -InputObject ([ordered] @{ Module = 'ConsoleMonster'; Frameworks = 'net472, net10.0' }) -Content {
    ///     [pscustomobject]@{ Key = 'Signing'; Value = 'skipped'; Status = 'Skip' }
    /// } | Show-Console</code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see New-ConsoleKeyValue in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'build-steps' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'scheduled-tasks' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleKeyValue", HelpUri = "https://consolemonster.dev/powershell/commands/new-consolekeyvalue/")]
    [OutputType(typeof(KeyValueList))]
    public sealed class CmdletNewConsoleKeyValue : PSCmdlet {
        private readonly List<object> _input = new List<object>();
        /// <summary><para type="description">A hashtable or an object whose properties become the pairs. A record containing both Key and Value is an item descriptor, even when Value is null; Key by itself is ordinary data. A script block here is taken as -Content.</para></summary>
        [Parameter(Position = 0, ValueFromPipeline = true)]
        public object? InputObject { get; set; }

        /// <summary><para type="description">A script block that emits Key/Value records pairs (or hashtables), added after -InputObject.</para></summary>
        [Parameter(Position = 1)]
        public ScriptBlock? Content { get; set; }

        /// <summary><para type="description">Treat values as markup.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Markup { get; set; }

        /// <summary><para type="description">The live name used by Update-Console (default keyvalue).</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "keyvalue")]
        public string WidgetId { get; set; } = "keyvalue";

        /// <summary><para type="description">Shared NumberColumn layout settings as a hashtable, for example @{ MinWidth = 6; Alignment = 'Right' }.</para></summary>
        [Parameter] public Layout.ColumnFormat? NumberColumn { get; set; }

        /// <summary><para type="description">Cells between the key column and values.</para></summary>
        [Parameter, ValidateRange(0, int.MaxValue)] [PSDefaultValue(Help = "2")]
        public int Gap { get; set; } = 2;
        /// <summary><para type="description">Preferred key fraction when natural widths do not fit.</para></summary>
        [Parameter, ValidateRange(0.01, 0.99)] [PSDefaultValue(Help = "0.4")]
        public double MaxKeyFraction { get; set; } = 0.4;

        /// <summary><para type="description">Preferred pairs per row; reduces automatically in narrow terminals.</para></summary>
        [Parameter, ValidateRange(1, 12)] [PSDefaultValue(Help = "1")]
        public int Columns { get; set; } = 1;
        /// <summary><para type="description">Theme role for keys.</para></summary>
        [Parameter] [PSDefaultValue(Help = "Muted")]
        public ConsoleMonster.Styling.ThemeToken KeyRole { get; set; } = ConsoleMonster.Styling.ThemeToken.Muted;
        /// <summary><para type="description">Shared value-formatting culture, clock and time zone.</para></summary>
        [Parameter] public Presenters.PresentationOptions? Presentation { get; set; }

        /// <inheritdoc />
        protected override void BeginProcessing() => PositionalData.Check(this, InputObject, Content != null, false);

        /// <inheritdoc />
        protected override void ProcessRecord() {
            object? raw = PSText.Unwrap(InputObject);
            if (raw is ScriptBlock script) {
                if (Content != null) { throw new PSArgumentException("Give the builder script through Content only once."); }
                Content = script;
            } else { _input.AddRange(PSItems.Items(InputObject)); }
        }

        /// <inheritdoc />
        protected override void EndProcessing() {
            KeyValueList list = new KeyValueList(WidgetId) { MaxKeyFraction = MaxKeyFraction, Columns = Columns, KeyRole = KeyRole };
            if (MyInvocation.BoundParameters.ContainsKey(nameof(Gap))) { list.Gap = Gap; }
            foreach (object input in _input) {
                object? raw = PSText.Unwrap(input);
                if (PSItems.IsPairRecord(input) || raw is KeyValueItem) {
                    PSItems.AddAll(this, list, new[] { input });
                } else if (raw is IDictionary dictionary) {
                    foreach (DictionaryEntry entry in dictionary) { Add(list, PSWidgets.ToText(entry.Key), entry.Value); }
                } else {
                    foreach (PSPropertyInfo property in PSObject.AsPSObject(input).Properties) {
                        if (!property.IsGettable) { continue; }
                        object? value;
                        try { value = property.Value; } catch (GetValueException) { value = null; }
                        Add(list, property.Name, value);
                    }
                }
            }
            PSItems.AddAll(this, list, PSItems.Items(Content));
            if (NumberColumn != null) { list.NumberColumn = NumberColumn; }
            if (Presentation != null) { list.Presentation = Presentation; }
            WriteObject(list);
        }


        private void Add(KeyValueList list, string key, object? value) {
            if (Markup.IsPresent) { list.Add(key, PSWidgets.ToText(value)); }
            else { PSItems.AddValue(list, key, value); }
        }
    }
}
