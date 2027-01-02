using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell.Display;

// The generic view's presentation: compact cards for a few wide records, a table of the most informative columns for many.
internal static class GenericRecordView {
    // A table keeps at most this many columns; the rest are counted below it.
    private const int MaximumColumns = 12;
    private const int ColumnCap = 40;

    internal static IWidget Build(IReadOnlyList<object> objects, DefaultDisplayContext context, GenericViewShape shape, int? rowLimit) {
        if (objects.Count == 0) { return TextBlock.Plain(string.Empty); }
        int limit = DisplayRows.Limit(rowLimit, FrameScale.For(context.Profile).Length);
        CultureInfo culture = context.Culture;
        List<Column> columns = Columns(objects, shape, culture);
        bool cards = objects.Count == 1 || (objects.Count <= DisplayRows.Cards && (limit == 0 || objects.Count <= limit) && !Fits(columns, context.Width));
        int shown = limit == 0 ? objects.Count : Math.Min(objects.Count, cards ? Math.Min(limit, DisplayRows.Cards) : limit);
        long more = context.MoreRecords + objects.Count - shown;
        return cards ? Cards(objects, shown, more, shape, columns, culture) : BuildTable(objects, shown, more, columns, context);
    }

    private static List<Column> Columns(IReadOnlyList<object> objects, GenericViewShape shape, CultureInfo culture) {
        List<Column> columns = new List<Column>(shape.Members.Count);
        foreach (GenericViewMember member in shape.Members) {
            Column column = new Column(member, objects.Count);
            HashSet<object> distinct = new HashSet<object>();
            long length = 0;
            for (int row = 0; row < objects.Count; row++) {
                object? value = member.Convert(GenericViewShape.Read(member, objects[row]));
                column.Values[row] = value;
                if (GenericViewShape.IsEmpty(value)) { continue; }
                column.Filled++;
                column.Sample ??= value;
                string text = value is string plain ? plain : DisplayData.IsScalar(value!) ? Convert.ToString(value, culture) ?? string.Empty : value!.GetType().Name;
                if (distinct.Count < 2) { distinct.Add(DisplayData.IsScalar(value!) ? value! : text); }
                int width = Width(member, value!, text, culture);
                length += width;
                column.Widest = Math.Max(column.Widest, Math.Min(width, ColumnCap));
            }
            if (column.Filled == 0) { continue; }
            column.Varies = distinct.Count > 1;
            double average = (double)length / column.Filled;
            // Filled, varying, short columns say the most about a set of records.
            column.Score = column.Filled * 100.0 / objects.Count + (column.Varies || objects.Count < 3 ? 50 : 0) - (average > 60 ? 30 : 0);
            column.IsIdentity = ReferenceEquals(member, shape.Identity);
            columns.Add(column);
        }
        return columns;
    }

    // About how many cells a value takes once presented: dates and durations print short, nested values by their name.
    private static int Width(GenericViewMember member, object value, string text, CultureInfo culture) {
        if (GenericViewShape.Sentinel(member.Name, value) is string sentinel) { return sentinel.Length; }
        switch (value) {
            case long _ when Sized(member): return 9;
            case string plain: return Math.Min(plain.Length, 200);
            case DateTime _: case DateTimeOffset _: return 10;
            case TimeSpan _: return 9;
            case bool _: return 5;
            case Enum _: return text.Length + 2;
            case byte[] bytes: return Math.Min(bytes.Length, 32) * 2;
            case System.Collections.ICollection _: return ColumnCap;
        }
        if (DisplayData.IsScalar(value)) { return value is IFormattable number && !(value is Guid) ? number.ToString("N0", culture).Length : text.Length; }
        return (GenericViewShape.NestedText(value, culture) ?? text).Length;
    }

    // Records whose fields need more than about two screen widths read better as cards than as a table that hides most of them.
    private static bool Fits(List<Column> columns, int width) {
        int total = 0;
        foreach (Column column in columns) { total += MinimumWidth(column) + 2; }
        return total <= 2 * Math.Max(40, width);
    }

    // Columns hide (lowest score first) rather than shrink below a readable width.
    private static int MinimumWidth(Column column) {
        int header = Math.Min(column.Member.Name.Length, 16);
        return column.Sample is string ? Math.Max(Math.Min(column.Widest, 16), Math.Min(header, column.Widest)) : Math.Max(column.Widest, header);
    }

    private static IWidget BuildTable(IReadOnlyList<object> objects, int shown, long more, List<Column> all, DefaultDisplayContext context) {
        CultureInfo culture = context.Culture;
        // Text that is the same on every shown row says something about the whole set: it moves to the header line.
        List<Column> lifted = shown < 2 ? new List<Column>() : all.Where(column => !column.IsIdentity && Constant(column, shown, culture) != null).Take(MaximumLifted).ToList();
        all = all.Where(column => !lifted.Contains(column)).ToList();
        // Keep the identity column and the best scoring others, in their declared order.
        HashSet<Column> chosen = new HashSet<Column>(all.Where(column => column.IsIdentity)
            .Concat(all.Where(column => !column.IsIdentity).OrderByDescending(column => column.Score).Take(MaximumColumns - (all.Any(column => column.IsIdentity) ? 1 : 0))));
        List<Column> columns = all.Where(chosen.Contains).OrderBy(column => column.IsIdentity ? 0 : 1).ToList();
        Table table = new Table { Border = TableBorder.Rule, RecordViewRows = 0, ShowCardCount = false };
        if (lifted.Count > 0) {
            long total = shown + more;
            string noun = Noun(objects[0].GetType(), total);
            string count = context.OpenEnded ? "first " + shown.ToString("N0", culture) + " " + noun : total.ToString("N0", culture) + " " + noun;
            table.Title = Markup.Escape(string.Join(context.Own(" · "), lifted.Select(column => Constant(column, shown, culture)!).Concat(new[] { count })));
        }
        foreach (Column column in columns) {
            table.Column(new TableColumn(Markup.Escape(column.Member.Name)) {
                IsKey = column.IsIdentity,
                MinWidth = Math.Max(1, MinimumWidth(column)),
                // Numbers stay right-aligned when a muted word such as "never" shares their column.
                Alignment = IsNumber(column.Sample) ? HorizontalAlignment.Right : (HorizontalAlignment?)null,
                Priority = (int)Math.Round(column.Score),
                Presenter = Presenter(column, DateDisplay.Relative, objects[0].GetType())
            });
        }
        for (int row = 0; row < shown; row++) {
            object?[] cells = new object?[columns.Count];
            for (int index = 0; index < columns.Count; index++) { cells[index] = GenericViewShape.Cell(columns[index].Member.Name, columns[index].Values[row], culture); }
            table.Values(cells);
        }
        if (more > 0) {
            // The table's own footer then says "+N more" with the hidden columns, in one line.
            table.MaxRows = shown;
            table.TotalRowCount = (int)Math.Min(int.MaxValue, shown + more);
        }
        int dropped = all.Count - columns.Count;
        if (dropped <= 0) { return table; }
        return new Rows(table, Note("+" + dropped.ToString("N0", culture) + (dropped == 1 ? " more field" : " more fields")
            + (Output.HostHints.PowerShell ? context.Own(" · ") + "pipe to Format-List for every field" : string.Empty)));
    }

    private static IWidget Cards(IReadOnlyList<object> objects, int shown, long more, GenericViewShape shape, List<Column> columns, CultureInfo culture) {
        List<IWidget> cards = new List<IWidget>(shown + 1);
        for (int row = 0; row < shown; row++) {
            object item = objects[row];
            object? identity = shape.Identity == null ? null : columns.FirstOrDefault(column => column.IsIdentity)?.Values[row];
            string title = identity != null && DisplayData.IsScalar(identity) ? Convert.ToString(identity, culture) ?? string.Empty : item.GetType().Name;
            RecordView card = new RecordView("[bold]" + Markup.Escape(title) + "[/]");
            int empty = 0;
            foreach (GenericViewMember member in shape.Members) {
                Column? column = columns.FirstOrDefault(candidate => ReferenceEquals(candidate.Member, member));
                object? value = column?.Values[row];
                if (column != null && column.IsIdentity) { continue; }
                if (GenericViewShape.IsEmpty(value)) { empty++; continue; }
                object? cell = GenericViewShape.Cell(member.Name, value, culture);
                if (cell is TableCell markup) { card.Field(member.Name, markup); }
                else { card.Field(member.Name, cell, Presenter(column!, DateDisplay.Both, shape.Type)); }
            }
            if (empty > 0) { card.Summary = "+" + empty.ToString("N0", culture) + " empty"; }
            cards.Add(card);
        }
        if (more > 0) { cards.Add(new ViewHint { MoreRows = more }); }
        return cards.Count == 1 ? cards[0] : new Rows(cards.ToArray()) { Gap = 1 };
    }

    // At most this many constant columns move to the header line; more would make it a sentence.
    private const int MaximumLifted = 3;

    // The text shared by every shown row, for text and status-like values only: a shared number or flag reads poorly alone.
    private static string? Constant(Column column, int shown, CultureInfo culture) {
        object? first = column.Values[0];
        if (!(first is string || first is Enum) || GenericViewShape.IsEmpty(first)) { return null; }
        string text = Convert.ToString(first, culture) ?? string.Empty;
        for (int row = 1; row < shown; row++) {
            if (!string.Equals(Convert.ToString(column.Values[row], culture), text, StringComparison.Ordinal)) { return null; }
        }
        return text.Length > ColumnCap ? null : text;
    }

    // "processes" for ProcessInfo, "certificate templates" for CertificateTemplate.
    private static string Noun(Type type, long count) {
        string name = type.Name;
        foreach (string suffix in new[] { "Info", "Data", "Result", "Record", "Item", "Entry", "Object", "Model" }) {
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal)) { name = name.Substring(0, name.Length - suffix.Length); break; }
        }
        string words = System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z0-9])(?=[A-Z])", " ").ToLowerInvariant();
        if (count == 1) { return words; }
        if (words.EndsWith("s", StringComparison.Ordinal) || words.EndsWith("x", StringComparison.Ordinal) || words.EndsWith("sh", StringComparison.Ordinal) || words.EndsWith("ch", StringComparison.Ordinal)) { return words + "es"; }
        if (words.Length > 1 && words.EndsWith("y", StringComparison.Ordinal) && "aeiou".IndexOf(words[words.Length - 2]) < 0) { return words.Substring(0, words.Length - 1) + "ies"; }
        return words + "s";
    }

    private static bool Sized(GenericViewMember member) => member.Unit == DefaultDisplayUnit.Bytes || member.Unit == DefaultDisplayUnit.Kilobytes || member.Unit == DefaultDisplayUnit.Megabytes;

    private static ICellPresenter? Presenter(Column column, DateDisplay dates, Type source) {
        if (Sized(column.Member)) { return CellPresenters.Bytes; }
        if (column.Member.Unit == DefaultDisplayUnit.Milliseconds || column.Member.Unit == DefaultDisplayUnit.Seconds) { return CellPresenters.Duration; }
        object? sample = column.Sample;
        Type? type = sample?.GetType() ?? column.Member.Type;
        Type actual = Nullable.GetUnderlyingType(type) ?? type;
        if (actual == typeof(DateTime) || actual == typeof(DateTimeOffset)) { return new DatePresenter(dates); }
        return CellPresenters.ForMember(column.Member.Name, type, source) ?? CellPresenters.ForColumn(column.Member.Name, sample);
    }

    private static bool IsNumber(object? value) => value is int || value is long || value is double || value is float || value is decimal
        || value is short || value is uint || value is ulong || value is ushort;

    private static IWidget Note(string text) => TextBlock.FromMarkup("[muted]" + Markup.Escape(text) + "[/]");

    private sealed class Column {
        internal Column(GenericViewMember member, int rows) { Member = member; Values = new object?[rows]; }
        internal GenericViewMember Member { get; }
        internal object?[] Values { get; }
        internal object? Sample { get; set; }
        internal int Filled { get; set; }
        internal int Widest { get; set; }
        internal bool Varies { get; set; }
        internal bool IsIdentity { get; set; }
        internal double Score { get; set; }
    }
}
