using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Layout;
using ConsoleMonster.Localization;
using ConsoleMonster.Styling;
using ConsoleMonster.Values;
using ConsoleMonster.Views;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Dumping {
    /// <summary>Chooses and writes the view of one dumped value, on top of <see cref="ValueShaper"/> and <see cref="ConsoleView"/>.</summary>
    internal static class DumpView {
        /// <summary>Items read from one sequence, so an endless one still returns.</summary>
        internal const int MaxItems = 1000;

        // The title, the view and the note are separate writes (text keeps its natural width when redirected): dumps from
        // several threads take turns.
        private static readonly object Gate = new object();

        internal static void Write(object? value, string? title) {
            List<IWidget> parts = Build(value).ToList();
            lock (Gate) {
                WriteTitle(title);
                foreach (IWidget part in parts) { Terminal.Write(part); }
            }
        }

        internal static void WriteTitle(string? title) {
            if (!string.IsNullOrEmpty(title)) { Terminal.Write(TextBlock.Plain(title!, ThemeToken.Accent)); }
        }

        internal static IWidget EmptyNote() => Note(labels => labels.ChangesEmpty);

        private static IEnumerable<IWidget> Build(object? value) {
            if (value is IWidget widget) { return new[] { widget }; }
            if (value is Exception) { return new[] { ConsoleView.Auto(new[] { value }, new ConsoleViewOptions { View = ConsoleViewKind.Error }) }; }
            object? prepared = ValueShaper.Prepare(value);
            if (prepared == null) { return new[] { Note(_ => "null") }; }
            if (ValueShaper.TryGetItems(prepared, out IEnumerable? items)) { return Items(prepared, items!); }
            return new[] { ValueShaper.IsScalar(prepared) ? Lines(new List<object?> { prepared }) : ConsoleView.Auto(new[] { prepared }) };
        }

        private static IEnumerable<IWidget> Items(object source, IEnumerable sequence) {
            List<object?> items = new List<object?>();
            // A lazy sequence may hand out one instance again and again, so its items are read before it moves on.
            List<ConsoleView.Record?>? records = sequence is ICollection ? null : new List<ConsoleView.Record?>();
            bool more = false;
            foreach (object? item in sequence) {
                if (items.Count == MaxItems) { more = true; break; }
                object? prepared = ValueShaper.Prepare(item);
                items.Add(prepared);
                records?.Add(RecordOf(prepared));
            }
            if (items.Count == 0) { yield return EmptyNote(); yield break; }
            yield return View(items, records);
            if (more) {
                int? total = source is ICollection collection ? collection.Count : source is DataTable table ? table.Rows.Count : (int?)null;
                yield return Note(labels => total.HasValue
                    ? WidgetLabels.Format(labels.MoreCount, (total.Value - MaxItems).ToString("N0", CultureInfo.CurrentCulture)) : labels.MoreUnknown);
            }
        }

        private static readonly ConsoleViewOptions Options = new ConsoleViewOptions();

        private static ConsoleView.Record? RecordOf(object? item) => item == null || ValueShaper.IsScalar(item) ? null : new ConsoleView.Record(item, Options, keepLazy: true);

        // Lines keep every value exact; the automatic view would draw numbers as a chart and cut long strings it reads as code.
        private static IWidget Lines(List<object?> items) =>
            ConsoleView.Auto(items.Select(item => item ?? "null").ToList(), new ConsoleViewOptions { View = ConsoleViewKind.Text });

        private static IWidget View(List<object?> items, List<ConsoleView.Record?>? records) {
            if (items.All(item => item == null || ValueShaper.IsScalar(item))) { return Lines(items); }
            if (ConsoleView.Decide(items) != ConsoleViewKind.Table) { return ConsoleView.Auto(items); }
            // A null item keeps its place as an empty row.
            records ??= items.Select(RecordOf).ToList();
            ConsoleView.RecordColumns columns = new ConsoleView.RecordColumns(records.Where(record => record != null).Select(record => record!).ToList(), Options);
            Table table = new Table();
            foreach (TableColumn column in columns.Columns) { table.Column(column); }
            foreach (ConsoleView.Record? record in records) { table.Values(columns.Values(record)); }
            return table;
        }

        private static IWidget Note(Func<WidgetLabels, string> text) => new ContextWidget(context => TextBlock.Plain(text(context.Labels), ThemeToken.Muted));
    }
}
