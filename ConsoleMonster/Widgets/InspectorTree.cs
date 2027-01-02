using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Data;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    /// <summary>
    /// Builds a <see cref="Tree"/> from an inspection: objects and collections become branches (with their type or item
    /// count), scalar members become leaves showing the presented value. Used by <c>Show-Console -View Tree</c>.
    /// </summary>
    public static class InspectorTree {
        /// <summary>Builds a tree for an inspection root.</summary>
        /// <param name="root">The root.</param>
        /// <param name="title">The root label, or null for the type name.</param>
        /// <returns>The tree.</returns>
        public static Tree Build(InspectNode root, string? title = null) {
            if (root == null) {
                throw new ArgumentNullException(nameof(root));
            }
            if (root is InspectScalar scalar) {
                // A single value: its type and the value itself, not just the type name.
                // Inspecting a date with an offset keeps the offset (often the reason to look); elsewhere dates read in local time.
                string? missing = Values.ValueDisplay.Marker(scalar.Value);
                string text = missing != null ? string.Empty : scalar.Value is DateTimeOffset offset
                    ? offset.ToString("yyyy-MM-dd HH:mm:ss zzz", System.Globalization.CultureInfo.InvariantCulture)
                    : Values.ValueShaper.ScalarText(scalar.Value);
                Tree single = new Tree("[bold]" + Markup.Escape(title ?? root.TypeName) + "[/]" + (text.Length > 0 ? "  " + Markup.Escape(text) : string.Empty)) { ShowRoot = true };
                // The cell draws the mark of a missing value for its glyph tier.
                if (!string.IsNullOrEmpty(missing)) { single.Root.Value = TableCell.FromValue(null); }
                return single;
            }
            Tree tree = new Tree("[bold]" + Markup.Escape(title ?? root.TypeName) + "[/]") { ShowRoot = true };
            Fill(tree.Root, root);
            return tree;
        }

        // Only the host's identity helper knows which fields made an automatic header.
        internal static InspectNode OmitIdentity(InspectNode node, ISet<string> identityProperties) {
            if (!(node is InspectObject obj) || identityProperties.Count == 0) { return node; }
            return new InspectObject(obj.Name, obj.TypeName, obj.Path,
                obj.Members.Where(member => !(member is InspectScalar) || member.Name == null || !identityProperties.Contains(member.Name)).ToArray()) { SourceType = obj.SourceType };
        }

        private static void Fill(TreeNode parent, InspectNode node) {
            switch (node) {
                case InspectObject obj:
                    int[] keyWidths = obj.Members.Where(member => member.TypeName != "InspectionEmptySummary")
                        .Select(member => DisplayWidth.Measure(member.Name ?? string.Empty)).ToArray();
                    foreach (InspectNode member in obj.Members) {
                        AddNode(parent, member, member.Name ?? string.Empty, keyWidths: member.TypeName == "InspectionEmptySummary" ? null : keyWidths, owner: Presenters.CellPresenters.ByteSource(obj.SourceType, obj.TypeName));
                    }
                    break;
                case InspectCollection collection:
                    int index = 0;
                    foreach (InspectNode item in collection.Items) {
                        AddNode(parent, item, "[" + index.ToString(CultureInfo.InvariantCulture) + "]", true);
                        index++;
                    }
                    if (collection.Omitted > 0) {
                        parent.Add(string.Empty).LocalizedLabel = labels => "[muted]" + Markup.Escape(Localization.WidgetLabels.Format(labels.MoreCount, collection.Omitted.ToString("N0", CultureInfo.InvariantCulture))) + "[/]";
                    } else if (collection.Omitted < 0) {
                        parent.Add(string.Empty).LocalizedLabel = labels => "[muted]" + Markup.Escape(labels.MoreUnknown) + "[/]";
                    }
                    break;
            }
        }

        private static void AddNode(TreeNode parent, InspectNode node, string name, bool collectionItem = false, IReadOnlyList<int>? keyWidths = null, System.Type? owner = null) {
            string label = Markup.Escape(name);
            TreeNode Add(Styling.StatusKind? status = null, string? detail = null) {
                TreeNode child = parent.Add(label, status, detail);
                child.KeyWidths = keyWidths;
                return child;
            }
            switch (node) {
                case InspectObject obj:
                    // A nested object reads by its identity (in the value column), or its field count rather than a generic type.
                    string? identity = InspectIdentity.Label(obj, out string? fieldCount);
                    bool typed = identity == obj.TypeName;
                    TreeNode objectNode = Add(detail: typed ? identity : fieldCount);
                    if (!typed && identity != null) { objectNode.Value = new TableCell(Markup.Escape(identity)); }
                    Fill(objectNode, obj);
                    break;
                case InspectCollection collection:
                    int count = collection.Count ?? collection.Items.Count;
                    TreeNode branch = Add();
                    branch.LocalizedNote = labels => Localization.WidgetLabels.Format(count == 1 ? labels.OneItem : labels.ManyItems, count.ToString("N0", CultureInfo.InvariantCulture));
                    Fill(branch, collection);
                    break;
                case InspectScalar scalar:
                    TreeNode leaf = Add();
                    leaf.Value = TableCell.FromValue(scalar.Value is byte[] || scalar.Value is System.Security.SecureString ? Values.ValueShaper.ScalarText(scalar.Value) : scalar.Value);
                    leaf.Presenter = Presenters.CellPresenters.ForLabel(name, scalar.Value, owner);
                    leaf.IsScalarCollectionItem = collectionItem;
                    break;
                case InspectCycle cycle:
                    Add(detail: "(cycle: " + cycle.TargetPath + ")");
                    break;
                case InspectLimit limit:
                    Add(detail: limit.TypeName == "Limit" ? limit.Summary : limit.Summary + " (depth limit)");
                    break;
                case InspectError error:
                    Add(Styling.StatusKind.Warn, "error: " + error.Message);
                    break;
            }
        }
    }
}
