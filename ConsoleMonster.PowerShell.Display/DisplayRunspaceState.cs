using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using ConsoleMonster.Layout;

namespace ConsoleMonster.PowerShell.Display;

internal sealed class DisplayRunspaceState {
    private readonly Runspace _owner;
    private readonly List<ModuleLease> _leases = new List<ModuleLease>();
    private readonly List<DefaultDisplayRegistration> _views = new List<DefaultDisplayRegistration>();
    private readonly List<DefaultDisplayGenericView> _generic = new List<DefaultDisplayGenericView>();
    private bool _submission;
    private readonly Dictionary<string, bool> _formatData = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Whether the last replayed submission ended with a rich view, so the next one starts after a blank line.</summary>
    internal bool ReplayEndedRich { get; set; }
    private readonly Dictionary<ModuleLease, Dictionary<string, Func<IReadOnlyList<object>, DefaultDisplayContext, IWidget>>> _builders = new Dictionary<ModuleLease, Dictionary<string, Func<IReadOnlyList<object>, DefaultDisplayContext, IWidget>>>();
    private readonly Dictionary<string, DefaultDisplayMode> _modes = new Dictionary<string, DefaultDisplayMode>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _diagnostics = new HashSet<string>(StringComparer.Ordinal);
    private DefaultDisplayMode? _allMode;
    private ScriptBlock? _installed;
    private ScriptBlock? _modeFunction;
    // The commands of another copy that this one took the place of.
    private ScriptBlock? _replaced;
    private ScriptBlock? _replacedMode;

    internal DisplayRunspaceState(Runspace owner) {
        _owner = owner;
        owner.StateChanged += OwnerStateChanged;
    }
    private void OwnerStateChanged(object? sender, RunspaceStateEventArgs args) {
        if (args.RunspaceStateInfo.State != RunspaceState.Closed && args.RunspaceStateInfo.State != RunspaceState.Broken) { return; }
        _views.Clear(); _generic.Clear(); _leases.Clear(); _builders.Clear(); _installed = null; _replaced = null; _replacedMode = null;
        _owner.StateChanged -= OwnerStateChanged;
    }
    internal bool IsInstalled {
        get {
            if (_installed == null || Runspace.DefaultRunspace != _owner) { return false; }
            using (System.Management.Automation.PowerShell ps = System.Management.Automation.PowerShell.Create(RunspaceMode.CurrentRunspace)) {
                var output = ps.AddScript("$c = $ExecutionContext.InvokeCommand.GetCommand('Out-Default', [System.Management.Automation.CommandTypes]::All); if ($c -is [System.Management.Automation.FunctionInfo]) { $c.ScriptBlock }", true).Invoke();
                return !ps.HadErrors && output.Count == 1 && ReferenceEquals(output[0].BaseObject, _installed);
            }
        }
    }
    internal bool OwnsBroker(CommandInfo? command) => _installed != null && command is FunctionInfo function
        && string.Equals(function.Name, "Out-Default", StringComparison.OrdinalIgnoreCase)
        && ReferenceEquals(function.ScriptBlock, _installed);
    internal void Acquire(ModuleLease lease) {
        _leases.Add(lease);
        _formatData.Clear();
        if (_modeFunction == null) { InstallMode(null); }
        if (!lease.IsCompatible && Diagnostic("feature:" + lease.ModuleName)) {
            using (System.Management.Automation.PowerShell ps = System.Management.Automation.PowerShell.Create(RunspaceMode.CurrentRunspace)) {
                ps.AddCommand("Microsoft.PowerShell.Utility\\Write-Verbose").AddParameter("Message", "ConsoleMonster default views for '" + lease.ModuleName + "' require a newer display feature level. Update ConsoleMonster and start a new session; native views remain available.").Invoke();
            }
        }
        if (!lease.IsCompatible) { return; }
        Install(null);
    }
    private void InstallMode(ScriptBlock? replaced) {
        // Bind only the actual Type in a private module. GetNewClosure also captures the invoking
        // pipeline's preference variables, which would freeze verbose/error behavior at registration.
        using (Stream resource = typeof(DefaultDisplay).Assembly.GetManifestResourceStream("ConsoleMonster.PowerShell.Display.DisplayMode.ps1")!)
        using (StreamReader reader = new StreamReader(resource))
        using (System.Management.Automation.PowerShell ps = System.Management.Automation.PowerShell.Create(RunspaceMode.CurrentRunspace)) {
            var result = ps.AddScript("param($body, $cmDisplayType, $replaced) $c = $ExecutionContext.InvokeCommand.GetCommand('Set-ConsoleDefaultDisplay', [System.Management.Automation.CommandTypes]::All); if (-not $c -or ($null -ne $replaced -and [object]::ReferenceEquals($c.ScriptBlock, $replaced))) { Microsoft.PowerShell.Management\\Set-Item -LiteralPath function:global:Set-ConsoleDefaultDisplay -Value ((Microsoft.PowerShell.Core\\New-Module -ScriptBlock {param($cmDisplayType)} -ArgumentList $cmDisplayType).NewBoundScriptBlock([scriptblock]::Create($body))); ($ExecutionContext.InvokeCommand.GetCommand('Set-ConsoleDefaultDisplay', [System.Management.Automation.CommandTypes]::Function)).ScriptBlock }", true).AddArgument(reader.ReadToEnd()).AddArgument(typeof(DefaultDisplay)).AddArgument(replaced).Invoke();
            if (!ps.HadErrors && result.Count == 1) { _modeFunction = result[0].BaseObject as ScriptBlock; }
        }
    }
    /// <summary>
    /// Replaces the broker of another copy of this assembly, which knows only the views of the module that brought it. That
    /// module's views still show through <see cref="SharedDisplaySink"/>, and its broker returns when this one is removed.
    /// </summary>
    internal void TakeOver() {
        if (_installed != null || !(OutDefault() is FunctionInfo current) || DisplayCopy.OwnerOf(current) == null) { return; }
        ScriptBlock replaced = current.ScriptBlock;
        Install(replaced);
        if (_installed == null) { return; }
        _replaced = replaced;
        // Set-ConsoleDefaultDisplay goes with it: the one of a released copy changes only that copy's modules.
        if (_modeFunction == null && (Command("Set-ConsoleDefaultDisplay") as FunctionInfo)?.ScriptBlock is ScriptBlock mode && DisplayCopy.MadeBy(mode)) {
            InstallMode(mode);
            _replacedMode = mode;
        }
    }
    /// <summary>Installs again what this copy lacks when another copy has gone, for the modules that are still loaded.</summary>
    internal void Reclaim() {
        if (!_leases.Any(lease => lease.IsCompatible)) { return; }
        if (Command("Set-ConsoleDefaultDisplay") == null) { _modeFunction = null; InstallMode(null); }
        CommandInfo? current = OutDefault();
        if (current is CmdletInfo) { _installed = null; Install(null); }
        else if (DisplayCopy.OwnerOf(current)?.SharesViews == false) { TakeOver(); }
    }
    private static CommandInfo? OutDefault() => Command("Out-Default");
    private static CommandInfo? Command(string name) {
        using (System.Management.Automation.PowerShell ps = System.Management.Automation.PowerShell.Create(RunspaceMode.CurrentRunspace)) {
            var output = ps.AddScript("param($name) $ExecutionContext.InvokeCommand.GetCommand($name, [System.Management.Automation.CommandTypes]::All)", true).AddArgument(name).Invoke();
            return output.Count == 1 ? output[0]?.BaseObject as CommandInfo : null;
        }
    }
    private void Install(ScriptBlock? replaced) {
        if (Environment.GetEnvironmentVariable("CONSOLEMONSTER_DEFAULT_VIEWS") == "0" || _installed != null) { return; }
        using (Stream resource = typeof(DefaultDisplay).Assembly.GetManifestResourceStream("ConsoleMonster.PowerShell.Display.OutDefault.ps1")
            ?? throw new InvalidOperationException("The native broker resource is missing."))
        using (StreamReader reader = new StreamReader(resource))
        using (System.Management.Automation.PowerShell ps = System.Management.Automation.PowerShell.Create(RunspaceMode.CurrentRunspace)) {
            var result = ps.AddScript("param($body, $cmDisplayType, $replaced) $c = $ExecutionContext.InvokeCommand.GetCommand('Out-Default', [System.Management.Automation.CommandTypes]::All); if (($c -is [System.Management.Automation.CmdletInfo] -and $c.ModuleName -eq 'Microsoft.PowerShell.Core') -or ($null -ne $replaced -and $c -is [System.Management.Automation.FunctionInfo] -and [object]::ReferenceEquals($c.ScriptBlock, $replaced))) { $body = (Microsoft.PowerShell.Core\\New-Module -ScriptBlock {param($cmDisplayType)} -ArgumentList $cmDisplayType).NewBoundScriptBlock([scriptblock]::Create($body)); Microsoft.PowerShell.Management\\Set-Item -LiteralPath function:global:Out-Default -Value $body; ($ExecutionContext.InvokeCommand.GetCommand('Out-Default', [System.Management.Automation.CommandTypes]::Function)).ScriptBlock }", true)
                .AddArgument(reader.ReadToEnd()).AddArgument(typeof(DefaultDisplay)).AddArgument(replaced).Invoke();
            if (!ps.HadErrors && result.Count == 1) { _installed = result[0].BaseObject as ScriptBlock; }
        }
    }
    internal void Release(ModuleLease lease) {
        _views.RemoveAll(item => ReferenceEquals(item.Lease, lease));
        _generic.RemoveAll(item => ReferenceEquals(item.Lease, lease));
        _formatData.Clear();
        _builders.Remove(lease);
        _leases.Remove(lease);
        if (Runspace.DefaultRunspace != _owner) { return; } // Never execute another runspace's cleanup in this one.
        bool modeLeft = _leases.Count == 0 && _modeFunction != null, brokerLeft = _installed != null && !_leases.Any(item => item.IsCompatible);
        if (modeLeft) { RemoveOwnedFunction("Set-ConsoleDefaultDisplay", _modeFunction!); _modeFunction = null; }
        if (brokerLeft) { RemoveOwnedFunction("Out-Default", _installed!); _installed = null; }
        if (modeLeft || brokerLeft) { GiveBack(); }
    }
    // The commands go to the copies whose modules are still loaded: first to the one that this one replaced, then to any other.
    private void GiveBack() {
        ScriptBlock? broker = _replaced, mode = _replacedMode;
        _replaced = null; _replacedMode = null;
        if (DisplayCopy.Others.Count == 0) { return; }
        if (broker != null && OutDefault() is CmdletInfo) {
            SetFunction("Out-Default", broker);
            if (DisplayCopy.OwnerOf(OutDefault()) == null) {
                RemoveOwnedFunction("Out-Default", broker);
            } else if (mode != null && Command("Set-ConsoleDefaultDisplay") == null) {
                // A copy that owns its broker has modules, so its other command is valid too.
                SetFunction("Set-ConsoleDefaultDisplay", mode);
            }
        }
        foreach (DisplayCopy copy in DisplayCopy.Others.OrderByDescending(copy => copy.SharesViews)) { copy.Reclaim(); }
    }
    private static void SetFunction(string name, ScriptBlock body) {
        using (System.Management.Automation.PowerShell ps = System.Management.Automation.PowerShell.Create(RunspaceMode.CurrentRunspace)) {
            ps.AddScript("param($name, $body) Microsoft.PowerShell.Management\\Set-Item -LiteralPath \"function:global:$name\" -Value $body", true).AddArgument(name).AddArgument(body).Invoke();
        }
    }
    private static void RemoveOwnedFunction(string name, ScriptBlock owned) {
        // Content binding understands global scopes; Get-Item does not. Invoke in the defining
        // module's root so removing our global slot cannot remove a caller's local shadow.
        owned.Module?.Invoke(ScriptBlock.Create("param($name, $owned) $current = $ExecutionContext.SessionState.PSVariable.GetValue('function:global:' + $name); if ([object]::ReferenceEquals($current, $owned)) { Microsoft.PowerShell.Management\\Remove-Item -LiteralPath ('Function:' + $name) -Force }"), name, owned);
    }
    internal void Add(DefaultDisplayRegistration registration) {
        // Retain equal/lower implementations as lease backups. They never replace an earlier equal/higher view.
        _views.Add(registration);
    }
    internal void AddGeneric(DefaultDisplayGenericView view) => _generic.Add(view);
    internal IDisposable MarkSubmission() {
        if (_installed == null || Runspace.DefaultRunspace != _owner) { return new Submission(this, false); }
        _submission = true;
        return new Submission(this, true);
    }
    /// <summary>Takes a pending host-submission mark; the first broker that starts after the mark owns it.</summary>
    internal bool ClaimSubmission() {
        bool claimed = _submission;
        _submission = false;
        return claimed;
    }
    private sealed class Submission : IDisposable {
        private DisplayRunspaceState? _state;
        internal Submission(DisplayRunspaceState state, bool marked) { _state = marked ? state : null; }
        public void Dispose() { if (_state != null) { _state._submission = false; _state = null; } }
    }
    internal void Remove(ModuleLease lease, string typeName) => _views.RemoveAll(view => ReferenceEquals(view.Lease, lease) && view.TypeName == typeName);
    internal void AddBuilder(ModuleLease lease, string name, Func<IReadOnlyList<object>, DefaultDisplayContext, IWidget> builder) {
        if (!_builders.TryGetValue(lease, out var builders)) { builders = new Dictionary<string, Func<IReadOnlyList<object>, DefaultDisplayContext, IWidget>>(StringComparer.Ordinal); _builders.Add(lease, builders); }
        builders[name] = builder;
    }
    internal Func<IReadOnlyList<object>, DefaultDisplayContext, IWidget> Builder(ModuleLease lease, string name) {
        if (_builders.TryGetValue(lease, out var builders) && builders.TryGetValue(name, out var builder)) { return builder; }
        throw new ArgumentException("The module has not registered builder '" + name + "'.");
    }
    internal DefaultDisplayRegistration? Find(PSObject value) {
        foreach (string name in value.TypeNames) {
            if (name.StartsWith("Deserialized.", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Microsoft.PowerShell.Commands.Internal.Format.", StringComparison.Ordinal)) { return null; }
        }
        object target = value.BaseObject;
        if (target is System.Collections.IDictionary) { return null; }
        Type? runtimeType = target?.GetType();
        string? typeName = runtimeType?.FullName;
        if (typeName == null) { return null; }
        DefaultDisplayRegistration? best = Best(typeName, runtimeType!, derived: false);
        // Then the nearest base type whose view covers derived types, so subclasses share one registration and one batch.
        // Skipped entirely while no registration could match a base type.
        bool walk = best == null && _views.Exists(view => view.IncludeDerivedTypes || IsUserNameView(view));
        for (Type? baseType = runtimeType!.BaseType; walk && best == null && baseType != null && baseType != typeof(object); baseType = baseType.BaseType) {
            if (baseType.FullName != null) { best = Best(baseType.FullName, baseType, derived: true); }
        }
        // Last, a module's generic view for a type in its namespaces that has no view of its own.
        if (best == null && _generic.Count > 0 && Generic(runtimeType!) is DefaultDisplayRegistration generic
            && (generic.Generic!.OverrideFormatData || !CustomFormatted(value, typeName))) { best = generic; }
        if (best?.Lease.Source != DefaultDisplaySource.User && _leases.Any(lease => lease.IsCompatible && Mode(lease) != DefaultDisplayMode.Off && lease.NativeOverride?.Invoke(value) == true)) { return null; }
        return best;
    }
    private DefaultDisplayRegistration? Generic(Type runtimeType) {
        DefaultDisplayRegistration? best = null;
        foreach (DefaultDisplayGenericView view in _generic) {
            if (!view.Lease.IsCompatible || Mode(view.Lease) == DefaultDisplayMode.Off) { continue; }
            DefaultDisplayRegistration? candidate = view.Registration(runtimeType, FormatData);
            if (candidate == null) { continue; }
            if (best == null || view.Lease.Source > best.Lease.Source
                || (view.Lease.Source == best.Lease.Source && view.ViewId == best.ViewId && view.Version.Major == best.Version.Major && view.Version > best.Version)) {
                best = candidate;
            }
        }
        return best;
    }
    // Format data for any of the object's type names (an inserted PSTypeName, a base class) keeps its native view, as
    // PowerShell's own lookup does.
    private bool CustomFormatted(PSObject value, string typeName) {
        foreach (string name in value.TypeNames) {
            if (string.Equals(name, typeName, StringComparison.Ordinal) || string.Equals(name, "System.Object", StringComparison.Ordinal)) { continue; }
            if (FormatData(name)) { return true; }
        }
        return false;
    }
    // Format data can change with any module import or Update-FormatData, so an answer lasts for one command's output.
    private bool FormatData(string name) {
        if (!_formatData.TryGetValue(name, out bool formatted)) { formatted = HasFormatData(name); _formatData[name] = formatted; }
        return formatted;
    }
    /// <summary>Starts a new command's output: format data is looked up afresh.</summary>
    internal void BeginOutput() => _formatData.Clear();
    // PowerShell format data (a .format.ps1xml view) for a type keeps it out of the generic view. Checked once per type.
    private bool HasFormatData(string typeName) {
        if (Runspace.DefaultRunspace != _owner) { return false; }
        try {
            using (System.Management.Automation.PowerShell ps = System.Management.Automation.PowerShell.Create(RunspaceMode.CurrentRunspace)) {
                var output = ps.AddCommand("Microsoft.PowerShell.Utility\\Get-FormatData").AddParameter("TypeName", typeName).AddParameter("ErrorAction", ActionPreference.Ignore)
                    .AddParameter("Verbose", false).AddParameter("Debug", false).Invoke();
                return output.Count > 0;
            }
        } catch (Exception error) when (!(error is PipelineStoppedException)) { return false; }
    }
    private static bool IsUserNameView(DefaultDisplayRegistration view) => view.Lease.Source == DefaultDisplaySource.User && view.RuntimeType == null;

    private DefaultDisplayRegistration? Best(string typeName, Type runtimeType, bool derived) {
        DefaultDisplayRegistration? best = null;
        foreach (DefaultDisplayRegistration view in _views) {
            if (!view.Lease.IsCompatible || view.TypeName != typeName || Mode(view.Lease) == DefaultDisplayMode.Off) { continue; }
            // A user's name-only view for a base type covers its subclasses, as PowerShell's own formatting does, and so keeps
            // precedence over a product view that opted in to derived types.
            bool family = view.IncludeDerivedTypes && view.RuntimeType == runtimeType || IsUserNameView(view);
            if (derived ? !family : view.RuntimeType != null && view.RuntimeType != runtimeType) { continue; }
            if (best == null || view.Lease.Source > best.Lease.Source
                || (view.Lease.Source == best.Lease.Source && view.ViewId == best.ViewId && view.Version.Major == best.Version.Major && view.Version > best.Version)) {
                best = view;
            }
        }
        return best;
    }
    internal IDefaultDisplayNativeSink CreateNativeSink(PSCmdlet owner, bool topLevel, bool transcript) {
        ModuleLease? joined = _leases.LastOrDefault(lease => lease.IsCompatible && Mode(lease) != DefaultDisplayMode.Off && lease.NativeSinkFactory != null);
        IDefaultDisplayNativeSink Create() => joined?.NativeSinkFactory?.Invoke(owner, topLevel, transcript) ?? new NativeDefaultDisplaySink(owner, transcript);
        if (DisplayCopy.Others.Count == 0) { return Create(); }
        // A view that the user registered wins over a module's own, as with the views of this copy.
        return new SharedDisplaySink(owner, topLevel, transcript, Create, value =>
            joined?.NativeOverride?.Invoke(value) == true ? null : DisplayCopy.Others.FirstOrDefault(copy => copy.HasView(value)));
    }
    internal IDefaultDisplayNativeSink? ObserveOutput(PSCmdlet owner, bool topLevel) {
        IDefaultDisplayNativeSink? observer = _leases.LastOrDefault(lease => lease.OutputObserver != null)?.OutputObserver!.Invoke(owner, topLevel);
        observer?.Begin();
        return observer;
    }
    internal void SetMode(DefaultDisplayMode mode, string? module) {
        if (!Enum.IsDefined(typeof(DefaultDisplayMode), mode)) { throw new ArgumentOutOfRangeException(nameof(mode)); }
        if (module == null) { _allMode = mode; _modes.Clear(); } else { _modes[module] = mode; }
    }
    internal DefaultDisplayMode Mode(ModuleLease lease) {
        if (Environment.GetEnvironmentVariable("CONSOLEMONSTER_DEFAULT_VIEWS") == "0") { return DefaultDisplayMode.Off; }
        return _modes.TryGetValue(lease.ModuleName, out DefaultDisplayMode mode) ? mode : _allMode ?? lease.Mode;
    }
    internal bool Diagnostic(string key) => _diagnostics.Add(key);
    internal bool HasDiagnostic(string key) => _diagnostics.Contains(key);
    internal static void ValidateType(string name, DefaultDisplaySource source) {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[] { '*', '?', '[', ']' }) >= 0 || name.IndexOf('.') < 1
            || name.StartsWith("Deserialized.", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Microsoft.PowerShell.Commands.Internal.Format.", StringComparison.Ordinal)
            || (source == DefaultDisplaySource.Product && (name.StartsWith("System.", StringComparison.Ordinal)
                || name.StartsWith("Microsoft.PowerShell.", StringComparison.Ordinal)
                || name.IndexOf("PSCustomObject", StringComparison.OrdinalIgnoreCase) >= 0))) {
            throw new ArgumentException("Views require an exact owned CLR type name; product views cannot register system, formatting, deserialized or wildcard types.", nameof(name));
        }
        Type? loaded = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType(name, false)).FirstOrDefault(type => type != null);
        if (source == DefaultDisplaySource.Product && loaded != null && (typeof(System.Collections.IDictionary).IsAssignableFrom(loaded)
            || loaded.GetInterfaces().Any(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IDictionary<,>)))) {
            throw new ArgumentException("Product dictionary registrations are not supported.", nameof(name));
        }
    }
}
