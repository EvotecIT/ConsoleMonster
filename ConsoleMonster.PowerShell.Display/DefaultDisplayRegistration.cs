using System;
using System.Collections.Generic;
using ConsoleMonster.Layout;

namespace ConsoleMonster.PowerShell.Display;

/// <summary>Exact-type view registration, optionally covering derived types, with immutable identity and an optional streaming summary.</summary>
public sealed class DefaultDisplayRegistration {
    internal DefaultDisplayRegistration(ModuleLease lease, string typeName, string viewId, Version version,
        DefaultDisplayBatch batch, IEnumerable<string>? scopeKey,
        Func<IReadOnlyList<object>, DefaultDisplayContext, IWidget> builder, DefaultDisplayBudget budget, Func<object, string>? scopeSelector, Type? runtimeType) {
        Lease = lease;
        TypeName = typeName;
        ViewId = viewId;
        Version = version;
        Batch = batch;
        ScopeKey = new List<string>(scopeKey ?? Array.Empty<string>()).AsReadOnly();
        Builder = builder;
        Budget = budget;
        ScopeSelector = scopeSelector;
        RuntimeType = runtimeType;
    }
    internal ModuleLease Lease { get; }
    internal Func<IReadOnlyList<object>, DefaultDisplayContext, IWidget> Builder { get; }
    /// <summary>Exact CLR name owned by the registering module.</summary>
    public string TypeName { get; }
    /// <summary>Optional exact CLR type identity for a compiled builder. Null permits data-only name matching across assembly contexts.</summary>
    public Type? RuntimeType { get; }
    /// <summary>Stable identity shared across compatible module imports.</summary>
    public string ViewId { get; }
    /// <summary>Compatible view implementation version.</summary>
    public Version Version { get; }
    /// <summary>Batch delivery policy.</summary>
    public DefaultDisplayBatch Batch { get; }
    /// <summary>Data property names separating consecutive batches.</summary>
    public IReadOnlyList<string> ScopeKey { get; }
    /// <summary>Optional pure selector for external immutable run context. It never changes the input object.</summary>
    public Func<object, string>? ScopeSelector { get; }
    /// <summary>Per-view collection and layout limits.</summary>
    public DefaultDisplayBudget Budget { get; }
    /// <summary>
    /// Also renders objects whose runtime type derives from <see cref="RuntimeType"/>, so a family of result types (for example
    /// one subclass per finding kind) shares one view and one batch. Requires <see cref="RuntimeType"/>. A registration for the
    /// exact derived type still takes precedence. Configure before output starts.
    /// </summary>
    public bool IncludeDerivedTypes {
        get => _includeDerivedTypes;
        set {
            if (value && RuntimeType == null) { throw new InvalidOperationException("A view for derived types needs its exact RuntimeType."); }
            _includeDerivedTypes = value;
        }
    }
    private bool _includeDerivedTypes;
    /// <summary>Optional product aggregate for streamed groups; null prints the group row count.</summary>
    public DefaultDisplayStreaming? Streaming { get; set; }
    /// <summary>Optional Stream-only presentation for a scope that closes with one original record. Configure before the scope starts.</summary>
    public Func<object, DefaultDisplayContext, IWidget>? SingleRecordBuilder { get; set; }
    /// <summary>Optional presentation for a Stream sample that closes as a collected scope.</summary>
    public Func<IReadOnlyList<object>, DefaultDisplayContext, IWidget>? CollectedBuilder { get; set; }
    /// <summary>Optional header for an open Stream; its verdict must remain unknown until completion.</summary>
    public Func<object, DefaultDisplayContext, IWidget>? StreamingHeaderBuilder { get; set; }
    /// <summary>
    /// Most records a collected (<see cref="DefaultDisplayBatch.Collect"/>) view shows before a "+N more" line. Null uses the
    /// defaults: a builder that returns a <see cref="Widgets.Table"/> shows 50 rows, and a generic view shows 50 table rows or
    /// 10 cards. Zero shows every record. Builders that return other widgets receive every record and keep their own
    /// limits. <c>$ConsoleViewLengthPreference = 'Full'</c> shows every record for the session.
    /// </summary>
    public int? RowLimit {
        get => _rowLimit;
        set {
            if (value < 0) { throw new ArgumentOutOfRangeException(nameof(value), "A row limit cannot be negative."); }
            _rowLimit = value;
        }
    }
    private int? _rowLimit;
    /// <summary>
    /// Optional member whose value ranks a collected view's records worst first: Critical, Error and Fail before Warning
    /// before the rest (numbers rank higher as worse). Records keep their arrival order otherwise.
    /// </summary>
    public string? SeverityMember { get; set; }
    /// <summary>
    /// Optional approximate size of one record in bytes, for types whose objects hold large graphs. Without it, every record
    /// is measured through its fields, and one with more than about 8,000 of them stays native. The function runs for every
    /// record, so it must be cheap and must not load data. The byte budget applies to the stated size; a negative size or an
    /// exception keeps the record native. Requires feature level 6. Configure before output starts.
    /// </summary>
    public Func<object, long>? RecordSize { get; set; }
    /// <summary>The module's generic view this registration was made for, or null for an explicit registration.</summary>
    public DefaultDisplayGenericView? Generic { get; internal set; }
    /// <summary>Builds without host I/O, for explicit preview and presentation qualification.</summary>
    public IWidget Build(IReadOnlyList<object> objects, DefaultDisplayContext context) => Builder(objects, context);
}

/// <summary>Bounded collection and declarative layout limits.</summary>
public sealed class DefaultDisplayBudget {
    /// <summary>Creates positive limits; collection limits cannot exceed the broker ceilings (50,000 records, 16 MB).</summary>
    public DefaultDisplayBudget(int records = 2000, long bytes = 16 * 1024 * 1024, int nodes = 400, int depth = 3, int children = 25) {
        if (records < 1 || records > MaximumRecords || bytes < 1 || bytes > 16 * 1024 * 1024 || nodes < 1 || nodes > 400 || depth < 0 || depth > 64 || children < 1 || children > 25) {
            throw new ArgumentOutOfRangeException(nameof(records), "View budgets must be positive and within the broker ceilings.");
        }
        Records = records; Bytes = bytes; Nodes = nodes; Depth = depth; Children = children;
    }
    /// <summary>The broker's record ceiling. Summary frames over large estates declare budgets up to it; the byte ceiling still bounds memory.</summary>
    public const int MaximumRecords = 50000;
    /// <summary>Maximum held records.</summary>
    public int Records { get; }
    /// <summary>Maximum estimated held bytes.</summary>
    public long Bytes { get; }
    /// <summary>Maximum rendered tree nodes.</summary>
    public int Nodes { get; }
    /// <summary>Maximum tree depth.</summary>
    public int Depth { get; }
    /// <summary>Maximum children per tree node.</summary>
    public int Children { get; }
}
