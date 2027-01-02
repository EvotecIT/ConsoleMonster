using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    internal static partial class PSItems {
        // Adapt records once; the shared factory validates the complete typed definition before building a chart.
        internal static void ChartData(ChartOptions options, IEnumerable<object> input, int missing = 0) {
            var samples = new List<double>(options.Values ?? Array.Empty<double>());
            var labels = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (ChartItem existing in options.Items) { Chart.UniqueLabel(existing.Key, labels); }
            List<double>? line = null;
            int place = 0;
            foreach (object item in input) {
                object? raw = PSText.Unwrap(item);
                if (raw == null) { throw new PSArgumentException("Chart data cannot contain null."); }
                object record = Item(item);
                if (options.Type == ChartType.Histogram || options.Type == ChartType.Sparkline) {
                    if (raw is IDictionary) { throw new PSArgumentException("A " + options.Type + " chart takes numbers, not a hashtable. Pass its Values, or use -Property for objects."); }
                    samples.Add(ChartNumber(raw));
                } else if (options.Type == ChartType.Line || options.Type == ChartType.Scatter) {
                    if (raw is ChartSeries series) { options.Series.Add(series); }
                    else if (raw is string key) { options.Series.Add(new ChartSeries(key)); }
                    // Plain numbers are the points of one line.
                    else if (options.Type == ChartType.Line && Chart.TryNumber(raw, out double point)) {
                        if (line == null) { line = new List<double>(); place = options.Series.Count; }
                        line.Add(point);
                    }
                    else if (raw is IDictionary dictionary && !HasField(dictionary, "Key")) {
                        foreach (DictionaryEntry entry in dictionary) { options.Series.Add(Series(PSWidgets.ToText(entry.Key), entry.Value)); }
                    } else {
                        RecordFields(record, "Key Label Role Values");
                        object? keyValue = Field(record, "Key");
                        if (keyValue == null) { throw new PSArgumentException("A chart series needs Key, with optional Label, Role and Values."); }
                        object? role = Field(record, "Role");
                        var parsed = Series(PSText.PlainText(keyValue), Field(record, "Values"), role == null ? (ThemeToken?)null : LanguagePrimitives.ConvertTo<ThemeToken>(role));
                        if (Field(record, "Label") is object label) { parsed.Label = PSText.PlainText(label); parsed.LabelText = label as Text.RichText; }
                        options.Series.Add(parsed);
                    }
                } else {
                    if (raw is ChartItem bar) { AddChartItem(options, bar, labels); }
                    else if (raw is IDictionary dictionary && !HasField(dictionary, "Label")) {
                        foreach (DictionaryEntry entry in dictionary) { AddChartItem(options, new ChartItem(PSWidgets.ToText(entry.Key), ChartNumber(entry.Value)), labels); }
                    } else {
                        // Plain numbers are bars labelled by their place in the input.
                        if (options.Type == ChartType.Bar && !(raw is string) && Chart.TryNumber(raw, out double number)) {
                            AddChartItem(options, new ChartItem((options.Items.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), number), labels);
                            continue;
                        }
                        string? problem = null;
                        ChartItem? parsed = BarItemFrom(record, ref problem);
                        if (parsed == null) { throw new PSArgumentException(problem ?? "A bar needs Label and a finite numeric Value. For other objects, name the number with -Property."); }
                        AddChartItem(options, parsed, labels);
                    }
                }
            }
            if (options.Type == ChartType.Histogram || options.Type == ChartType.Sparkline) { options.Values = samples.ToArray(); }
            if (line != null) {
                if (missing > 0) { throw Gap("A Line chart", missing); }
                options.Series.Insert(place, Series(UnusedKey(options), line));
            }
        }

        // The factory joins series with the same key, so plain numbers never take the key of a series with a name.
        private static string UnusedKey(ChartOptions options) {
            string key = "Value";
            for (int number = 2; options.Series.Any(series => series.Key == key); number++) { key = "Value " + number.ToString(System.Globalization.CultureInfo.InvariantCulture); }
            return key;
        }

        private static void AddChartItem(ChartOptions options, ChartItem item, IDictionary<string, int> labels) {
            if (!string.Equals(item.Key, item.Label, StringComparison.Ordinal)) {
                if (!labels.ContainsKey(item.Key)) { labels.Add(item.Key, 1); }
                options.Items.Add(item);
                return;
            }
            string label = Chart.UniqueLabel(item.Label, labels);
            if (label == item.Label) { options.Items.Add(item); return; }
            // A stacked segment takes its colour from a status word, which the numbered label no longer is.
            ThemeToken? role = item.Role;
            if (options.Type == ChartType.Stacked && (role == null || role == ThemeToken.Muted || role == ThemeToken.Text || role == ThemeToken.Subtle)
                && StatusKinds.TryParse(item.Label, out StatusKind status)) { role = status.ToToken(); }
            options.Items.Add(new ChartItem(label, item.Value, role, label) {
                LabelText = item.LabelText?.Append(label.Substring(item.Label.Length)), MissingText = item.MissingText, Status = item.Status
            });
        }

        private static ChartSeries Series(string key, object? values, ThemeToken? role = null) {
            var series = new ChartSeries(key, role);
            if (values != null) {
                foreach (double value in SeriesValues(key, values)) { series.Add(value, 0); }
            }
            return series;
        }

        // A missing sample is not zero, and leaving it out would move every later one, so a chart that cannot show a gap refuses it.
        internal static PSArgumentException Gap(string chart, int missing) => new PSArgumentException(
            chart + " cannot show a gap, and " + (missing == 1 ? "1 sample has" : missing.ToString(System.Globalization.CultureInfo.InvariantCulture) + " samples have")
            + " no value. Leave out missing samples before you draw the chart, or give them a number.");

        private static List<double> SeriesValues(string key, object values) {
            int missing = 0;
            List<object> samples = Items(values, ref missing);
            if (missing > 0) { throw Gap("The series '" + key + "'", missing); }
            return samples.ConvertAll(ChartNumber);
        }

        private static double ChartNumber(object? value) {
            if (!Chart.TryNumber(PSText.Unwrap(value), out double number)) { throw new PSArgumentException("A chart requires a finite numeric Value."); }
            return number;
        }

        internal static bool HasField(IDictionary dictionary, string name) {
            foreach (object key in dictionary.Keys) { if (string.Equals(PSWidgets.ToText(key), name, StringComparison.OrdinalIgnoreCase)) { return true; } }
            return false;
        }
    }
}
