using System;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using ConsoleMonster.Data;
using ConsoleMonster.Layout;
using ConsoleMonster.Values;
using ConsoleMonster.Views;
using ConsoleMonster.Widgets;
using ConsoleMonster.PowerShell.Binding;

namespace ConsoleMonster.PowerShell {
    /// <summary>PowerShell member adaptation for the core automatic view, shared by display and export.</summary>
    internal static class PSAutomaticView {
        internal static IWidget Build(IReadOnlyList<PSObject> input, PSCmdlet cmdlet, object[]? property = null, string? title = null, int depth = 3) {
            ShapeOptions shape = PSShaping.Options();
            IReadOnlyList<PSObject> items = PSFormatting.Expand(input, shape);
            ConsoleViewOptions options = new ConsoleViewOptions { Title = title, MaxDepth = depth };
            options.Sources.Add(new DirectoryEntryMemberSource());
            options.Sources.Add(new PSObjectMemberSource());
            List<object?> values = new List<object?>(items.Count);
            // Values that look like secrets are masked, as they are at the prompt.
            using IDisposable masking = SecretValues.Scope(SecretMasking.Enabled(cmdlet));
            options.MaskSecrets = SecretValues.Enabled && items.All(EverydayDataView.IsMaskedRecord);
            // Nested JSON and XML records keep their fields here as they do at the prompt with formatting enabled.
            bool recordArrays = false;
            bool xml = items.Count > 0 && items.All(EverydayDataView.IsXml);
            if ((property == null || property.Length == 0) && (xml || items.Count > 1) && AreData(items, cmdlet) && (xml || EverydayDataView.HasNestedData(items, out recordArrays))) {
                if (recordArrays) { return PSFormatting.BuildList(items, property, null, false, 1, title, null, cmdlet, summarizeNested: true); }
                IWidget data = EverydayDataView.Build(items, 0);
                if (title == null) { return data; }
                if (data is Table table) {
                    table.Title = title;
                    return table;
                }
                // Records keep their own headings under the requested title.
                return new Rows(TextBlock.FromMarkup("[title]" + title + "[/]"), data);
            }
            foreach (PSObject item in items) {
                values.Add(PSShaping.IsValueLike(item, shape) ? ValueShaper.Prepare(item, shape) : item);
            }
            ConsoleViewKind kind = ConsoleView.Decide(values, options);
            if (kind == ConsoleViewKind.Inspector && items.Count == 1) {
                return PSFormatting.BuildList(items, property, null, false, 1, title, null, cmdlet, summarizeNested: true);
            }
            if (kind == ConsoleViewKind.Table || kind == ConsoleViewKind.Cards || kind == ConsoleViewKind.Inspector) {
                bool first = true;
                return PSFormatting.Combine(PSFormatting.BuildTables(items, property, null,
                    new TableBuildOptions { AutoPresenters = true, Cmdlet = cmdlet, MaskSecrets = true }, table => {
                        if (title != null) { table.Title = first ? title : null; }
                        table.AlwaysCards = kind == ConsoleViewKind.Cards;
                        first = false;
                    }));
            }
            options.View = kind;
            return ConsoleView.Auto(values, options);
        }

        // The records the prompt shows as structured data: no view registered for them and no format data or default display properties of their own.
        // Format data is looked up once per type name.
        private static bool AreData(IReadOnlyList<PSObject> items, PSCmdlet cmdlet) {
            HashSet<string> plain = new HashSet<string>();
            Dictionary<string, bool> xmlViews = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (PSObject item in items) {
                // A default display property set names the fields to show, which the ordinary table follows.
                if (PropertyBinder.GetDefaultDisplayForSource(item) != null) { return false; }
                ConsoleViewRegistration? view = ConsoleFormatting.Find(item);
                if (view == null && item.BaseObject is System.Collections.IDictionary) { continue; }
                if (view == null || !view.IsBuiltIn || !view.IsStructuredData) { return false; }
                if (plain.Add(string.Join("|", item.TypeNames)) && FormatViews.HasNativeView(item, cmdlet, xmlViews)) { return false; }
            }
            return true;
        }
    }
}
