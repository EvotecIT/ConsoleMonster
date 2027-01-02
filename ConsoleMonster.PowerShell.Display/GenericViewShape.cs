using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell.Display;

// The readable members of one product type, resolved once. Fields and compiler-generated auto-properties are read
// through their storage, so the generic view runs no product getter unless the module allows it. Nested values may
// still show through their own ToString() override, and collections are counted and previewed through ICollection.
internal sealed class GenericViewShape {
    private static readonly string[] IdentityNames = { "Name", "DisplayName", "SamAccountName", "ComputerName", "HostName", "DnsHostName", "Title", "Label", "Key", "Id" };

    private GenericViewShape(Type type, List<GenericViewMember> members) {
        Type = type;
        Members = members;
        foreach (string name in IdentityNames) {
            Identity = members.Find(member => string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase));
            if (Identity != null) { break; }
        }
    }

    internal Type Type { get; }
    internal IReadOnlyList<GenericViewMember> Members { get; }
    /// <summary>The member that names a record (Name, DisplayName, Id...), or null.</summary>
    internal GenericViewMember? Identity { get; }

    internal static GenericViewShape For(Type type, bool computed, Func<MemberInfo, DefaultDisplayUnit>? units = null) {
        List<GenericViewMember> members = new List<GenericViewMember>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (PropertyInfo property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public)) {
            if (property.GetIndexParameters().Length != 0 || property.GetGetMethod() == null || !seen.Add(property.Name)) { continue; }
            FieldInfo? backing = property.DeclaringType?.GetField("<" + property.Name + ">k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            if (backing != null && backing.IsDefined(typeof(CompilerGeneratedAttribute), false)) {
                members.Add(new GenericViewMember(property.Name, property.PropertyType, backing.GetValue) { Unit = units?.Invoke(property) ?? DefaultDisplayUnit.None });
            } else if (computed) {
                members.Add(new GenericViewMember(property.Name, property.PropertyType, value => property.GetValue(value, null)) { Unit = units?.Invoke(property) ?? DefaultDisplayUnit.None });
            }
        }
        foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public)) {
            if (seen.Add(field.Name)) { members.Add(new GenericViewMember(field.Name, field.FieldType, field.GetValue) { Unit = units?.Invoke(field) ?? DefaultDisplayUnit.None }); }
        }
        return new GenericViewShape(type, members);
    }

    /// <summary>Reads a member, treating a failing read as missing.</summary>
    internal static object? Read(GenericViewMember member, object item) {
        try { return member.Read(item); }
        catch (Exception error) when (!(error is OutOfMemoryException) && !(error is StackOverflowException)) { return null; }
    }

    /// <summary>Null, blank text, an empty collection, an empty Guid or a None flag: nothing to show.</summary>
    internal static bool IsEmpty(object? value) {
        switch (value) {
            case null: return true;
            case string text: return string.IsNullOrWhiteSpace(text);
            case Guid guid: return guid == Guid.Empty;
            case ICollection collection: return collection.Count == 0;
            case Enum flag: return string.Equals(flag.ToString(), "None", StringComparison.OrdinalIgnoreCase) && flag.Equals(Enum.ToObject(flag.GetType(), 0));
            default: return false;
        }
    }

    /// <summary>
    /// The muted word for a value that stands for "no value": <c>never</c> for DateTime and DateTimeOffset min/max,
    /// TimeSpan min/max, and integer min/max in members named like a day count or logon time (ends in Days, contains
    /// Logon or Login); <c>not reported</c> for other Int32, Int64, UInt32 and UInt64 min/max values. Null otherwise.
    /// </summary>
    internal static string? Sentinel(string member, object? value) {
        switch (value) {
            case DateTime date: return date == DateTime.MinValue || date == DateTime.MaxValue ? "never" : null;
            case DateTimeOffset offset: return offset == DateTimeOffset.MinValue || offset == DateTimeOffset.MaxValue ? "never" : null;
            case TimeSpan span: return span == TimeSpan.MaxValue || span == TimeSpan.MinValue ? "never" : null;
            case int number when number == int.MaxValue || number == int.MinValue: return IntegerSentinel(member);
            case long number when number == long.MaxValue || number == long.MinValue: return IntegerSentinel(member);
            case uint number when number == uint.MaxValue: return IntegerSentinel(member);
            case ulong number when number == ulong.MaxValue: return IntegerSentinel(member);
            default: return null;
        }
    }

    private static string IntegerSentinel(string member) =>
        member.EndsWith("Days", StringComparison.OrdinalIgnoreCase) || member.IndexOf("Logon", StringComparison.OrdinalIgnoreCase) >= 0
            || member.IndexOf("Login", StringComparison.OrdinalIgnoreCase) >= 0 ? "never" : "not reported";

    /// <summary>A muted cell for a sentinel word.</summary>
    internal static TableCell Muted(string word) => new TableCell("[muted]" + Markup.Escape(word) + "[/]");

    /// <summary>
    /// The cell for one value: scalars stay raw for the column presenter; sentinels become a muted word; nested objects
    /// show their best display member; collections show their count and first items.
    /// </summary>
    internal static object? Cell(string member, object? value, CultureInfo culture) {
        if (value == null) { return null; }
        string? sentinel = Sentinel(member, value);
        if (sentinel != null) { return Muted(sentinel); }
        if (DisplayData.IsScalar(value)) { return value; }
        if (value is byte[] bytes) { return Hex(bytes); }
        if (value is IDictionary dictionary) { return Count(dictionary.Count, "entry", "entries", culture); }
        if (value is ICollection collection) { return Collection(collection, culture); }
        if (value is IEnumerable) { return new TableCell("[muted]sequence[/]"); }
        return Nested(value, culture);
    }

    // Raw bytes (thumbprints, hashes, SIDs) read best as hex; long blobs show their start and size.
    private static object Hex(byte[] bytes) {
        const int shown = 32;
        System.Text.StringBuilder text = new System.Text.StringBuilder(Math.Min(bytes.Length, shown) * 2);
        for (int index = 0; index < bytes.Length && index < shown; index++) { text.Append(bytes[index].ToString("X2", CultureInfo.InvariantCulture)); }
        return bytes.Length <= shown ? (object)text.ToString()
            : TableCell.WithPlaceholders(Markup.Escape(text.ToString()) + " [muted]" + Values.Placeholders.Ellipsis + " " + bytes.Length.ToString("N0", CultureInfo.InvariantCulture) + " bytes[/]");
    }

    private static TableCell Count(int count, string one, string many, CultureInfo culture) =>
        new TableCell("[muted]" + count.ToString("N0", culture) + " " + (count == 1 ? one : many) + "[/]");

    // "alpha, beta, gamma … +9": the first three items and how many follow.
    private static object Collection(ICollection collection, CultureInfo culture) {
        List<string> parts = new List<string>(3);
        IEnumerator items = collection.GetEnumerator();
        try {
            while (parts.Count < 3 && items.MoveNext()) {
                object? item = items.Current;
                parts.Add(item == null ? string.Empty : DisplayData.IsScalar(item) ? Convert.ToString(item, culture) ?? string.Empty : NestedText(item, culture) ?? item.GetType().Name);
            }
        } finally { (items as IDisposable)?.Dispose(); }
        string text = Markup.Escape(string.Join(", ", parts));
        int rest = collection.Count - parts.Count;
        return rest <= 0 ? (object)new TableCell(text) : TableCell.WithPlaceholders(text + " [muted]" + Values.Placeholders.Ellipsis + " +" + rest.ToString("N0", culture) + "[/]");
    }

    private static object Nested(object value, CultureInfo culture) {
        string? text = NestedText(value, culture);
        return text != null ? (object)text : new TableCell("[muted]" + Markup.Escape(value.GetType().Name) + "[/]");
    }

    /// <summary>A nested object's best display text: its Name-like member, then its own ToString, or null.</summary>
    internal static string? NestedText(object value, CultureInfo culture) {
        GenericViewShape shape = Cache.For(value.GetType());
        if (shape.Identity != null && Read(shape.Identity, value) is object identity && DisplayData.IsScalar(identity)) {
            return Convert.ToString(identity, culture);
        }
        MethodInfo? method = value.GetType().GetMethod("ToString", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
        if (method != null && method.DeclaringType != typeof(object) && method.DeclaringType != typeof(ValueType)) {
            try { return value.ToString(); }
            catch (Exception error) when (!(error is OutOfMemoryException) && !(error is StackOverflowException)) { return null; }
        }
        return null;
    }

    // Nested values only need storage-backed members to find a display name.
    private static class Cache {
        private static readonly ConditionalWeakTable<Type, GenericViewShape> Shapes = new ConditionalWeakTable<Type, GenericViewShape>();
        internal static GenericViewShape For(Type type) => Shapes.GetValue(type, key => GenericViewShape.For(key, computed: false));
    }
}

/// <summary>One readable member of a product type.</summary>
internal sealed class GenericViewMember {
    internal GenericViewMember(string name, Type type, Func<object, object?> read) { Name = name; Type = type; Read = read; }
    internal string Name { get; }
    internal Type Type { get; }
    internal Func<object, object?> Read { get; }
    /// <summary>What a numeric value measures, declared by the module or the type.</summary>
    internal DefaultDisplayUnit Unit { get; set; }

    /// <summary>The value in the form its presenter expects: a byte count for sizes, a TimeSpan for durations.</summary>
    internal object? Convert(object? value) {
        // A "no value" sentinel keeps its own meaning (never, not reported) whatever the unit.
        if (value == null || Unit == DefaultDisplayUnit.None || GenericViewShape.Sentinel(Name, value) != null || value is Enum || !(value is IConvertible) || value is string || value is bool || value is char || value is DateTime) { return value; }
        double number;
        try { number = System.Convert.ToDouble(value, CultureInfo.InvariantCulture); } catch (Exception) { return value; }
        switch (Unit) {
            case DefaultDisplayUnit.Bytes: return (long)number;
            case DefaultDisplayUnit.Kilobytes: return (long)(number * 1024);
            case DefaultDisplayUnit.Megabytes: return (long)(number * 1024 * 1024);
            case DefaultDisplayUnit.Milliseconds: return TimeSpan.FromMilliseconds(number);
            case DefaultDisplayUnit.Seconds: return TimeSpan.FromSeconds(number);
            default: return value;
        }
    }
}
