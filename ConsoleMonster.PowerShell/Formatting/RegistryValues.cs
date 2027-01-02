using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Text;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Values;
using ConsoleMonster.Widgets;
using Microsoft.Win32;

namespace ConsoleMonster.PowerShell {
    /// <summary>
    /// Registry values as reg.exe and regedit name them: REG_SZ, REG_EXPAND_SZ, REG_MULTI_SZ, REG_DWORD and REG_QWORD in hex
    /// and decimal, REG_BINARY shortened with its length. Used by the key view (Get-Item, Get-ChildItem) and the
    /// Get-ItemProperty view. Values whose name or shape says they are secrets are masked; the objects are unchanged.
    /// </summary>
    internal static class RegistryValues {
        internal const string ProviderPrefix = @"Microsoft.PowerShell.Core\Registry::";

        // Value lines per key in the key view, and value rows per key in the Get-ItemProperty view.
        private const int KeyLineLimit = 12;
        private const int ValueRowLimit = 50;
        // List items (REG_MULTI_SZ, Path) per value in the Get-ItemProperty view.
        private const int ItemLimit = 12;
        // Get-ItemProperty over more keys than this (Uninstall\*) is one table with a row per key.
        private const int RecordLimit = 3;
        // Value columns in that table: the names most keys have.
        private const int ColumnLimit = 12;
        private const int NameWidthLimit = 28;
        private const string DefaultName = "(default)";
        private const int TypeWidth = 13;

        private static readonly HashSet<string> ProviderProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "PSPath", "PSParentPath", "PSChildName", "PSDrive", "PSProvider", "PSIsContainer"
        };

        private sealed class Value {
            internal string Name = string.Empty;
            internal string? Kind;
            internal object? Data;
            // REG_EXPAND_SZ as stored, before %variables% are expanded.
            internal string? Raw;
        }

        /// <summary>The number of values of a key (Get-Item, Get-ChildItem), or null when they cannot be read.</summary>
        /// <param name="key">The key, as the provider returned it.</param>
        public static object? ValueCount(PSObject key) => Names(key)?.Length;

        /// <summary>The key's values, one line each (name, type, data), default value first, up to a limit with <c>+N more</c>.</summary>
        /// <param name="key">The key, as the provider returned it.</param>
        public static object? KeyLines(PSObject key) {
            string[]? names = Names(key);
            if (names == null) { return null; }
            if (names.Length == 0) { return string.Empty; }
            List<Value> values = new List<Value>();
            foreach (string name in DefaultFirst(names).Take(KeyLineLimit)) {
                values.Add(new Value { Name = name, Data = Invoke(key, "GetValue", name, null, RegistryValueOptions.DoNotExpandEnvironmentNames), Kind = KindName(Invoke(key, "GetValueKind", name)) });
            }
            int nameWidth = Math.Min(NameWidthLimit, values.Max(value => DisplayName(value.Name).Length));
            List<string> lines = new List<string>();
            foreach (Value value in values) {
                string kind = value.Kind ?? Infer(value.Data);
                string name = DisplayName(value.Name);
                string padding = new string(' ', Math.Max(0, nameWidth - name.Length) + 2);
                string nameMarkup = value.Name.Length == 0 ? "[muted]" + name + "[/]" : Text.Markup.Escape(name);
                lines.Add(nameMarkup + padding + "[muted]" + kind.PadRight(TypeWidth) + "[/]  " + InlineData(value.Name, kind, value.Data, 8));
            }
            if (names.Length > values.Count) {
                lines.Add("[muted]+" + (names.Length - values.Count).ToString("N0", CultureInfo.CurrentCulture) + " more (Get-ItemProperty lists every value)[/]");
            }
            return TableCell.WithPlaceholders(string.Join("\n", lines));
        }

        /// <summary>Whether the object is Get-ItemProperty output for a registry key (a PSCustomObject with the registry PSPath).</summary>
        internal static bool IsItemProperty(PSObject item) {
            if (!(item.BaseObject is PSCustomObject)) { return false; }
            if (!(item.Properties["PSPath"]?.Value is string path) || !path.StartsWith(ProviderPrefix, StringComparison.OrdinalIgnoreCase)) { return false; }
            return item.Properties["PSProvider"] != null && item.Properties["PSChildName"] != null;
        }

        /// <summary>The Get-ItemProperty view: a table of values for each key, or one row per key for many keys.</summary>
        internal static IWidget Build(IReadOnlyList<PSObject> items, int omitted) {
            if (items.Count > RecordLimit) { return BuildKeys(items, omitted); }
            List<IWidget> parts = new List<IWidget>();
            foreach (PSObject item in items) { parts.Add(BuildKey(item)); }
            return PSFormatting.Combine(parts);
        }

        private static IWidget BuildKey(PSObject item) {
            string path = (string)item.Properties["PSPath"].Value;
            List<Value> values = new List<Value>();
            foreach (PSPropertyInfo property in item.Properties) {
                if (ProviderProperties.Contains(property.Name) || !(property is PSNoteProperty)) { continue; }
                // The provider names the unnamed default value (default); the registry API knows it as "".
                values.Add(new Value { Name = property.Name == DefaultName ? string.Empty : property.Name, Data = Unwrap(property.Value) });
            }
            int? subkeys = Describe(path, values);
            values = DefaultFirst(values.Select(value => value.Name).ToArray()).Select(name => values.First(value => value.Name == name)).ToList();
            Table table = new Table { Title = Text.Markup.Escape(DisplayPath(item, path)), TitleIndent = 0, RecordViewRows = 0 };
            table.Column(new TableColumn("Name") { IsKey = true, Priority = 3, MaxWidth = 40 });
            table.Column(new TableColumn("Type") { Priority = 1 });
            table.Column(new TableColumn("Data") { Priority = 2, MaxLines = TableColumn.Unlimited, Overflow = ColumnOverflow.Wrap });
            foreach (Value value in values.Take(ValueRowLimit)) {
                string kind = value.Kind ?? Infer(value.Data);
                object name = value.Name.Length == 0 ? new TableCell("[muted](default)[/]") : (object)value.Name;
                table.Values(name, new TableCell("[muted]" + kind + "[/]"), BlockData(value.Name, kind, value.Data, value.Raw));
            }
            if (values.Count > ValueRowLimit) {
                table.Caption = "+" + (values.Count - ValueRowLimit).ToString("N0", CultureInfo.CurrentCulture) + " more (pipe to Format-List for every value)";
            }
            if (values.Count == 0) { table.Values(new TableCell("[muted](no values)[/]"), string.Empty, string.Empty); }
            ViewFacts facts = new ViewFacts();
            facts.Add(values.Count, values.Count == 1 ? "value" : "values");
            if (subkeys.HasValue) { facts.Add(subkeys.Value, subkeys.Value == 1 ? "subkey" : "subkeys"); }
            return new Rows(table, facts);
        }

        // Many keys (Get-ItemProperty ...\Uninstall\*): a row per key, the most common values as columns. Among values most
        // keys have, short ones (names, versions, publishers) come before long ones (command lines, icon paths), so the
        // columns that stay at narrow widths are the readable ones.
        private static IWidget BuildKeys(IReadOnlyList<PSObject> items, int omitted) {
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, long> lengths = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            List<string> order = new List<string>();
            foreach (PSObject item in items) {
                foreach (PSPropertyInfo property in item.Properties) {
                    if (ProviderProperties.Contains(property.Name) || !(property is PSNoteProperty)) { continue; }
                    if (!counts.ContainsKey(property.Name)) { counts[property.Name] = 0; lengths[property.Name] = 0; order.Add(property.Name); }
                    counts[property.Name]++;
                    lengths[property.Name] += (Unwrap(property.Value) as string)?.Length ?? 8;
                }
            }
            int common = Math.Max(1, (items.Count * 3 + 3) / 4);
            List<string> all = order
                .OrderByDescending(name => counts[name] >= common)
                .ThenBy(name => counts[name] >= common && lengths[name] / counts[name] > 40)
                .ThenByDescending(name => counts[name])
                .ThenBy(name => order.IndexOf(name)).ToList();
            List<string> names = all.Take(ColumnLimit).ToList();
            // Column labels are unique: a value named Key (or key) is labelled "Key (value)" beside the key column.
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Key" };
            Dictionary<string, string> labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in names) {
                string label = name;
                for (int n = 2; !used.Add(label); n++) { label = name + (n == 2 ? " (value)" : " (value " + n.ToString(CultureInfo.InvariantCulture) + ")"); }
                labels[name] = label;
            }
            List<PSObject> rows = new List<PSObject>(items.Count);
            foreach (PSObject item in items) {
                PSObject row = new PSObject();
                row.Properties.Add(new PSNoteProperty("Key", item.Properties["PSChildName"]?.Value));
                foreach (string name in names) {
                    PSPropertyInfo? property = item.Properties[name];
                    object? data = property == null ? null : Unwrap(property.Value);
                    row.Properties.Add(new PSNoteProperty(labels[name], Cell(name, Infer(data), data)));
                }
                rows.Add(row);
            }
            IWidget view = EverydayDataView.Build(rows, omitted);
            string? parent = SharedParent(items);
            if (view is Table table && parent != null) {
                table.Title = Text.Markup.Escape(parent);
                table.TitleIndent = 0;
            }
            ViewFacts facts = new ViewFacts();
            facts.Add(items.Count + omitted, "keys");
            facts.Add(all.Count, all.Count == 1 ? "value name" : "value names");
            if (all.Count > names.Count) { facts.Add(new ViewFact("pipe to Format-List for every value")); }
            return new Rows(view, facts);
        }

        private static object? Cell(string name, string kind, object? data) {
            if (data == null) { return null; }
            switch (kind) {
                case "REG_BINARY": case "REG_NONE": return data is byte[] bytes ? Bytes(bytes.Length) : data;
                case "REG_MULTI_SZ":
                    string[] items = Strings(data);
                    string joined = string.Join(", ", items);
                    if (!SecretValues.Enabled || SecretValues.ShouldMask(name, joined) || !items.Any(SecretValues.LooksSecret)) { return SecretValues.Display(name, joined); }
                    // A token among ordinary items: only that item is masked.
                    return TableCell.WithPlaceholders("[muted]" + Text.Markup.Escape(string.Join(", ", items.Select(item => SecretValues.LooksSecret(item) ? SecretValues.Masked(item) : item))) + "[/]");
                default: return SecretValues.Display(name, data);
            }
        }

        // Reads the value types (and REG_EXPAND_SZ text as stored) from the key itself; returns its subkey count.
        private static int? Describe(string path, List<Value> values) {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) { return null; }
            try {
                using (RegistryKey? key = Open(path.Substring(ProviderPrefix.Length))) {
                    if (key == null) { return null; }
                    foreach (Value value in values) {
                        try {
                            value.Kind = KindName(key.GetValueKind(value.Name));
                            if (value.Kind == "REG_EXPAND_SZ") { value.Raw = key.GetValue(value.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string; }
                        } catch (IOException) {
                        } catch (UnauthorizedAccessException) {
                        } catch (System.Security.SecurityException) {
                        }
                    }
                    return key.SubKeyCount;
                }
            } catch (IOException) {
            } catch (UnauthorizedAccessException) {
            } catch (System.Security.SecurityException) {
            } catch (ArgumentException) {
            }
            return null;
        }

        private static RegistryKey? Open(string path) {
            int slash = path.IndexOf('\\');
            string hive = slash < 0 ? path : path.Substring(0, slash);
            string sub = slash < 0 ? string.Empty : path.Substring(slash + 1);
            RegistryHive? root = hive.ToUpperInvariant() switch {
                "HKEY_LOCAL_MACHINE" => RegistryHive.LocalMachine,
                "HKEY_CURRENT_USER" => RegistryHive.CurrentUser,
                "HKEY_CLASSES_ROOT" => RegistryHive.ClassesRoot,
                "HKEY_USERS" => RegistryHive.Users,
                "HKEY_CURRENT_CONFIG" => RegistryHive.CurrentConfig,
                _ => null
            };
            if (root == null) { return null; }
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(root.Value, RegistryView.Default)) {
                return sub.Length == 0 ? baseKey.OpenSubKey(string.Empty, false) : baseKey.OpenSubKey(sub, false);
            }
        }

        // HKLM:\SOFTWARE\... when the item came through a drive, otherwise the provider path.
        private static string DisplayPath(PSObject item, string path) {
            string provider = path.Substring(ProviderPrefix.Length);
            object? drive = Unwrap(item.Properties["PSDrive"]?.Value);
            if (drive is PSDriveInfo info && !string.IsNullOrEmpty(info.Root)) {
                string root = info.Root.TrimEnd('\\');
                if (provider.StartsWith(root, StringComparison.OrdinalIgnoreCase) && (provider.Length == root.Length || provider[root.Length] == '\\')) {
                    return info.Name + ":" + (provider.Length == root.Length ? "\\" : provider.Substring(root.Length));
                }
            }
            return provider;
        }

        private static string? SharedParent(IReadOnlyList<PSObject> items) {
            string? shared = null;
            foreach (PSObject item in items) {
                string? parent = item.Properties["PSParentPath"]?.Value as string;
                if (parent == null) { return null; }
                if (shared == null) { shared = parent; } else if (!string.Equals(shared, parent, StringComparison.OrdinalIgnoreCase)) { return null; }
            }
            if (shared == null || !shared.StartsWith(ProviderPrefix, StringComparison.OrdinalIgnoreCase)) { return shared; }
            // The parent as the first item's drive names it.
            string provider = shared.Substring(ProviderPrefix.Length);
            if (Unwrap(items[0].Properties["PSDrive"]?.Value) is PSDriveInfo info && !string.IsNullOrEmpty(info.Root)) {
                string root = info.Root.TrimEnd('\\');
                if (provider.StartsWith(root, StringComparison.OrdinalIgnoreCase) && (provider.Length == root.Length || provider[root.Length] == '\\')) {
                    return info.Name + ":" + (provider.Length == root.Length ? "\\" : provider.Substring(root.Length));
                }
            }
            return provider;
        }

        // One line of data for the key view: markup, already escaped.
        private static string InlineData(string name, string kind, object? data, int byteLimit) {
            if (data == null) { return "[muted]" + Placeholders.Missing + "[/]"; }
            switch (kind) {
                case "REG_DWORD": case "REG_QWORD": return Number(kind, data);
                case "REG_BINARY": case "REG_NONE":
                    return data is byte[] bytes ? HexBytes(bytes, byteLimit) : Text.Markup.Escape(Convert.ToString(data, CultureInfo.CurrentCulture) ?? string.Empty);
                case "REG_MULTI_SZ":
                    string[] items = Strings(data);
                    if (items.Length == 0) { return "[muted](empty)[/]"; }
                    string joined = string.Join(", ", items);
                    if (SecretValues.Enabled && SecretValues.ShouldMask(name, joined)) { return Masked(joined); }
                    return string.Join("[muted] | [/]", items.Select(ItemMarkup));
                default:
                    string text = Convert.ToString(data, CultureInfo.CurrentCulture) ?? string.Empty;
                    if (text.Length == 0) { return "[muted](empty)[/]"; }
                    if (SecretValues.Enabled && SecretValues.ShouldMask(name, text)) { return Masked(text); }
                    return Text.Markup.Escape(Line(text));
            }
        }

        // The data cell of the Get-ItemProperty view: lists one item per line, expanded text muted under the stored text.
        private static object BlockData(string name, string kind, object? data, string? raw) {
            if (data == null) { return TableCell.WithPlaceholders("[muted]" + Placeholders.Missing + "[/]"); }
            switch (kind) {
                case "REG_DWORD": case "REG_QWORD": return new TableCell(Number(kind, data));
                case "REG_BINARY": case "REG_NONE": return TableCell.WithPlaceholders(data is byte[] bytes ? HexBytes(bytes, 16) : Text.Markup.Escape(Convert.ToString(data, CultureInfo.CurrentCulture) ?? string.Empty));
                case "REG_MULTI_SZ":
                    string[] items = Strings(data);
                    if (items.Length == 0) { return new TableCell("[muted](empty)[/]"); }
                    string joined = string.Join(", ", items);
                    if (SecretValues.Enabled && SecretValues.ShouldMask(name, joined)) { return TableCell.WithPlaceholders(Masked(joined)); }
                    return TableCell.WithPlaceholders(List(items, false));
            }
            string text = Convert.ToString(data, CultureInfo.CurrentCulture) ?? string.Empty;
            string stored = raw ?? text;
            if (stored.Length == 0) { return new TableCell("[muted](empty)[/]"); }
            if (SecretValues.Enabled && (SecretValues.ShouldMask(name, stored) || SecretValues.ShouldMask(name, text))) { return TableCell.WithPlaceholders(Masked(stored)); }
            if (IsPathList(name, stored)) {
                string[] folders = stored.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                return TableCell.WithPlaceholders(List(folders, true));
            }
            string markup = Text.Markup.Escape(stored);
            if (kind == "REG_EXPAND_SZ") {
                string expanded = raw == null ? text : Environment.ExpandEnvironmentVariables(raw);
                if (!string.Equals(expanded, stored, StringComparison.Ordinal)) { markup += "\n[muted]" + Placeholders.Arrow + " " + Text.Markup.Escape(expanded) + "[/]"; }
            }
            return TableCell.WithPlaceholders(markup);
        }

        // Path, PSModulePath, PATHEXT and other ';'-separated lists; folders that do not exist are muted.
        internal static bool IsPathList(string name, string value) =>
            value.IndexOf(';') >= 0 && (name.EndsWith("Path", StringComparison.OrdinalIgnoreCase) || name.EndsWith("Dirs", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "PATHEXT", StringComparison.OrdinalIgnoreCase));

        private static string List(IReadOnlyList<string> items, bool folders) {
            List<string> lines = new List<string>();
            foreach (string item in items.Take(ItemLimit)) {
                if (SecretValues.Enabled && SecretValues.LooksSecret(item)) { lines.Add(Masked(item)); continue; }
                string escaped = Text.Markup.Escape(item);
                bool folder = folders && (item.IndexOf('\\') >= 0 || item.IndexOf('/') >= 0);
                bool exists = true;
                if (folder) {
                    try { exists = Directory.Exists(Environment.ExpandEnvironmentVariables(item)); } catch (ArgumentException) { exists = false; } catch (IOException) { exists = false; }
                }
                lines.Add(exists ? escaped : "[muted]" + escaped + "[/]");
            }
            if (items.Count > ItemLimit) { lines.Add("[muted]+" + (items.Count - ItemLimit).ToString("N0", CultureInfo.CurrentCulture) + " more[/]"); }
            return string.Join("\n", lines);
        }

        // One list item: a secret-shaped item is masked, any other item shown as written.
        private static string ItemMarkup(string item) => SecretValues.Enabled && SecretValues.LooksSecret(item) ? Masked(item) : Text.Markup.Escape(item);

        private static string Masked(string text) => "[muted]" + Text.Markup.Escape(SecretValues.Masked(text)) + "[/]";

        private static string Number(string kind, object data) {
            ulong number;
            switch (data) {
                case int value: number = unchecked((uint)value); break;
                case uint value: number = value; break;
                case long value: number = unchecked((ulong)value); break;
                case ulong value: number = value; break;
                default:
                    return Text.Markup.Escape(Convert.ToString(data, CultureInfo.CurrentCulture) ?? string.Empty);
            }
            string hex = kind == "REG_QWORD" ? number.ToString("x16", CultureInfo.InvariantCulture) : number.ToString("x8", CultureInfo.InvariantCulture);
            return "0x" + hex + " [muted](" + number.ToString("N0", CultureInfo.CurrentCulture) + ")[/]";
        }

        private static string HexBytes(byte[] bytes, int limit) {
            if (bytes.Length == 0) { return "[muted](empty)[/]"; }
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < Math.Min(limit, bytes.Length); i++) {
                if (i > 0) { text.Append(' '); }
                text.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            }
            if (bytes.Length > limit) { text.Append(' ').Append(Placeholders.Ellipsis); }
            return text + " [muted](" + Bytes(bytes.Length) + ")[/]";
        }

        private static string Bytes(int count) => count.ToString("N0", CultureInfo.CurrentCulture) + (count == 1 ? " byte" : " bytes");

        private static string[] Strings(object data) =>
            data is string single ? new[] { single } : data is IEnumerable list ? list.Cast<object?>().Select(item => Convert.ToString(item, CultureInfo.CurrentCulture) ?? string.Empty).ToArray() : new[] { Convert.ToString(data, CultureInfo.CurrentCulture) ?? string.Empty };

        private static string Line(string text) => text.Replace("\r", string.Empty).Replace('\n', ' ');

        private static string DisplayName(string name) => name.Length == 0 ? "(default)" : name;

        private static IEnumerable<string> DefaultFirst(string[] names) => names.Where(name => name.Length == 0).Concat(names.Where(name => name.Length != 0));

        private static string[]? Names(PSObject key) {
            object? names = Invoke(key, "GetValueNames");
            if (names is string[] array) { return array; }
            if (names is IEnumerable list && !(names is string)) { return list.Cast<object?>().Select(name => Convert.ToString(name, CultureInfo.InvariantCulture) ?? string.Empty).ToArray(); }
            return null;
        }

        private static object? Invoke(PSObject key, string method, params object?[] arguments) {
            PSMethodInfo? info = key.Methods[method];
            if (info == null) { return null; }
            try {
                return Unwrap(info.Invoke(arguments));
            } catch (MethodException) {
                return null;
            } catch (RuntimeException) {
                return null;
            }
        }

        private static object? Unwrap(object? value) => value is PSObject wrapped ? wrapped.BaseObject : value;

        private static string? KindName(object? kind) {
            switch (Convert.ToString(kind, CultureInfo.InvariantCulture)) {
                case "String": return "REG_SZ";
                case "ExpandString": return "REG_EXPAND_SZ";
                case "MultiString": return "REG_MULTI_SZ";
                case "DWord": return "REG_DWORD";
                case "QWord": return "REG_QWORD";
                case "Binary": return "REG_BINARY";
                case "None": return "REG_NONE";
                case null: case "": return null;
                default: return "REG_UNKNOWN";
            }
        }

        // Without the key (another computer, no access): the type the value's .NET type implies.
        private static string Infer(object? data) {
            switch (data) {
                case int _: case uint _: return "REG_DWORD";
                case long _: case ulong _: return "REG_QWORD";
                case byte[] _: return "REG_BINARY";
                case string _: return "REG_SZ";
                case IEnumerable _: return "REG_MULTI_SZ";
                default: return "REG_SZ";
            }
        }
    }
}
