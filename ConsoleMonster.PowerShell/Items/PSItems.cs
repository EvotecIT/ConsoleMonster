using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management.Automation;
using System.Runtime.CompilerServices;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>
    /// Maps item objects (records, plain values and pipeline input) onto the existing add methods of
    /// a widget. Containers use it for their script block and pipeline input. The shared item builder also handles widgets made
    /// earlier. No rendering or layout logic lives here: every item ends in one of the widget's own public methods.
    /// </summary>
    internal static partial class PSItems {
        /// <summary>What a widget accepts, for error messages and help.</summary>
        internal static string Accepted(object widget) {
            switch (widget) {
                case Flow _:
                    return "step names, typed flow items or records with Kind = Node, Edge or Branch";
                case Tree _:
                case TreeNode _:
                    return "records with Label and Children, typed TreeNode values or strings";
                case KeyValueList _:
                    return "records with Key and Value, typed KeyValueItem values or dictionaries";
                case StatusList _:
                    return "records with Key, Label, Status and Detail, or typed StatusItem values";
                case Phases _:
                    return "status records, typed StatusItem values or phase names";
                case BarChart _:
                case StackedBar _:
                    return "records with Label, Value and Role, or typed ChartItem values";
                case LineChart _:
                    return "records with Key, Label, Values and Role, or typed ChartSeries values";
                case LogRegion _:
                    return "records with Message, Level and AtSeconds, typed LogEntry values or strings";
                case Lanes _:
                    return "records with Key, Label and Value, typed Lane values or strings";
                case CellMap _:
                    return "status words (Pass, Fail, Warn, Skip, Running, Pending)";
                case Sparkline _:
                case Histogram _:
                    return "numbers";
                case LiveTable _:
                    return "objects or hashtables with a property per column";
                default:
                    return "nothing (this widget has no items)";
            }
        }

        /// <summary>Runs a script block (or takes a value or an array) and returns the items it produced, unwrapped.</summary>
        internal static List<object> Items(object? content) {
            List<object> items = new List<object>();
            object? raw = PSText.Unwrap(content);
            if (raw == null) {
                return items;
            }
            if (raw is ScriptBlock script) {
                foreach (PSObject emitted in script.Invoke()) {
                    Flatten(items, emitted);
                }
            } else {
                Flatten(items, content);
            }
            return items;
        }

        private static void Flatten(List<object> items, object? value, List<object>? path = null) {
            object? raw = PSText.Unwrap(value);
            if (raw == null) {
                return;
            }
            // Arrays and lists are their items (a double[] of samples, a List of nodes); strings, dictionaries and
            // widgets are one item each.
            if (raw is IEnumerable enumerable && !(raw is string) && !(raw is IDictionary) && !(raw is Layout.IWidget) && !(raw is PSCustomObject)) {
                PSCollectionPath.Enter(ref path, raw);
                try {
                    foreach (object? element in enumerable) { Flatten(items, element, path); }
                } finally { path!.RemoveAt(path.Count - 1); }
                return;
            }
            items.Add(Item(value!));
        }

        // The item itself, except a [pscustomobject], whose properties live on its PowerShell wrapper.
        private static object Item(object value) {
            object? raw = PSText.Unwrap(value);
            return raw == null || raw is PSCustomObject ? value : raw;
        }

        /// <summary>Adds every item to the widget; throws a terminating error for items the widget does not take.</summary>
        internal static void AddAll(PSCmdlet cmdlet, object widget, IEnumerable<object> items, string? keyProperty = null) {
            foreach (object item in items) {
                if (!TryAdd(widget, item, keyProperty, out string? problem)) {
                    cmdlet.ThrowTerminatingError(new ErrorRecord(
                        new PSArgumentException(problem ?? (TypeLabel(item) + " cannot be added to a " + widget.GetType().Name + ". It takes " + Accepted(widget) + ".")),
                        "ConsoleMonsterItemNotAccepted", ErrorCategory.InvalidArgument, item));
                }
            }
        }

        private static string TypeLabel(object item) => item is string ? "A string" : "A " + item.GetType().Name;

        /// <summary>Adds one item through the widget's own methods.</summary>
        internal static bool TryAdd(object widget, object item, string? keyProperty, out string? problem) {
            problem = null;
            item = Item(item);
            switch (widget) {
                case Flow flow:
                    return PSFlowItems.TryAdd(flow, item, out problem);
                case Tree tree:
                    return TryAddNode(tree.Root, item);
                case TreeNode node:
                    return TryAddNode(node, item);
                case KeyValueList list:
                    return TryAddPair(list, item);
                case StatusList status:
                    if (item is string statusName) {
                        status.Set(statusName, Text.Markup.Escape(statusName), StatusKind.Pending);
                        return true;
                    }
                    if (StatusItemFrom(item, ref problem) is StatusItem statusItem) {
                        status.Set(statusItem.Key, statusItem.Label, statusItem.Status, statusItem.Detail);
                        return true;
                    }
                    return false;
                case Phases phases:
                    if (item is string phaseName) {
                        phases.Set(phaseName);
                        return true;
                    }
                    // A record with ParentKey is an item of that phase, shown when the phase fans out.
                    string? parent = IsRecord(item) && Field(item, "ParentKey") is object owner ? PSWidgets.KeyText(owner) : null;
                    if (StatusItemFrom(item, ref problem, parent != null ? "ParentKey" : null) is StatusItem phase) {
                        if (parent == null) {
                            phases.Set(phase.Key, phase.Status, phase.Label, phase.Detail);
                        } else if (phases.Items.Any(existing => existing.Key == parent)) {
                            phases.Item(parent, phase.Key, phase.Status, phase.Label, phase.Detail);
                        } else {
                            problem = "The phase '" + parent + "' must come before its items.";
                            return false;
                        }
                        return true;
                    }
                    return false;
                case BarChart bars:
                    if (BarItemFrom(item, ref problem) is ChartItem bar) {
                        if (bar.LabelText != null) {
                            bars.Add(bar.LabelText, bar.Value, bar.Role, bar.Key);
                        } else {
                            bars.Add(bar.Label, bar.Value, bar.Role, bar.Key);
                        }
                        return true;
                    }
                    return false;
                case StackedBar stacked:
                    if (BarItemFrom(item, ref problem) is ChartItem segment) {
                        if (segment.LabelText != null) {
                            stacked.Add(segment.LabelText, segment.Value, segment.Role, segment.Key);
                        } else {
                            stacked.Add(segment.Label, segment.Value, segment.Role, segment.Key);
                        }
                        return true;
                    }
                    return false;
                case LineChart chart:
                    if (TryAddSeriesRecord(chart, item)) { return true; }
                    if (item is ChartSeries series) {
                        ThemeToken? token = series.Role;
                        ChartSeries attached = chart.Series(series.Key, token);
                        attached.Label = series.Label;
                        attached.LabelText = series.LabelText;
                        foreach (double value in series.Values) {
                            chart.Add(series.Key, value);
                        }
                        return true;
                    }
                    return false;
                case LogRegion log:
                    if (TryAddLogRecord(log, item)) { return true; }
                    if (item is LogEntry entry) {
                        log.Write(entry);
                        return true;
                    }
                    if (item is string line) {
                        log.Write(line);
                        return true;
                    }
                    return false;
                case Lanes lanes:
                    return TryAddLane(lanes, item);
                case CellMap cells:
                    if (item is StatusKind cellState) {
                        cells.Add(cellState);
                        return true;
                    }
                    if (item is string word && StatusKinds.TryParse(word, out StatusKind parsed)) {
                        cells.Add(parsed);
                        return true;
                    }
                    problem = "'" + item + "' is not a status. Use one of: " + string.Join(", ", StatusKinds.Words) + ".";
                    return false;
                case Sparkline sparkline:
                    if (TryNumber(item, out double sample)) {
                        sparkline.Add(sample);
                        return true;
                    }
                    return false;
                case Histogram histogram:
                    if (TryNumber(item, out double counted)) {
                        histogram.Add(counted);
                        return true;
                    }
                    return false;
                case LiveTable table:
                    return TryAddRow(table, item, keyProperty, out problem);
                default:
                    return false;
            }
        }

        private static bool TryAddNode(TreeNode parent, object item) {
            if (TryAddNodeRecord(parent, item)) { return true; }
            if (item is TreeNode node) {
                parent.Add(node);
                return true;
            }
            if (item is Text.RichText rich) {
                parent.Add(rich);
                return true;
            }
            if (item is string label) {
                // Strings are data (member names, paths): shown literally. Label/Children records takes markup.
                parent.Add(Text.Markup.Escape(label));
                return true;
            }
            return false;
        }

        // Numbers, dates and missing values stay values, so the list formats them like a table, in the culture of -Presentation.
        internal static void AddValue(KeyValueList list, string key, object? value) {
            object? raw = PSText.Unwrap(value);
            if (raw == null || raw is IFormattable && !(raw is Enum)) { list.Value(key, raw); }
            else { list.Add(key, Text.Markup.Escape(PSWidgets.ToText(value))); }
        }

        private static bool TryAddPair(KeyValueList list, object item) {
            if (TryAddPairRecord(list, item)) { return true; }
            if (item is KeyValueItem pair) {
                list.Add(pair);
                return true;
            }
            if (item is IDictionary dictionary) {
                foreach (DictionaryEntry entry in dictionary) {
                    AddValue(list, PSWidgets.ToText(entry.Key), entry.Value);
                }
                return true;
            }
            if (item is PSObject record) {
                foreach (PSPropertyInfo property in record.Properties) {
                    if (property.IsGettable) {
                        AddValue(list, property.Name, Property(record, record, property.Name));
                    }
                }
                return true;
            }
            return false;
        }

        private static bool TryAddLane(Lanes lanes, object item) {
            if (TryAddLaneRecord(lanes, item)) { return true; }
            if (item is Lane spec) {
                lanes.Add(spec);
                return true;
            }
            if (item is Text.RichText rich) {
                lanes.Add(rich.PlainText, rich);
                return true;
            }
            if (item is string key) {
                lanes.Add(key, key);
                return true;
            }
            return false;
        }

        private static StatusItem? StatusItemFrom(object item, ref string? problem, string? extraField = null) {
            if (item is StatusItem statusItem) {
                return statusItem;
            }
            if (IsRecord(item)) {
                RecordFields(item, extraField == null ? "Key Label Status Detail" : "Key Label Status Detail " + extraField);
                // @{ Label = 'Restore'; Status = 'Pass'; Detail = '1.6 s' } (or such an object) reads like the item cmdlet's parameters.
                string label = PSWidgets.ToText(Field(item, "Label") ?? Field(item, "Key"));
                if (label.Length == 0) {
                    problem = "A status item needs a Label value.";
                    return null;
                }
                StatusKind status = StatusKind.Pending;
                object? state = Field(item, "Status");
                if (state is StatusKind kind) {
                    status = kind;
                } else if (state != null && !StatusKinds.TryParse(PSWidgets.ToText(state), out status)) {
                    problem = "'" + PSWidgets.ToText(state) + "' is not a status. Use one of: " + string.Join(", ", StatusKinds.Words) + ".";
                    return null;
                }
                object? detail = Field(item, "Detail");
                string key = PSWidgets.KeyText(Field(item, "Key") ?? label);
                return new StatusItem(key, RecordLabel(Field(item, "Label") ?? label), status, detail == null ? null : PSWidgets.ToText(detail));
            }
            return null;
        }

        private static ChartItem? BarItemFrom(object item, ref string? problem) {
            if (item is ChartItem chartItem) {
                return chartItem;
            }
            if (IsRecord(item)) {
                RecordFields(item, "Key Label Value Role", "To chart ordinary objects, pick the columns: -Property <number> -Label <name>.");
                object? label = Field(item, "Label");
                object? value = Field(item, "Value");
                if (label == null || value == null || !TryNumber(value, out double number)) {
                    problem = "A bar needs a Label and a numeric Value.";
                    return null;
                }
                ThemeToken? token = null;
                object? tone = Field(item, "Role");
                if (tone != null) {
                    string toneText = PSWidgets.ToText(tone);
                    if (int.TryParse(toneText, out _) || !Enum.TryParse(toneText, true, out ThemeToken parsed) || !Enum.IsDefined(typeof(ThemeToken), parsed)) {
                        problem = "'" + toneText + "' is not a role. Use a theme role such as Pass, Fail, Warn, Accent or Series1 to Series6.";
                        return null;
                    }
                    token = parsed;
                }
                return new ChartItem(PSText.PlainText(label), number, token, Field(item, "Key") as string) { LabelText = label as Text.RichText };
            }
            return null;
        }

        private static bool TryAddRow(LiveTable table, object item, string? keyProperty, out string? problem) {
            try {
                Live.ConsoleTableRow row = Binding.TableBindings.Project(table, item, keyProperty);
                table.Set(row.Key, row.Values);
                if (row.Group != null) { table.SetGroup(row.Key, row.Group); }
                problem = null;
                return true;
            } catch (ArgumentException error) {
                problem = error.Message;
                return false;
            }
        }

        private static object? Property(PSObject row, object item, string name) {
            if (item is IDictionary dictionary) {
                return Lookup(dictionary, name);
            }
            PSPropertyInfo? property = row.Properties[name];
            if (property == null) {
                return null;
            }
            try {
                object? value = property.Value;
                return value == null ? null : Binding.PSObjectMemberSource.Identity(value);
            } catch (GetValueException) {
                return null;
            }
        }

        // A hashtable or an object with properties (not a string, number or other plain value).
        private static bool IsRecord(object item) => item is IDictionary || item is PSObject || !(item is string || item is IConvertible || item is Layout.IWidget);

        // A value from a hashtable key or an object property, case-insensitively.
        internal static object? Field(object item, string name) {
            if (item is IDictionary dictionary) {
                return Lookup(dictionary, name);
            }
            PSObject record = item as PSObject ?? PSObject.AsPSObject(item);
            return Property(record, item, name);
        }

        private static object? Lookup(IDictionary dictionary, string name) {
            foreach (DictionaryEntry entry in dictionary) {
                if (string.Equals(PSWidgets.ToText(entry.Key), name, StringComparison.OrdinalIgnoreCase)) {
                    return entry.Value == null ? null : Binding.PSObjectMemberSource.Identity(entry.Value);
                }
            }
            return null;
        }

        private static bool TryNumber(object item, out double value) => Chart.TryNumber(PSText.Unwrap(item), out value);
    }
}
