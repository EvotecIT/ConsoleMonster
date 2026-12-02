using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Layout;
using ConsoleMonster.Views;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell.Display;

// Row limits and worst-first ordering shared by collected registrations and the generic view.
internal static class DisplayRows {
    internal const int TableRows = 50;
    internal const int Cards = 10;

    /// <summary>The effective row limit: 0 shows every record (Full length or an explicit 0).</summary>
    internal static int Limit(int? declared, ConsoleViewLength? length) => length == ConsoleViewLength.Full ? 0 : declared ?? TableRows;

    /// <summary>Severity buckets: 0 critical, 1 error or fail, 2 warning, 3 unknown, 4 informational, 5 healthy.</summary>
    internal static double Rank(object? value) {
        if (value == null) { return 3; }
        if (!(value is Enum) && IsNumber(value)) {
            // Numeric severities rank higher as worse, ahead of words.
            return -Convert.ToDouble(value, CultureInfo.InvariantCulture) - 1;
        }
        switch ((Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty).Trim().Replace(" ", string.Empty).ToLowerInvariant()) {
            case "critical": case "crit": case "fatal": case "emergency": case "alert":
                return 0;
            case "error": case "err": case "errored": case "fail": case "failed": case "failure": case "high": case "severe": case "unhealthy": case "down": case "broken":
                return 1;
            case "warning": case "warn": case "medium": case "moderate": case "investigate": case "degraded": case "inconclusive":
                return 2;
            case "low": case "info": case "information": case "informational": case "notice":
                return 4;
            case "pass": case "passed": case "ok": case "success": case "succeeded": case "healthy": case "good": case "none": case "compliant": case "running":
                return 5;
            default:
                return 3;
        }
    }

    /// <summary>A stable worst-first copy of the records.</summary>
    internal static List<object> WorstFirst(IReadOnlyList<object> items, Func<object, object?> severity) {
        List<KeyValuePair<double, int>> keys = new List<KeyValuePair<double, int>>(items.Count);
        for (int index = 0; index < items.Count; index++) { keys.Add(new KeyValuePair<double, int>(Rank(Read(severity, items[index])), index)); }
        keys.Sort((left, right) => left.Key != right.Key ? left.Key.CompareTo(right.Key) : left.Value.CompareTo(right.Value));
        List<object> ordered = new List<object>(items.Count);
        foreach (KeyValuePair<double, int> key in keys) { ordered.Add(items[key.Value]); }
        return ordered;
    }

    internal static object? Read(Func<object, object?> severity, object item) {
        try { return severity(item); }
        catch (Exception error) when (!(error is OutOfMemoryException) && !(error is StackOverflowException)) { return null; }
    }

    /// <summary>Reads a registration's severity member without running application getters.</summary>
    internal static Func<object, object?>? Reader(DefaultDisplayRegistration registration) {
        string? member = registration.SeverityMember;
        if (string.IsNullOrWhiteSpace(member)) { return null; }
        return item => DisplayData.Read(item, member!) ?? ReadGeneric(registration, item, member!);
    }

    private static object? ReadGeneric(DefaultDisplayRegistration registration, object item, string member) {
        if (registration.Generic == null || !registration.Generic.ReadComputedProperties) { return null; }
        System.Reflection.PropertyInfo? property = item.GetType().GetProperty(member, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.IgnoreCase);
        return property != null && property.GetIndexParameters().Length == 0 ? property.GetValue(item, null) : null;
    }

    /// <summary>Builds a collected batch, worst first when the view names a severity member; a table builder's rows stop at the row limit.</summary>
    internal static IWidget Collected(DefaultDisplayRegistration view, object[] objects, DefaultDisplayContext context, long more, ConsoleViewLength? length, bool openEnded = false) {
        Func<object, object?>? severity = DisplayRows.Reader(view);
        IReadOnlyList<object> ordered = severity == null ? objects : DisplayRows.WorstFirst(objects, severity);
        context.MoreRecords = more;
        context.OpenEnded = openEnded;
        IWidget widget = view.Builder(ordered, context);
        int limit = DisplayRows.Limit(view.RowLimit, length ?? Frames.FrameScale.For(context.Profile).Length);
        if (view.Generic == null && limit > 0 && widget is Table table && table.MaxRows == 0 && table.TotalRowCount == null && table.Rows.Count > limit) {
            table.MaxRows = limit;
        }
        return widget;
    }
    private static bool IsNumber(object value) => value is int || value is long || value is double || value is float || value is decimal
        || value is short || value is byte || value is uint || value is ulong || value is ushort || value is sbyte;
}
