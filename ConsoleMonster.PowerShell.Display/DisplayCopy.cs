using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Management.Automation;
using System.Reflection;
using System.Threading;

namespace ConsoleMonster.PowerShell.Display;

/// <summary>
/// Another loaded copy of this assembly. In PowerShell 7 each module can bring its own, with its own registrations, and only
/// one of them can own Out-Default. The owner asks the others for their views. A released copy can lack the internal members,
/// so each has a public fallback; no member used here may ask other copies in turn.
/// </summary>
internal sealed class DisplayCopy {
    private const string AssemblyPrefix = "ConsoleMonster.PowerShell.Display,";
    private static readonly object Gate = new object();
    private static readonly Dictionary<Assembly, DisplayCopy?> Known = new Dictionary<Assembly, DisplayCopy?>();
    private static bool _watching;
    private static int _loads;
    private static volatile IReadOnlyList<DisplayCopy>? _others;

    private readonly Func<CommandInfo?, bool> _owns;
    private readonly Func<PSObject, object?> _resolve;
    private readonly Func<PSCmdlet, bool, bool, IDisposable> _begin;
    private readonly Func<object, PSObject?, IEnumerable> _receive;
    private readonly Func<object, IEnumerable> _complete;
    private readonly Func<object, object, bool> _render;
    private readonly Func<object, bool> _rich;
    private readonly Func<object, IReadOnlyList<PSObject>> _objects;
    private readonly Action<string, string?> _mode;
    private readonly Action _reclaim;

    private DisplayCopy(Assembly assembly) {
        Type display = assembly.GetType(typeof(DefaultDisplay).FullName!, true)!;
        Type session = assembly.GetType(typeof(DefaultDisplaySession).FullName!, true)!;
        Type operation = assembly.GetType(typeof(DefaultDisplayOperation).FullName!, true)!;
        Type mode = assembly.GetType(typeof(DefaultDisplayMode).FullName!, true)!;
        _owns = Bind<Func<CommandInfo?, bool>>(display, nameof(DefaultDisplay.IsOwnedBroker), typeof(CommandInfo));
        _resolve = Bind<Func<PSObject, object?>>(display, nameof(DefaultDisplay.Resolve), typeof(PSObject));
        _begin = Bind<Func<PSCmdlet, bool, bool, IDisposable>>(display, nameof(DefaultDisplay.Begin), typeof(PSCmdlet), typeof(bool), typeof(bool));
        ParameterExpression target = Expression.Parameter(typeof(object)), argument = Expression.Parameter(typeof(object)), value = Expression.Parameter(typeof(PSObject));
        Expression owner = Expression.Convert(target, session);
        _receive = Expression.Lambda<Func<object, PSObject?, IEnumerable>>(Expression.Call(owner, Method(session, nameof(DefaultDisplaySession.Receive), typeof(PSObject)), value), target, value).Compile();
        _complete = Expression.Lambda<Func<object, IEnumerable>>(Expression.Call(owner, Method(session, nameof(DefaultDisplaySession.Complete))), target).Compile();
        _render = Expression.Lambda<Func<object, object, bool>>(Expression.Call(owner, Method(session, nameof(DefaultDisplaySession.Render), operation), Expression.Convert(argument, operation)), target, argument).Compile();
        Expression item = Expression.Convert(target, operation);
        _rich = Expression.Lambda<Func<object, bool>>(Expression.Property(item, nameof(DefaultDisplayOperation.IsRich)), target).Compile();
        _objects = Expression.Lambda<Func<object, IReadOnlyList<PSObject>>>(Expression.Property(item, nameof(DefaultDisplayOperation.Objects)), target).Compile();
        MethodInfo setMode = Internal(display, nameof(DefaultDisplay.SetOwnMode)) ?? Method(display, nameof(DefaultDisplay.SetMode), mode, typeof(string));
        _mode = (name, module) => setMode.Invoke(null, new[] { Enum.Parse(mode, name), module });
        if (Internal(display, nameof(DefaultDisplay.Reclaim)) is MethodInfo reclaim) {
            _reclaim = (Action)Delegate.CreateDelegate(typeof(Action), reclaim);
            SharesViews = true;
        } else {
            // A lease that comes and goes makes a copy with other leases install what it lacks.
            Type source = assembly.GetType(typeof(DefaultDisplaySource).FullName!, true)!;
            MethodInfo register = Method(display, nameof(DefaultDisplay.RegisterModule), typeof(string), typeof(Version), typeof(IEnumerable<string>), typeof(int), source);
            _reclaim = () => ((IDisposable)register.Invoke(null, new[] { "ConsoleMonster.PowerShell.Display", new Version(1, 0), Array.Empty<string>(), 1, Enum.ToObject(source, 0) })!).Dispose();
        }
    }

    private static MethodInfo? Internal(Type type, string name) => type.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);

    private static MethodInfo Method(Type type, string name, params Type[] arguments) => type.GetMethod(name, arguments) ?? throw new MissingMethodException(type.FullName, name);

    private static T Bind<T>(Type type, string name, params Type[] arguments) where T : Delegate => (T)Delegate.CreateDelegate(typeof(T), Method(type, name, arguments));

    /// <summary>The other copies with the same contract, in the order they were loaded.</summary>
    internal static IReadOnlyList<DisplayCopy> Others {
        get {
            IReadOnlyList<DisplayCopy>? others = _others;
            if (others != null) { return others; }
            lock (Gate) {
                if (!_watching) {
                    _watching = true;
                    AppDomain.CurrentDomain.AssemblyLoad += (_, loaded) => { if (IsCopy(loaded.LoadedAssembly)) { Interlocked.Increment(ref _loads); _others = null; } };
                }
                int loads = Volatile.Read(ref _loads);
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies().Where(IsCopy)) {
                    if (!Known.ContainsKey(assembly)) { Known.Add(assembly, TryCreate(assembly)); }
                }
                others = Known.Values.Where(copy => copy != null).Select(copy => copy!).ToArray();
                _others = others;
                // A copy that was loaded meanwhile may be missing, so the next call looks again.
                if (Volatile.Read(ref _loads) != loads) { _others = null; }
                return others;
            }
        }
    }

    private static bool IsCopy(Assembly assembly) => !ReferenceEquals(assembly, typeof(DisplayCopy).Assembly)
        && assembly.FullName?.StartsWith(AssemblyPrefix, StringComparison.Ordinal) == true;

    private static DisplayCopy? TryCreate(Assembly assembly) {
        try {
            object? epoch = assembly.GetType(typeof(DefaultDisplay).FullName!, false)?.GetField(nameof(DefaultDisplay.AbiEpoch))?.GetRawConstantValue();
            return epoch is int value && value == DefaultDisplay.AbiEpoch ? new DisplayCopy(assembly) : null;
        } catch (Exception error) when (error is MemberAccessException || error is TypeLoadException || error is ArgumentException || error is InvalidOperationException) {
            // A copy with other members keeps its views to itself.
            return null;
        }
    }

    /// <summary>The copy whose broker the command is, or null.</summary>
    internal static DisplayCopy? OwnerOf(CommandInfo? command) => command is FunctionInfo ? Others.FirstOrDefault(copy => copy._owns(command)) : null;

    /// <summary>Tells whether a copy made this function, by the type that it calls.</summary>
    internal static bool MadeBy(ScriptBlock function) {
        object? type = function.Module?.SessionState.PSVariable.GetValue("cmDisplayType");
        return ((type as PSObject)?.BaseObject ?? type) is Type owner && IsCopy(owner.Assembly);
    }

    /// <summary>Tells whether this copy asks the others for their views, which 3.4 and older do not.</summary>
    internal bool SharesViews { get; }
    /// <summary>Installs the commands of a copy that still has modules, where nothing else has taken their place.</summary>
    internal void Reclaim() => _reclaim();
    internal bool HasView(PSObject value) => _resolve(value) != null;
    internal void SetMode(DefaultDisplayMode mode, string? module) => _mode(mode.ToString(), module);

    /// <summary>One copy's drawing of consecutive objects. What it does not draw goes to the native sink.</summary>
    internal sealed class Session : IDisposable {
        private readonly IDisposable _session;
        private readonly Action<PSObject> _native;
        private readonly Action _endNative;

        internal Session(DisplayCopy copy, PSCmdlet owner, bool topLevel, bool transcript, Action<PSObject> native, Action endNative) {
            Copy = copy; _native = native; _endNative = endNative;
            _session = copy._begin(owner, topLevel, transcript);
        }
        internal DisplayCopy Copy { get; }
        internal void Process(PSObject value) => Draw(Copy._receive(_session, value));
        internal void Complete() => Draw(Copy._complete(_session));
        public void Dispose() => _session.Dispose();

        private void Draw(IEnumerable operations) {
            foreach (object operation in operations) {
                if (Copy._rich(operation)) {
                    _endNative();
                    if (Copy._render(_session, operation)) { continue; }
                }
                foreach (PSObject value in Copy._objects(operation)) { _native(value); }
            }
        }
    }
}

/// <summary>Sends objects with a view in another copy to that copy, and the others to the usual sink.</summary>
internal sealed class SharedDisplaySink : IDefaultDisplayNativeSink {
    private readonly PSCmdlet _owner;
    private readonly bool _topLevel;
    private readonly bool _transcript;
    private readonly Func<IDefaultDisplayNativeSink> _create;
    private readonly Func<PSObject, DisplayCopy?> _find;
    private IDefaultDisplayNativeSink? _native;
    private DisplayCopy.Session? _session;

    internal SharedDisplaySink(PSCmdlet owner, bool topLevel, bool transcript, Func<IDefaultDisplayNativeSink> create, Func<PSObject, DisplayCopy?> find) {
        _owner = owner; _topLevel = topLevel; _transcript = transcript; _create = create; _find = find;
    }
    public void Begin() { }
    public void Process(PSObject value) {
        DisplayCopy? copy = value == null ? null : _find(value);
        if (_session != null && !ReferenceEquals(_session.Copy, copy)) { EndSession(); }
        if (copy == null) { Native(value!); return; }
        _session ??= new DisplayCopy.Session(copy, _owner, _topLevel, _transcript, Native, EndNative);
        _session.Process(value!);
    }
    private void Native(PSObject value) {
        if (_native == null) { _native = _create(); _native.Begin(); }
        _native.Process(value);
    }
    private void EndNative() {
        if (_native == null) { return; }
        _native.End();
        _native.Dispose();
        _native = null;
    }
    private void EndSession() {
        if (_session == null) { return; }
        _session.Complete();
        _session.Dispose();
        _session = null;
    }
    public void End() { EndSession(); EndNative(); }
    public void Dispose() { _session?.Dispose(); _session = null; _native?.Dispose(); _native = null; }
}
