using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Management.Automation;
using System.Runtime.CompilerServices;
using ConsoleMonster.Layout;

namespace ConsoleMonster.PowerShell.Display;

/// <summary>
/// A module's generic default view: every type in its namespaces that has no view of its own renders as compact cards
/// (a few records) or a table of the most informative columns (many records), instead of PowerShell's native lists.
/// Create it with <see cref="ModuleLease.RegisterGenericView"/>. It follows the same host rules as other default views,
/// ranks below every exact, family and user view, and leaves types with PowerShell format data to that format data.
/// </summary>
public sealed class DefaultDisplayGenericView {
    private readonly ConditionalWeakTable<Type, Holder> _types = new ConditionalWeakTable<Type, Holder>();
    private readonly List<string> _namespaces;

    internal DefaultDisplayGenericView(ModuleLease lease, string viewId, Version version, IEnumerable<string> namespaces) {
        Lease = lease; ViewId = viewId; Version = version;
        _namespaces = namespaces.Select(name => name.Trim()).Distinct(StringComparer.Ordinal).ToList();
        if (_namespaces.Count == 0) { throw new ArgumentException("List at least one namespace.", nameof(namespaces)); }
        foreach (string name in _namespaces) { Validate(name, lease.Source); }
        Namespaces = new ReadOnlyCollection<string>(_namespaces);
    }

    internal ModuleLease Lease { get; }
    /// <summary>Stable identity shared across compatible module imports.</summary>
    public string ViewId { get; }
    /// <summary>Compatible view implementation version.</summary>
    public Version Version { get; }
    /// <summary>The namespaces whose types the view covers, including nested namespaces.</summary>
    public IReadOnlyList<string> Namespaces { get; }
    /// <summary>
    /// Optional filter: return false for a type that should keep native formatting. Called once per type. Configure
    /// before output starts.
    /// </summary>
    public Func<Type, bool>? Filter { get; set; }
    /// <summary>
    /// Whether properties with their own getter code are read too (default false). The view reads fields and
    /// auto-properties through their storage, so it runs no product getters; enable this only when every computed
    /// property of the covered types is cheap and has no side effects (no directory or network lookups). Nested values
    /// without a name member still show through their own <c>ToString()</c> override, and collections are read through
    /// <see cref="System.Collections.ICollection"/>. Configure before output starts.
    /// </summary>
    public bool ReadComputedProperties { get; set; }
    /// <summary>
    /// Whether types that already have PowerShell format data (a <c>.format.ps1xml</c> view) use the generic view anyway
    /// (default false: their format data keeps them). Format data is looked up again for each command's output.
    /// </summary>
    public bool OverrideFormatData { get; set; }
    /// <summary>Most records shown before a "+N more" line; null for the defaults (50 table rows, 10 cards), 0 for every record. Configure before output starts.</summary>
    public int? RowLimit { get; set; }
    /// <summary>
    /// Member names that rank records worst first when the row limit applies (Critical, Error and Fail before Warning
    /// before the rest). The first listed member a type has is used; types without one keep their arrival order. Configure
    /// before output starts: each type keeps the settings in effect when it is first seen.
    /// </summary>
    public IList<string> SeverityMembers { get; } = new List<string>();
    /// <summary>
    /// What numeric members measure, by member name: an exact name (<c>MemoryUsage</c>) or a pattern with <c>*</c> at its
    /// start or end (<c>*Bytes</c>, <c>Size*</c>), matched without regard to case. An exact name wins over a pattern. A
    /// <see cref="DefaultDisplayUnitAttribute"/> on the member wins over both. Members without a unit stay plain numbers:
    /// the view never guesses a size from a name. Configure before output starts.
    /// </summary>
    public IDictionary<string, DefaultDisplayUnit> Units { get; } = new Dictionary<string, DefaultDisplayUnit>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether this view covers a type: a class or struct in its namespaces that is not a collection, enum, delegate, exception or widget.</summary>
    public bool Covers(Type type) {
        if (type == null) { throw new ArgumentNullException(nameof(type)); }
        return Registration(type, formatData: null) != null;
    }

    internal DefaultDisplayRegistration? Registration(Type type, Func<string, bool>? formatData) {
        Holder holder = _types.GetValue(type, key => new Holder(Create(key)));
        if (holder.Registration == null) { return null; }
        if (!OverrideFormatData && formatData != null && formatData(type.FullName!)) { return null; }
        return holder.Registration;
    }

    private DefaultDisplayRegistration? Create(Type type) {
        string? name = type.FullName;
        if (name == null || !InNamespaces(name) || !Eligible(type)) { return null; }
        Func<Type, bool>? filter = Filter;
        if (filter != null && !filter(type)) { return null; }
        GenericViewShape shape = GenericViewShape.For(type, ReadComputedProperties, UnitOf);
        if (shape.Members.Count == 0) { return null; }
        // The member's own spelling: severity reads are exact.
        string? severity = SeverityMembers.Select(member => shape.Members.FirstOrDefault(item => string.Equals(item.Name, member, StringComparison.OrdinalIgnoreCase))?.Name)
            .FirstOrDefault(member => member != null);
        int? rowLimit = RowLimit;
        DefaultDisplayRegistration registration = new DefaultDisplayRegistration(Lease, name, ViewId, Version, DefaultDisplayBatch.Collect, null,
            (objects, context) => GenericRecordView.Build(objects, context, shape, rowLimit), new DefaultDisplayBudget(), null, type) {
            RowLimit = rowLimit, SeverityMember = severity, Generic = this
        };
        return registration;
    }

    private DefaultDisplayUnit UnitOf(System.Reflection.MemberInfo member) {
        // Attribute data only: constructing a product's unrelated attributes could run (and fail in) their code.
        try {
            foreach (System.Reflection.CustomAttributeData data in member.GetCustomAttributesData()) {
                if (data.ConstructorArguments.Count == 0) { continue; }
                object? argument = data.ConstructorArguments[0].Value;
                if (data.AttributeType.FullName == typeof(DefaultDisplayUnitAttribute).FullName && argument is int value && Enum.IsDefined(typeof(DefaultDisplayUnit), value)) {
                    return (DefaultDisplayUnit)value;
                }
                // A product's own DisplayUnitAttribute("Bytes") works without a reference to this assembly.
                if (data.AttributeType.Name == "DisplayUnitAttribute" && argument is string text && Enum.TryParse(text, true, out DefaultDisplayUnit named) && Enum.IsDefined(typeof(DefaultDisplayUnit), named)) {
                    return named;
                }
            }
        } catch (Exception error) when (!(error is OutOfMemoryException)) { }
        if (Units.TryGetValue(member.Name, out DefaultDisplayUnit exact)) { return exact; }
        foreach (KeyValuePair<string, DefaultDisplayUnit> pattern in Units) {
            string key = pattern.Key;
            bool start = key.StartsWith("*", StringComparison.Ordinal), end = key.EndsWith("*", StringComparison.Ordinal);
            string core = key.Trim('*');
            if (core.Length == 0 || !(start || end)) { continue; }
            bool match = start && end ? member.Name.IndexOf(core, StringComparison.OrdinalIgnoreCase) >= 0
                : start ? member.Name.EndsWith(core, StringComparison.OrdinalIgnoreCase) : member.Name.StartsWith(core, StringComparison.OrdinalIgnoreCase);
            if (match) { return pattern.Value; }
        }
        return DefaultDisplayUnit.None;
    }

    private bool InNamespaces(string typeName) {
        foreach (string name in _namespaces) {
            if (typeName.Length > name.Length && typeName.StartsWith(name, StringComparison.Ordinal) && typeName[name.Length] == '.') { return true; }
        }
        return false;
    }

    private static bool Eligible(Type type) =>
        !type.IsPrimitive && !type.IsEnum && !type.IsArray && !type.IsPointer && !type.IsGenericTypeDefinition && !type.IsAbstract
        && type.Name.IndexOf('<') < 0 && !typeof(IEnumerable).IsAssignableFrom(type) && !typeof(Delegate).IsAssignableFrom(type)
        && !typeof(Exception).IsAssignableFrom(type) && !typeof(IWidget).IsAssignableFrom(type) && !typeof(PSObject).IsAssignableFrom(type);

    private static void Validate(string name, DefaultDisplaySource source) {
        bool valid = name.Length > 0 && !name.StartsWith(".", StringComparison.Ordinal) && !name.EndsWith(".", StringComparison.Ordinal)
            && name.IndexOf("..", StringComparison.Ordinal) < 0 && name.All(character => char.IsLetterOrDigit(character) || character == '_' || character == '.');
        bool system = Under(name, "System") || Under(name, "Microsoft") || Under(name, "Deserialized")
            || (source == DefaultDisplaySource.Product && Under(name, "ConsoleMonster"));
        if (!valid || system) {
            throw new ArgumentException("A generic view needs the module's own namespaces, written without wildcards; system, Microsoft and deserialized namespaces are not allowed.", nameof(name));
        }
    }

    private static bool Under(string name, string root) => string.Equals(name, root, StringComparison.OrdinalIgnoreCase) || name.StartsWith(root + ".", StringComparison.OrdinalIgnoreCase);

    private sealed class Holder {
        internal Holder(DefaultDisplayRegistration? registration) { Registration = registration; }
        internal DefaultDisplayRegistration? Registration { get; }
    }
}
