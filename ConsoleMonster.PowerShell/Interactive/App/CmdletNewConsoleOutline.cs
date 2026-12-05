using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Management.Automation;
using ConsoleMonster.Interactive;

namespace ConsoleMonster.PowerShell {
    /// <summary>Creates an outline for Show-ConsoleApp: a list of headings to jump between, such as settings groups or the sections of a long page.</summary>
    /// <remarks><para>The current entry is marked. Up/Down, Home/End and the wheel move the selection; Enter or a click opens it, which makes it current (the final state holds its title). An entry with a Target leads to that control: opening it focuses the control, scrolling a surrounding scroll view to it, and unfolds it when it is a collapsible section. New-ConsoleBreadcrumb -Outline shows the path to the current entry.</para></remarks>
    /// <example>
    /// <para>Jump between the sections of a settings page.</para>
    /// <code>
    /// $collapsibleOptions2 = @{
    ///     Key = 'Proxy'
    ///     Content = {
    ///         $textInputOptions2 = @{
    ///             Key = 'ProxyServer'
    ///             Label = 'Server'
    ///         }
    ///         New-ConsoleTextInput @textInputOptions2
    ///     }
    /// }
    /// $proxy = New-ConsoleCollapsible @collapsibleOptions2
    /// $collapsibleOptions = @{
    ///     Key = 'Dns'
    ///     Label = 'DNS'
    ///     Content = {
    ///         $textInputOptions = @{
    ///             Key = 'DnsServers'
    ///             Label = 'Servers'
    ///         }
    ///         New-ConsoleTextInput @textInputOptions
    ///     }
    /// }
    /// $dns = New-ConsoleCollapsible @collapsibleOptions
    /// Show-ConsoleApp -Content {
    ///     $splitterOptions = @{
    ///         Ratio = 0.3
    ///         First = {
    ///             $outlineOptions = @{
    ///                 Key = 'Sections'
    ///                 Items = @(([pscustomobject]@{ Title = 'Proxy'; Target = $proxy }), ([pscustomobject]@{ Title = 'DNS'; Target = $dns }))
    ///             }
    ///             New-ConsoleOutline @outlineOptions
    ///         }
    ///         Second = { $proxy; $dns }
    ///     }
    ///     New-ConsoleSplitter @splitterOptions
    /// }</code>
    /// </example>
    /// <example>
    /// <para>Compose an inventory outline</para>
    /// <code>
    /// $outlineOptions = @{
    ///     Key = 'sections'
    ///     Items = @('Inventory', 'Network', 'Storage')
    /// }
    /// New-ConsoleOutline @outlineOptions | Show-Console</code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see New-ConsoleOutline in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'settings-tabs' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'incident-workbench' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleOutline", HelpUri = "https://consolemonster.dev/powershell/commands/new-consoleoutline/")]
    [OutputType(typeof(Outline))]
    public sealed class CmdletNewConsoleOutline : NoPipelineInputCmdlet {
        /// <summary><para type="description">Unique key in the application's state; the value is the current entry's title.</para></summary>
        [Parameter(Mandatory = true, Position = 0)]
        [ValidateNotNullOrEmpty]
        public string Key { get; set; } = string.Empty;

        /// <summary><para type="description">The entries: titles, or records with Title, Level (1 for the top) and Target (a control to open).</para></summary>
        [Parameter(Mandatory = true, Position = 1)]
        [AllowEmptyCollection]
        public object[] Items { get; set; } = Array.Empty<object>();

        /// <summary><para type="description">The index of the entry that starts current; -1 (the default) for none.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "-1")]
        public int SelectedIndex { get; set; } = -1;

        /// <summary><para type="description">Disables the outline and removes it from keyboard focus traversal.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Disabled { get; set; }

        /// <summary><para type="description">Keyboard focus order. Equal values preserve layout declaration order.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "0")]
        public int TabIndex { get; set; }

        /// <summary><para type="description">Runs once each time an entry is opened, on the owning input thread. Receives param($Value, $State) and injected $Value, $State and $Control. Output is discarded.</para></summary>
        [Parameter]
        public ScriptBlock? OnChange { get; set; }

        /// <summary><para type="description">App-state key shared by linked controls. It tracks the highlighted entry in declaration order; Enter still opens the entry.</para></summary>
        [Parameter] public string? LinkKey { get; set; }

        /// <inheritdoc />
        protected override void EndProcessing() {
            OutlineInputOptions options = new OutlineInputOptions { Key = Key, LinkKey = LinkKey, SelectedIndex = SelectedIndex, Disabled = Disabled.IsPresent, TabIndex = TabIndex };
            foreach (object? entry in Items) { options.Items.Add(ToItem(entry)); }
            Outline outline = AppInput.Outline(options);
            PSAppCallbacks.Register(outline, OnChange);
            WriteObject(outline);
        }

        // A title, an OutlineItem, or a record (pscustomobject or hashtable) with Title, Level and Target.
        private static OutlineItem ToItem(object? entry) {
            object? value = PSText.Unwrap(entry);
            if (value is OutlineItem item) { return item; }
            if (value is string title) { return new OutlineItem(title); }
            string? text = null;
            int level = 1;
            InputControl? target = null;
            foreach (KeyValuePair<string, object?> field in Fields(entry, value)) {
                object? data = PSText.Unwrap(field.Value);
                if (string.Equals(field.Key, "Title", StringComparison.OrdinalIgnoreCase)) { text = Convert.ToString(data, CultureInfo.InvariantCulture); }
                else if (string.Equals(field.Key, "Level", StringComparison.OrdinalIgnoreCase)) { level = Convert.ToInt32(data, CultureInfo.InvariantCulture); }
                else if (string.Equals(field.Key, "Target", StringComparison.OrdinalIgnoreCase)) { target = data as InputControl ?? throw new PSArgumentException("An outline entry's Target must be a control, such as New-ConsoleCollapsible output."); }
                else { throw new PSArgumentException("Unknown outline entry field '" + field.Key + "'. Use Title, Level and Target."); }
            }
            if (string.IsNullOrEmpty(text)) { throw new PSArgumentException("An outline entry is a title, or a record with Title and optional Level and Target."); }
            return new OutlineItem(text!, level) { Target = target };
        }

        private static IEnumerable<KeyValuePair<string, object?>> Fields(object? entry, object? value) {
            if (value is IDictionary map) {
                foreach (DictionaryEntry pair in map) { yield return new KeyValuePair<string, object?>(Convert.ToString(pair.Key, CultureInfo.InvariantCulture) ?? string.Empty, pair.Value); }
                yield break;
            }
            if (entry is PSObject record) {
                foreach (PSPropertyInfo property in record.Properties) { yield return new KeyValuePair<string, object?>(property.Name, property.Value); }
                yield break;
            }
            throw new PSArgumentException("An outline entry is a title, or a record with Title and optional Level and Target.");
        }
    }
}