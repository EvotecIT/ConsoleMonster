using System;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>Creates a facts line with bold counts, semantic colours and shared separators.</summary>
    /// <remarks><para>Each fact is a value or a record with Value, Label, Caption, Presenter, Role and NewLine. An object or hashtable without those fields gives one fact for each of its columns. Counts are bold, status words use the same colour, and neutral facts are muted. Facts wrap between items. ASCII uses | instead of the middle dot.</para></remarks>
    /// <example>
    /// <para>A report summary</para>
    /// <code>New-ConsoleFacts -Content { @{ Value = 3; Label = 'passed'; Role = 'Pass' }; @{ Value = 1; Label = 'warning'; Role = 'Warn' }; @{ Value = 5; Label = 'checks' } } | Show-Console</code>
    /// </example>
    /// <example>
    /// <para>Show the number of online servers</para>
    /// <code>
    /// $summary = [pscustomobject]@{ Value = 4; Label = 'servers online'; Role = 'Pass' }
    /// $summary | New-ConsoleFacts | Show-Console
    /// </code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see New-ConsoleFacts in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'certificate-expiry' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'event-log-summary' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'port-matrix' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'backup-runner' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleFacts", HelpUri = "https://consolemonster.dev/powershell/commands/new-consolefacts/")]
    [OutputType(typeof(ViewFacts))]
    public sealed class CmdletNewConsoleFacts : PSCmdlet {
        private readonly List<object> _items = new List<object>();
        /// <summary><para type="description">Values, fact records or ordinary objects, in display order.</para></summary>
        [Parameter(Position = 0, ValueFromPipeline = true)]
        public PSObject? InputObject { get; set; }
        /// <summary><para type="description">A script block emitting values or records with Value, Label and an optional Role, Caption, Presenter and NewLine.</para></summary>
        [Parameter(Position = 1)]
        public ScriptBlock? Content { get; set; }
        /// <inheritdoc />
        protected override void ProcessRecord() {
            if (InputObject != null) _items.AddRange(PSItems.Items(InputObject));
        }
        /// <inheritdoc />
        protected override void EndProcessing() {
            ViewFacts facts = new ViewFacts();
            _items.AddRange(PSItems.Items(Content));
            foreach (object item in _items) {
                if (IsFact(item)) {
                    ViewFact? fact = ViewSummary.Fact(item);
                    if (fact != null) facts.Facts.Add(fact);
                } else { AddFields(facts, PSObject.AsPSObject(item)); }
            }
            WriteObject(facts);
        }

        private static bool IsFact(object item) =>
            PSText.Unwrap(item) is ViewFact || Binding.PSShaping.IsValueLike(item, Binding.PSShaping.Options())
            || PSItems.Field(item, "Value") != null || PSItems.Field(item, "Label") != null || PSItems.Field(item, "Caption") != null
            || IsEmptyFact(item);

        // A record made of fact fields only, whose Value, Label and Caption are all empty, shows nothing.
        private static bool IsEmptyFact(object item) {
            IEnumerable<string> names = item is System.Collections.IDictionary map ? map.Keys.Cast<object>().Select(PSWidgets.ToText) : PSObject.AsPSObject(item).Properties.Select(property => property.Name);
            return names.All(name => FactFields.Contains(name, StringComparer.OrdinalIgnoreCase));
        }

        private static readonly string[] FactFields = { "Value", "Label", "Role", "Caption", "Presenter", "Unit", "NewLine" };

        // An ordinary object gives one fact per column a table shows for it: "3 Servers" for a count, "Name web01" otherwise.
        private void AddFields(ViewFacts facts, PSObject item) {
            foreach (Binding.BoundColumn column in Binding.PropertyBinder.Bind(new[] { item }, null, null, this)) {
                object? value = PSText.Unwrap(column.GetValue(item));
                if (value is TableCell cell) { value = cell.HasValue ? cell.Value : Text.Markup.Strip(cell.Markup); }
                if (value == null || value is System.Reflection.Missing) { continue; }
                bool count = Chart.TryNumber(value, out _) && !(value is string);
                facts.Facts.Add(new ViewFact(value, count ? column.Name : null, count ? null : column.Name, column.Column.Presenter));
            }
        }
    }
}
